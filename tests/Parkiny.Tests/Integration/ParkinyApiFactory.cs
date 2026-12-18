using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Parkiny.Api.Bff;
using Parkiny.Api.Modules;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Detection;
using Parkiny.Shared.Core;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.ParkingBuilder;

namespace Parkiny.Tests.Integration;

/// <summary>
/// The real API (same pipeline, policies and database) with <see cref="TestAuthHandler"/> instead of
/// the Google cookie, plus helpers to seed users and create clients for each kind of session.
/// </summary>
public sealed class ParkinyApiFactory(SqlServerFixture sql) : WebApplicationFactory<Program>
{
    public SqlServerFixture Sql => sql;

    /// <summary>M2's future bookings as M1 sees them; empty until a test marks spaces or parkings (002 T017).</summary>
    public FakeFutureBookings FutureBookings { get; } = new();

    /// <summary>003: the scripted space detector, in place of the app's (T013).</summary>
    public FakeSpaceDetector Detector { get; } = new();

    /// <summary>007: the scripted search assistant, in place of the app's (T004).</summary>
    public FakeAssistant Assistant { get; } = new();

    /// <summary>007: overrides the assistant's server limit (18 s) so the timeout test is quick; null keeps it.</summary>
    public int? AssistTimeoutSeconds { get; init; }

    /// <summary>008: overrides the AI price suggestion's server limit (18 s) so the timeout test is quick; null keeps it.</summary>
    public int? PricingTimeoutSeconds { get; init; }

    /// <summary>009: the AI analysis of reviews' server limit (<c>Reviews:Ai:TimeoutSeconds</c>), so a slow fake times out quickly.</summary>
    public int? ReviewAiTimeoutSeconds { get; init; }

    /// <summary>009: analyses allowed per user and minute (<c>Reviews:Ai:PermitsPerMinute</c>); tests that run many raise it, default 5.</summary>
    public int? ReviewAnalyzePermitsPerMinute { get; init; }

    /// <summary>004: the clock of M2's rules; the real time until a test sets it (T019).</summary>
    public TestClock Clock { get; } = new();

    /// <summary>004: overrides M2's 10 bookings per minute per user (the concurrency tests send 20 at once); null keeps 10.</summary>
    public int? BookingPermitsPerMinute { get; init; }

    /// <summary>004 US6: keeps M2's real <c>FutureBookings</c> instead of <see cref="FutureBookings"/> (the fake).</summary>
    public bool RealFutureBookings { get; init; }

    /// <summary>005 US3: replaces the payment gateway (e.g. one that can't be reached); null keeps the simulator.</summary>
    public Func<IServiceProvider, Parkiny.Api.Modules.Payments.Gateways.IPaymentGateway>? Gateway { get; init; }

    /// <summary>006 US2.5: replaces M4's rating directory (e.g. one that throws); null keeps the real one.</summary>
    public Func<IServiceProvider, Parkiny.Api.Modules.Reviews.Contracts.IReviewsDirectory>? ReviewsDirectory { get; init; }

    /// <summary>006 US3: replaces the payments port M4 reads (a stub state, a spy, one that throws); null keeps M3's real one.</summary>
    public Func<IServiceProvider, Parkiny.Api.Modules.Bookings.Contracts.IBookingPayments>? BookingPayments { get; init; }

    /// <summary>005: makes every simulated refund fail (<c>Payments:Simulator:FailRefunds</c>).</summary>
    public bool FailRefunds { get; init; }

    /// <summary>
    /// SqlClient's command timeout for the app under test, in seconds. The default is
    /// <see cref="DefaultSqlCommandTimeoutSeconds"/> for every test, not SqlClient's 30 s: in a full run the machine is
    /// loaded (many parallel classes, a big test database) and a statement can pass 30 s and end as a 500 (P-0157 for
    /// a 10 MB upload, P-0163 for the admin and concurrent-booking tests). A test that needs another value sets it
    /// here (the 10 MB upload uses 180). Test infrastructure only: production keeps SqlClient's default.
    /// </summary>
    public int SqlCommandTimeoutSeconds { get; init; } = DefaultSqlCommandTimeoutSeconds;

    /// <summary>The command timeout the app under test gets unless a test sets <see cref="SqlCommandTimeoutSeconds"/>.</summary>
    public const int DefaultSqlCommandTimeoutSeconds = 120;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting(
            "ConnectionStrings:Parkiny",
            $"{sql.ConnectionString.TrimEnd(';')};Command Timeout={SqlCommandTimeoutSeconds}");

        // 005: the simulator, no background sweep (tests call PaymentsSweep.RunOnceAsync with the clock).
        builder.UseSetting("Payments:Provider", "Simulator");
        builder.UseSetting("Payments:WorkerEnabled", "false");
        if (FailRefunds)
        {
            builder.UseSetting("Payments:Simulator:FailRefunds", "true");
        }

        if (BookingPermitsPerMinute is { } permits)
        {
            builder.UseSetting(Parkiny.Api.Modules.Bookings.BookingsModule.PermitsSetting, permits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (PricingTimeoutSeconds is { } pricingSeconds)
        {
            builder.UseSetting("Pricing:Ai:TimeoutSeconds", pricingSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (ReviewAiTimeoutSeconds is { } reviewSeconds)
        {
            builder.UseSetting("Reviews:Ai:TimeoutSeconds", reviewSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (ReviewAnalyzePermitsPerMinute is { } reviewPermits)
        {
            builder.UseSetting("Reviews:Ai:PermitsPerMinute", reviewPermits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (AssistTimeoutSeconds is { } seconds)
        {
            builder.UseSetting("Assistant:TimeoutSeconds", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication()
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { })
                .AddScheme<AuthenticationSchemeOptions, FakeGoogleHandler>(AuthSetup.GoogleScheme, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.SchemeName;
                o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                o.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                o.DefaultForbidScheme = TestAuthHandler.SchemeName;
            });
            services.AddSingleton<IModuleEndpoints, ProbeEndpoints>();
            if (!RealFutureBookings)
            {
                services.RemoveAll<IFutureBookings>();
                services.AddSingleton<IFutureBookings>(FutureBookings);
            }

            services.RemoveAll<ISpaceDetector>();
            services.AddSingleton<ISpaceDetector>(Detector);
            services.RemoveAll<Parkiny.Api.Modules.Bookings.Assistant.IAssistant>();
            services.AddSingleton<Parkiny.Api.Modules.Bookings.Assistant.IAssistant>(Assistant);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            if (Gateway is { } gateway)
            {
                services.RemoveAll<Parkiny.Api.Modules.Payments.Gateways.IPaymentGateway>();
                services.AddScoped(gateway);
            }

            if (BookingPayments is { } bookingPayments)
            {
                services.RemoveAll<Parkiny.Api.Modules.Bookings.Contracts.IBookingPayments>();
                services.AddScoped(bookingPayments);
            }

            if (ReviewsDirectory is { } directory)
            {
                services.RemoveAll<Parkiny.Api.Modules.Reviews.Contracts.IReviewsDirectory>();
                services.AddScoped(directory);
            }
        });
    }

    /// <summary>Anonymous client (no session).</summary>
    public HttpClient CreateAnonymousClient(bool csrf = true) => CreateApiClient(csrf);

    /// <summary>Client signed in as an existing Parkiny user.</summary>
    public HttpClient CreateUserClient(Guid userId, bool csrf = true)
    {
        var client = CreateApiClient(csrf);
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, userId.ToString());
        return client;
    }

    /// <summary>Client in an onboarding session (Google identity, no Parkiny account).</summary>
    public HttpClient CreateOnboardingClient(string googleSubject, string email = "new@example.com", string name = "New User", bool csrf = true)
    {
        var client = CreateApiClient(csrf);
        client.DefaultRequestHeaders.Add(TestAuthHandler.OnboardingHeader, $"{googleSubject}|{email}|{name}");
        return client;
    }

    /// <summary>Adds a user with the given roles and status; returns its id.</summary>
    public async Task<Guid> SeedUserAsync(IEnumerable<Role> roles, UserStatus status = UserStatus.Active, string? email = null)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = sql.CreateDbContext();
        db.Users.Add(new User
        {
            Id = id,
            GoogleSubject = "google-" + id.ToString("N"),
            Email = email ?? $"user-{id:N}@example.com",
            DisplayName = "Test User",
            Status = status,
            CreatedAt = now,
            UpdatedAt = now,
            Roles = roles.Distinct().Select(r => new UserRole { UserId = id, Role = r, GrantedAt = now }).ToList(),
        });
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>Replaces a user's roles directly in the database.</summary>
    public async Task SetRolesAsync(Guid userId, IEnumerable<Role> roles)
    {
        await using var db = sql.CreateDbContext();
        await db.UserRoles.Where(r => r.UserId == userId).ExecuteDeleteAsync();
        db.UserRoles.AddRange(roles.Distinct().Select(r => new UserRole { UserId = userId, Role = r, GrantedAt = DateTimeOffset.UtcNow }));
        await db.SaveChangesAsync();
    }

    /// <summary>Sets a user's status directly in the database.</summary>
    public async Task SetStatusAsync(Guid userId, UserStatus status)
    {
        await using var db = sql.CreateDbContext();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, status));
    }

    private HttpClient CreateApiClient(bool csrf)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (csrf)
        {
            client.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);
        }

        return client;
    }

    /// <summary>Test-only endpoints to observe the pipeline before the user stories add real ones.</summary>
    private sealed class ProbeEndpoints : IModuleEndpoints
    {
        public void Map(IEndpointRouteBuilder endpoints)
        {
            // Fallback policy: signed-in, onboarded, active.
            endpoints.MapGet("/api/test/whoami", (ICurrentUser user) => new { user.UserId, user.Roles });
            endpoints.MapGet("/api/test/driver", () => Results.Ok()).RequireAuthorization(Policies.Driver);
            endpoints.MapGet("/api/test/admin", () => Results.Ok()).RequireAuthorization(Policies.Administrator);
            endpoints.MapPost("/api/test/onboarding", () => Results.Ok()).RequireAuthorization(Policies.Onboarding);
        }
    }
}
