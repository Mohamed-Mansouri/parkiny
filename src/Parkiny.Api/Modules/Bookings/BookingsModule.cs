using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Parkiny.Api.Modules.Bookings.Assistant;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Bookings.Flow;
using Parkiny.Api.Modules.Bookings.Owner;
using Parkiny.Api.Modules.Bookings.Search;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings;

/// <summary>
/// Registers M2 Réservations (004): its own context on schema <c>bookings</c>, the clock, the rate limits
/// and the <c>/api/bookings</c> groups (contracts/api.md "Access").
/// </summary>
public static class BookingsModule
{
    public const string BasePath = "/api/bookings";

    /// <summary>Rate limit of <c>POST /api/bookings</c>: 10 per minute per Driver (R8).</summary>
    public const string CreateLimit = "bookings-create";

    /// <summary>Rate limit of the check-in lookup: 10 per minute per Owner (D4).</summary>
    public const string CheckInLimit = "bookings-checkin";

    /// <summary>007: rate limit of <c>POST /api/bookings/assist</c>, 10 per minute per Driver.</summary>
    public const string AssistLimit = "bookings-assist";

    public const int PermitsPerMinute = 10;

    /// <summary>Setting that overrides <see cref="PermitsPerMinute"/> (the concurrency tests send more than 10 at once).</summary>
    public const string PermitsSetting = "Bookings:PermitsPerMinute";

    public static IServiceCollection AddBookings(this IServiceCollection services, IConfiguration config)
    {
        var connection = config.GetConnectionString("Parkiny")
            ?? throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:Parkiny' is missing. Set it in appsettings.json "
                + "(SQL Server Express, .\\SQLEXPRESS; see quickstart.md).");

        services.AddDbContext<BookingsDbContext>(o => o.UseSqlServer(
            connection,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", BookingsDbContext.Schema)));

        // "Now" for every booking rule (R4, R7); tests register their own clock first.
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<SearchService>();
        services.AddScoped<AvailabilityService>();
        services.AddScoped<BookingService>();
        services.AddScoped<MyBookingsService>();
        services.AddScoped<CheckInService>();
        services.AddScoped<OwnerBookingService>();

        // 007: the search assistant, off unless Assistant:Provider says ClaudeCli (contracts/assistant.md).
        var assistant = config.GetSection(AssistantOptions.Section);
        services.Configure<AssistantOptions>(assistant);
        services.AddSingleton<AssistGate>(); // one analysis per Driver, a global cap
        if (string.Equals(assistant[nameof(AssistantOptions.Provider)], AssistantOptions.ClaudeCli, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IAssistant, ClaudeCliAssistant>();
        }
        else
        {
            services.AddSingleton<IAssistant, UnavailableAssistant>();
        }

        services.AddScoped<AssistantService>();

        // US6: M1 asks M2 for real (FR-022); replaces M1's NoFutureBookings (contracts/services.md).
        services.Replace(ServiceDescriptor.Scoped<IFutureBookings, FutureBookings>());

        // 005 (contracts/services.md, D5): M2's ports to M3 with harmless defaults (no prices, no hold, no
        // refunds); M3's module replaces them. IBookingStates is M2's service for M3's payment flow.
        services.TryAddScoped<IBookingPricing, NoPricing>();
        services.TryAddScoped<IBookingPayments, NoPayments>();
        services.AddScoped<IBookingStates, BookingStates>();

        // 008: read-only booking aggregates for M3's AI price suggestion (contracts/services.md).
        services.TryAddScoped<IBookingStatistics, BookingStatistics>();

        // 008 US5: Development-only sample bookings for the price suggestion demo; refuses elsewhere.
        services.TryAddScoped<IDemoBookingSeeder, DemoBookingSeeder>();

        var permits = config.GetValue(PermitsSetting, PermitsPerMinute);

        services.AddRateLimiter(o =>
        {
            o.AddPolicy(CreateLimit, context => PerUser(context, permits));
            o.AddPolicy(CheckInLimit, context => PerUser(context, permits));
            o.AddPolicy(AssistLimit, context => PerUser(context, permits));
            o.OnRejected = (context, ct) => new ValueTask(Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    type: BookingProblemTypes.TooManyRequests)
                .ExecuteAsync(context.HttpContext));
        });

        services.AddSingleton<IModuleEndpoints, BookingsEndpoints>();
        return services;
    }

    /// <summary>The Driver group: policy <c>Driver</c> (search, booking, « Mes réservations », QR).</summary>
    public static RouteGroupBuilder MapDriverBookingsGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath).RequireAuthorization(Policies.Driver);

    /// <summary>The Owner group: policy <c>ParkingOwner</c> (Scanner, check-in, day view, Owner cancel).</summary>
    public static RouteGroupBuilder MapOwnerBookingsGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath + "/owner").RequireAuthorization(Policies.ParkingOwner);

    /// <summary>One fixed one-minute window per signed-in user (the policies above always give a user id).</summary>
    private static RateLimitPartition<string> PerUser(HttpContext context, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst(CoreClaims.UserId)?.Value ?? string.Empty,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });

    /// <summary>M2 endpoints; the user stories (US1–US6) add theirs to the two groups.</summary>
    private sealed class BookingsEndpoints : IModuleEndpoints
    {
        public void Map(IEndpointRouteBuilder endpoints)
        {
            endpoints.MapDriverBookingsGroup()
                .MapSearchEndpoints() // US1
                .MapBookingEndpoints() // US2, US3
                .MapAssistEndpoints(); // 007
            endpoints.MapOwnerBookingsGroup()
                .MapOwnerEndpoints(); // US4, US5
        }
    }
}
