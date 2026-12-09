using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Users;

/// <summary>Outcome of a profile change: the new profile, or field errors, or no such user.</summary>
public sealed record ProfileResult(Profile? Profile, IReadOnlyDictionary<string, string[]>? Errors)
{
    public static ProfileResult NotFound { get; } = new(null, null);
}

/// <summary>The signed-in user's own profile and roles (US3, FR-018, FR-019, FR-030).</summary>
public interface IProfileService
{
    Task<Profile?> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Display name (trimmed) and phone (spaces removed); updates <c>User.UpdatedAt</c>.</summary>
    Task<ProfileResult> UpdateAsync(Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken = default);

    /// <summary>Adds Driver or ParkingOwner; logs <c>RoleAdded</c> with the user as actor; updates <c>User.UpdatedAt</c>.</summary>
    Task<ProfileResult> AddRoleAsync(Guid userId, AddRoleRequest request, CancellationToken cancellationToken = default);
}

public sealed class ProfileService(CoreDbContext db) : IProfileService
{
    public async Task<Profile?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is null ? null : ToProfile(user);
    }

    public async Task<ProfileResult> UpdateAsync(Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken = default)
    {
        var errors = ProfileValidator.Validate(request);
        if (errors.Count != 0)
        {
            return new ProfileResult(null, errors);
        }

        var user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return ProfileResult.NotFound;
        }

        user.DisplayName = ProfileValidator.NormalizeDisplayName(request.DisplayName);
        user.Phone = ProfileValidator.NormalizePhone(request.Phone);
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new ProfileResult(ToProfile(user), null);
    }

    public async Task<ProfileResult> AddRoleAsync(Guid userId, AddRoleRequest request, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return ProfileResult.NotFound;
        }

        var errors = ProfileValidator.Validate(request, user.Roles.Select(r => r.Role));
        if (errors.Count != 0)
        {
            return new ProfileResult(null, errors);
        }

        var role = ProfileValidator.RoleOf(request);
        var now = DateTimeOffset.UtcNow;
        user.Roles.Add(new UserRole { UserId = user.Id, Role = role, GrantedAt = now });
        user.UpdatedAt = now;
        db.AccountActions.Add(new AccountAction
        {
            ActorUserId = user.Id, // the user added the role to themselves (FR-030)
            TargetUserId = user.Id,
            Action = AccountActionType.RoleAdded,
            Detail = role.ToString(),
            At = now,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Primary key (UserId, Role): the same role was added in another tab at the same moment.
            db.ChangeTracker.Clear();
            if (await db.UserRoles.AnyAsync(r => r.UserId == userId && r.Role == role, cancellationToken))
            {
                return new ProfileResult(null, new Dictionary<string, string[]>
                {
                    [ProfileValidator.RoleField] = [ProfileValidator.RoleAlreadyHeldMessage],
                });
            }

            throw;
        }

        return new ProfileResult(ToProfile(user), null);
    }

    private static Profile ToProfile(User user) =>
        new(user.Id, user.DisplayName, user.Email, user.Phone, user.Roles.Select(r => r.Role).Order().ToList(), user.CreatedAt);
}

/// <summary>
/// <c>GET/PUT /api/core/me</c>, <c>POST /api/core/me/roles</c> (contracts/api.md "My profile and roles",
/// tasks.md T052). Any signed-in, onboarded, active user (fallback policy).
/// </summary>
public static class ProfileEndpoints
{
    public const string MePath = "/api/core/me";
    public const string RolesPath = "/api/core/me/roles";

    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(MePath, GetAsync);
        endpoints.MapPut(MePath, UpdateAsync);
        endpoints.MapPost(RolesPath, AddRoleAsync);
        return endpoints;
    }

    private static async Task<IResult> GetAsync(ICurrentUser user, IProfileService profiles, CancellationToken cancellationToken) =>
        await profiles.GetAsync(user.UserId!.Value, cancellationToken) is { } profile ? Results.Ok(profile) : NotFound();

    private static async Task<IResult> UpdateAsync(
        UpdateProfileRequest request, ICurrentUser user, IProfileService profiles, CancellationToken cancellationToken) =>
        ToResult(await profiles.UpdateAsync(user.UserId!.Value, request, cancellationToken));

    private static async Task<IResult> AddRoleAsync(
        AddRoleRequest request, ICurrentUser user, IProfileService profiles, CancellationToken cancellationToken) =>
        ToResult(await profiles.AddRoleAsync(user.UserId!.Value, request, cancellationToken));

    private static IResult ToResult(ProfileResult result) => result switch
    {
        { Errors: { } errors } => Results.ValidationProblem(errors, type: ProblemTypes.Validation),
        { Profile: { } profile } => Results.Ok(profile),
        _ => NotFound(),
    };

    // The policy guarantees an account id; a row deleted meanwhile is the only way to get here.
    private static IResult NotFound() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
}
