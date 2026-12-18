using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Gateways;

namespace Parkiny.Api.Modules.Payments;

/// <summary>
/// Registers M3 Paiement &amp; Tarification (005 plan.md): its own context on schema <c>payments</c>, the
/// <c>Payments</c> options, the gateway chosen by <c>Payments:Provider</c>, the rate limit on starting a
/// payment and the <c>/api/payments</c> groups (contracts/api.md "Access"). Must be added after
/// <c>AddBookings</c>: the user stories replace M2's ports (<c>IBookingPricing</c>, <c>IBookingPayments</c>) here.
/// </summary>
public static class PaymentsModule
{
    public const string BasePath = "/api/payments";

    /// <summary>Rate limit of <c>POST /api/payments/bookings/{id}/start</c>: 10 per minute per Driver.</summary>
    public const string StartLimit = "payments-start";

    public const int StartPermitsPerMinute = 10;

    /// <summary>Rate limit of <c>POST /api/payments/owner/parkings/{id}/price-suggestions</c> (008): 5 per minute per Owner.</summary>
    public const string SuggestLimit = "pricing-suggest";

    public const int SuggestPermitsPerMinute = 5;

    public static IServiceCollection AddPayments(this IServiceCollection services, IConfiguration config)
    {
        var connection = config.GetConnectionString("Parkiny")
            ?? throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:Parkiny' is missing. Set it in appsettings.json "
                + "(SQL Server Express, .\\SQLEXPRESS; see quickstart.md).");

        services.AddDbContext<PaymentsDbContext>(o => o.UseSqlServer(
            connection,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", PaymentsDbContext.Schema)));

        var section = config.GetSection(PaymentsOptions.Section);
        services.Configure<PaymentsOptions>(section);
        var options = section.Get<PaymentsOptions>() ?? new PaymentsOptions();
        AddGateway(services, options);

        services.AddRateLimiter(o => o.AddPolicy(StartLimit, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(CoreClaims.UserId)?.Value ?? string.Empty,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = StartPermitsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })));

        // 008: AI price suggestion (the services and the endpoints come with the user stories).
        services.Configure<Pricing.Suggestions.PricingAiOptions>(config.GetSection(Pricing.Suggestions.PricingAiOptions.Section));
        services.AddSingleton<Pricing.Suggestions.PricingGate>(); // one AI run per Owner, a global cap (D2)
        services.AddScoped<Pricing.Suggestions.PricingInputBuilder>();
        services.AddScoped<Pricing.Suggestions.PriceSuggestionService>();
        services.AddRateLimiter(o => o.AddPolicy(SuggestLimit, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(CoreClaims.UserId)?.Value ?? string.Empty,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = SuggestPermitsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })));

        services.AddScoped<Pricing.RateService>(); // US1 « Tarifs »
        services.AddScoped<Checkout.RefundService>(); // US3: full refunds, retried by the sweep
        services.AddScoped<Checkout.PaymentService>();
        services.AddScoped<Admin.FailedRefundsService>(); // US5 « Remboursements en échec »
        services.AddScoped<Earnings.EarningsService>(); // US6 « Revenus »
        services.AddScoped<Receipts.ReceiptService>(); // US4 receipts and « Mes paiements »
        services.AddScoped<Checkout.PaymentsSweep>();
        services.AddHostedService<Checkout.PaymentsWorker>(); // does nothing when Payments:WorkerEnabled is false

        // M2's ports (contracts/services.md): prices and payment facts come from M3 now (US2).
        services.Replace(ServiceDescriptor.Scoped<IBookingPricing, Pricing.BookingPricing>());
        services.Replace(ServiceDescriptor.Scoped<IBookingPayments, Pricing.BookingPayments>());
        services.AddSingleton<IModuleEndpoints, PaymentsEndpoints>();
        return services;
    }

    /// <summary>
    /// The gateway, chosen once at startup (contracts/gateway.md). ClicToPay without its merchant user name
    /// or password stops the app with a message naming the missing settings (spec edge case, P-0126 M1).
    /// </summary>
    private static void AddGateway(IServiceCollection services, PaymentsOptions options)
    {
        if (string.Equals(options.Provider, PaymentsOptions.SimulatorProvider, StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IPaymentGateway, ClicToPaySimulator>();
            return;
        }

        if (!string.Equals(options.Provider, PaymentsOptions.ClicToPayProvider, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Payments:Provider '{options.Provider}' is unknown: use '{PaymentsOptions.SimulatorProvider}' (default) "
                + $"or '{PaymentsOptions.ClicToPayProvider}'.");
        }

        var missing = options.MissingClicToPaySettings();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"Payments:Provider is '{PaymentsOptions.ClicToPayProvider}' but {string.Join(" and ", missing)} "
                + "is not set. Add it with 'dotnet user-secrets set' (never in appsettings), or set Payments:Provider "
                + $"to '{PaymentsOptions.SimulatorProvider}'.");
        }

        // One typed HttpClient for the real gateway (research.md D8); the timeout comes from the settings.
        services.AddHttpClient<IPaymentGateway, ClicToPayGateway>((sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<PaymentsOptions>>().Value.ClicToPay;
            client.BaseAddress = new Uri(settings.BaseUrl.EndsWith('/') ? settings.BaseUrl : settings.BaseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        });
    }

    /// <summary>The Owner group: policy <c>ParkingOwner</c> (« Tarifs », « Revenus »); ownership checked per parking.</summary>
    public static RouteGroupBuilder MapOwnerPaymentsGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath + "/owner").RequireAuthorization(Policies.ParkingOwner);

    /// <summary>The Driver group: policy <c>Driver</c> (payment, return, receipts, « Mes paiements », simulator).</summary>
    public static RouteGroupBuilder MapDriverPaymentsGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath).RequireAuthorization(Policies.Driver);

    /// <summary>The Administrator group: policy <c>Administrator</c> (« Remboursements en échec »).</summary>
    public static RouteGroupBuilder MapAdminPaymentsGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath + "/admin").RequireAuthorization(Policies.Administrator);
}
