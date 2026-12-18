using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Reviews.Complaints;
using Parkiny.Api.Modules.Reviews.Contracts;
using Parkiny.Api.Modules.Reviews.Moderation;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Api.Modules.Reviews.Reviews;

namespace Parkiny.Api.Modules.Reviews;

/// <summary>
/// Registers M4 Avis &amp; Réclamations (006 plan.md): its own context on schema <c>feedback</c>, the two interfaces
/// other modules may use (<see cref="IReviewsDirectory"/> for M2, <see cref="IReviewTexts"/> for 009), the access helper,
/// the write rate limit and the four <c>/api/feedback</c> endpoint groups. Add it after <c>AddPayments</c> (M2's
/// <c>IBookingStates</c> and <c>IBookingPayments</c>, M3's implementation of the latter, are already registered).
/// The services and the endpoints come with the user stories (Story A: reviews, calls #1–#6).
/// </summary>
public static class ReviewsModule
{
    public const string BasePath = "/api/feedback";

    /// <summary>Rate limit of every write of the module (POST, PUT, DELETE): 20 per minute per user (research R7).</summary>
    public const string WriteLimit = "feedback-write";

    public const int WritePermitsPerMinute = 20;

    /// <summary>Setting that overrides <see cref="WritePermitsPerMinute"/> (the tests send more than 20 at once).</summary>
    public const string PermitsSetting = "Feedback:PermitsPerMinute";

    public static IServiceCollection AddReviews(this IServiceCollection services, IConfiguration config)
    {
        var connection = config.GetConnectionString("Parkiny")
            ?? throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:Parkiny' is missing. Set it in appsettings.json "
                + "(SQL Server Express, .\\SQLEXPRESS; see quickstart.md).");

        services.AddDbContext<FeedbackDbContext>(o => o.UseSqlServer(
            connection,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", FeedbackDbContext.Schema)));

        // The two interfaces of M4 (contracts/services.md): always registered.
        services.AddScoped<IReviewsDirectory, ReviewsDirectory>();
        services.AddScoped<IReviewTexts, ReviewTexts>();
        services.AddScoped<FeedbackAccess>();
        services.AddScoped<ReviewService>();
        services.AddScoped<ComplaintService>();
        services.AddScoped<ModerationService>();

        var permits = config.GetValue(PermitsSetting, WritePermitsPerMinute);
        services.AddRateLimiter(o => o.AddPolicy(WriteLimit, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(CoreClaims.UserId)?.Value ?? string.Empty,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permits,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })));

        services.AddSingleton<IModuleEndpoints, ReviewsEndpoints>();
        return services;
    }

    /// <summary>Public group: every signed-in, active user (the fallback policy) reads the visible reviews of a parking.</summary>
    public static RouteGroupBuilder MapPublicFeedbackGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath);

    /// <summary>The Driver group: policy <c>Driver</c> (their reviews and complaints, the cards' states).</summary>
    public static RouteGroupBuilder MapDriverFeedbackGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath + "/driver").RequireAuthorization(Policies.Driver);

    /// <summary>The Owner group: policy <c>ParkingOwner</c>; ownership of the parking is checked per call (<c>404</c> otherwise).</summary>
    public static RouteGroupBuilder MapOwnerFeedbackGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath + "/owner").RequireAuthorization(Policies.ParkingOwner);

    /// <summary>The Administrator group: policy <c>Administrator</c> (moderation, every complaint, status changes).</summary>
    public static RouteGroupBuilder MapAdminFeedbackGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath + "/admin").RequireAuthorization(Policies.Administrator);

    /// <summary>M4 endpoints; the user stories add theirs to the four groups (contracts/api.md).</summary>
    private sealed class ReviewsEndpoints : IModuleEndpoints
    {
        public void Map(IEndpointRouteBuilder endpoints)
        {
            endpoints.MapPublicFeedbackGroup().MapPublicReviewEndpoints(); // #1
            endpoints.MapDriverFeedbackGroup().MapDriverReviewEndpoints().MapDriverComplaintEndpoints(); // #2–#6, #7–#10
            endpoints.MapOwnerFeedbackGroup().MapOwnerReviewEndpoints().MapOwnerComplaintEndpoints(); // #11, #12, #13–#15
            endpoints.MapAdminFeedbackGroup().MapModerationEndpoints().MapAdminComplaintEndpoints(); // #16–#19, #20–#23
        }
    }
}
