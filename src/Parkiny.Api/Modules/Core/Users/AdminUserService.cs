using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Users;

/// <summary>What happened to an administration action.</summary>
public enum AdminOutcome
{
    Done,
    Invalid,
    SelfActionForbidden,
    LastAdmin,
    NotFound,
}

/// <summary>Result of an administration action: the user as it is now, or why it was refused.</summary>
public sealed record AdminResult(AdminOutcome Outcome, UserSummary? User = null, IReadOnlyDictionary<string, string[]>? Errors = null);

/// <summary>The Users page (US5, FR-025–FR-030). The caller is an active Administrator (endpoint policy).</summary>
public interface IAdminUserService
{
    /// <summary>Users whose name or email contains <paramref name="search"/> (all when empty), by name, 25 per page by default.</summary>
    Task<Page<UserSummary>> SearchAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<AdminResult> SetRolesAsync(Guid actorId, Guid targetId, SetRolesRequest request, CancellationToken cancellationToken = default);

    Task<AdminResult> SuspendAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken = default);

    Task<AdminResult> ReactivateAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Role and status changes run in a serializable transaction that counts active Administrators before
/// saving (research.md R6), so two Administrators demoting or suspending each other at the same moment
/// can't leave none: SQL Server makes one of them a deadlock victim, which is retried and then sees the
/// other's change. Every change writes <see cref="AccountAction"/> rows with the Administrator as actor.
/// </summary>
public sealed class AdminUserService(CoreDbContext db) : IAdminUserService
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    private const int MaxAttempts = 3;
    private const int SqlDeadlock = 1205;

    public async Task<Page<UserSummary>> SearchAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = pageSize <= 0 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);

        var query = db.Users.AsNoTracking();
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(u => u.DisplayName.Contains(term) || u.Email.Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var users = await query
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Email).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(u => u.Roles)
            .ToListAsync(cancellationToken);

        return new Page<UserSummary>(users.Select(ToSummary).ToList(), page, pageSize, total);
    }

    public Task<AdminResult> SetRolesAsync(Guid actorId, Guid targetId, SetRolesRequest request, CancellationToken cancellationToken = default)
    {
        var errors = SetRolesValidator.Validate(request);
        if (errors.Count != 0)
        {
            return Task.FromResult(new AdminResult(AdminOutcome.Invalid, Errors: errors));
        }

        var newRoles = SetRolesValidator.Roles(request);
        return InSerializableTransactionAsync(targetId, async (user, now) =>
        {
            var current = user.Roles.Select(r => r.Role).ToHashSet();
            var refusal = AdminRules.CheckSetRoles(actorId, targetId, current, newRoles, user.Status, await CountActiveAdministratorsAsync(cancellationToken));
            if (refusal != AdminRefusal.None)
            {
                return refusal;
            }

            foreach (var removed in user.Roles.Where(r => !newRoles.Contains(r.Role)).ToList())
            {
                user.Roles.Remove(removed);
                db.UserRoles.Remove(removed);
                Log(actorId, targetId, AccountActionType.RoleRemoved, removed.Role.ToString(), now);
            }

            foreach (var added in newRoles.Where(r => !current.Contains(r)).Order())
            {
                user.Roles.Add(new UserRole { UserId = targetId, Role = added, GrantedAt = now });
                Log(actorId, targetId, AccountActionType.RoleAdded, added.ToString(), now);
            }

            if (!current.SetEquals(newRoles))
            {
                user.UpdatedAt = now;
            }

            return AdminRefusal.None;
        }, cancellationToken);
    }

    public Task<AdminResult> SuspendAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken = default) =>
        InSerializableTransactionAsync(targetId, async (user, now) =>
        {
            var roles = user.Roles.Select(r => r.Role).ToHashSet();
            var refusal = AdminRules.CheckSuspend(actorId, targetId, roles, user.Status, await CountActiveAdministratorsAsync(cancellationToken));
            if (refusal == AdminRefusal.None && user.Status == UserStatus.Active)
            {
                user.Status = UserStatus.Suspended;
                user.UpdatedAt = now;
                Log(actorId, targetId, AccountActionType.Suspended, "", now);
            }

            return refusal; // already suspended: nothing changes, nothing logged
        }, cancellationToken);

    public Task<AdminResult> ReactivateAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken = default) =>
        InSerializableTransactionAsync(targetId, (user, now) =>
        {
            if (user.Status == UserStatus.Suspended)
            {
                user.Status = UserStatus.Active; // roles and data unchanged (data-model.md state transitions)
                user.UpdatedAt = now;
                Log(actorId, targetId, AccountActionType.Reactivated, "", now);
            }

            return Task.FromResult(AdminRefusal.None);
        }, cancellationToken);

    /// <summary>Loads the target, applies <paramref name="change"/> and saves, all serializable; retries deadlock victims.</summary>
    private async Task<AdminResult> InSerializableTransactionAsync(
        Guid targetId, Func<User, DateTimeOffset, Task<AdminRefusal>> change, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                var user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == targetId, cancellationToken);
                if (user is null)
                {
                    return new AdminResult(AdminOutcome.NotFound);
                }

                var refusal = await change(user, DateTimeOffset.UtcNow);
                if (refusal != AdminRefusal.None)
                {
                    return Refused(refusal);
                }

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new AdminResult(AdminOutcome.Done, ToSummary(user));
            }
            catch (Exception e) when (attempt < MaxAttempts && IsDeadlock(e))
            {
                // The other transaction committed; read again and re-check the rules.
            }
        }
    }

    private Task<int> CountActiveAdministratorsAsync(CancellationToken cancellationToken) =>
        db.UserRoles.CountAsync(
            r => r.Role == Role.Administrator && db.Users.Any(u => u.Id == r.UserId && u.Status == UserStatus.Active),
            cancellationToken);

    private void Log(Guid actorId, Guid targetId, AccountActionType action, string detail, DateTimeOffset at) =>
        db.AccountActions.Add(new AccountAction { ActorUserId = actorId, TargetUserId = targetId, Action = action, Detail = detail, At = at });

    private static AdminResult Refused(AdminRefusal refusal) => refusal switch
    {
        AdminRefusal.SelfAction => new AdminResult(AdminOutcome.SelfActionForbidden),
        AdminRefusal.LastAdmin => new AdminResult(AdminOutcome.LastAdmin),
        _ => new AdminResult(AdminOutcome.Invalid, Errors: new Dictionary<string, string[]>
        {
            [SetRolesValidator.RolesField] = [SetRolesValidator.RequiredMessage],
        }),
    };

    private static bool IsDeadlock(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e is SqlException { Number: SqlDeadlock })
            {
                return true;
            }
        }

        return false;
    }

    private static UserSummary ToSummary(User user) =>
        new(user.Id, user.DisplayName, user.Email, user.Roles.Select(r => r.Role).Order().ToList(), user.Status, user.CreatedAt);
}
