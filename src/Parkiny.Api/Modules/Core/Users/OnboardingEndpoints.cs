using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Users;

/// <summary><c>POST /api/core/onboarding</c> (contracts/api.md "Onboarding", FR-002, FR-003, FR-030, tasks.md T036).</summary>
public static class OnboardingEndpoints
{
    public static IEndpointRouteBuilder MapOnboardingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/core/onboarding", OnboardAsync).RequireAuthorization(Policies.Onboarding);
        return endpoints;
    }

    private static async Task<IResult> OnboardAsync(
        OnboardingRequest request, HttpContext context, CoreDbContext db, CancellationToken cancellationToken)
    {
        var errors = OnboardingValidator.Validate(request);
        if (errors.Count != 0)
        {
            return Results.ValidationProblem(errors, type: ProblemTypes.Validation);
        }

        var subject = context.User.FindFirstValue(CoreClaims.GoogleSubject);
        var email = context.User.FindFirstValue(CoreClaims.Email);
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
        {
            // An onboarding cookie always carries both (SignInHandler); anything else is not a valid session.
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, type: ProblemTypes.Forbidden);
        }

        if (await db.Users.AnyAsync(u => u.GoogleSubject == subject, cancellationToken))
        {
            return AlreadyOnboarded();
        }

        var roles = OnboardingValidator.Roles(request);
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            GoogleSubject = subject,
            Email = email,
            DisplayName = DisplayNames.FromGoogle(context.User.FindFirstValue(CoreClaims.Name), email),
            Status = UserStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.Roles = roles.Select(r => new UserRole { UserId = user.Id, Role = r, GrantedAt = now }).ToList();
        db.Users.Add(user);
        db.AccountActions.AddRange(roles.Select(r => new AccountAction
        {
            ActorUserId = user.Id, // the user chose the role themselves (FR-030)
            TargetUserId = user.Id,
            Action = AccountActionType.RoleAdded,
            Detail = r.ToString(),
            At = now,
        }));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Unique GoogleSubject: the role choice finished in another tab at the same moment.
            db.ChangeTracker.Clear();
            if (await db.Users.AnyAsync(u => u.GoogleSubject == subject, cancellationToken))
            {
                return AlreadyOnboarded();
            }

            throw;
        }

        // Replace the onboarding cookie with a normal session (user id only, R4).
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(CoreClaims.UserId, user.Id.ToString())], AuthSetup.CookieScheme));
        await context.SignInAsync(AuthSetup.CookieScheme, principal);

        var session = new SessionInfo(SessionState.SignedIn, user.Id, user.DisplayName, user.Email, roles.Order().ToList());
        return Results.Created("/bff/user", session);
    }

    private static IResult AlreadyOnboarded() =>
        Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: ProblemTypes.AlreadyOnboarded,
            title: "This Google account already has a Parkiny account.");
}
