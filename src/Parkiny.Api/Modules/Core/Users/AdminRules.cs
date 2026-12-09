using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Users;

/// <summary>Why an administration action is refused.</summary>
public enum AdminRefusal
{
    None,

    /// <summary>The user would have no role left (FR-004) → <c>validation</c>.</summary>
    NoRole,

    /// <summary>Suspending oneself or removing one's own Administrator role (FR-028) → <c>self_action_forbidden</c>.</summary>
    SelfAction,

    /// <summary>No active Administrator would be left (FR-029) → <c>last_admin</c>.</summary>
    LastAdmin,
}

/// <summary>
/// Pure checks for the Users page (research.md R6, data-model.md "UserRole" rules), so they can be
/// tested without a database. <c>activeAdministrators</c> is the number of active users holding
/// Administrator, read in the same serializable transaction as the change (AdminUserService).
/// </summary>
public static class AdminRules
{
    /// <summary>Replacing the target's roles with <paramref name="newRoles"/>.</summary>
    public static AdminRefusal CheckSetRoles(
        Guid actorId,
        Guid targetId,
        IReadOnlySet<Role> currentRoles,
        IReadOnlySet<Role> newRoles,
        UserStatus targetStatus,
        int activeAdministrators)
    {
        if (newRoles.Count == 0)
        {
            return AdminRefusal.NoRole;
        }

        var losesAdministrator = currentRoles.Contains(Role.Administrator) && !newRoles.Contains(Role.Administrator);
        if (!losesAdministrator)
        {
            return AdminRefusal.None; // incl. an Administrator changing their own Driver / ParkingOwner roles
        }

        if (actorId == targetId)
        {
            return AdminRefusal.SelfAction;
        }

        return LeavesNoActiveAdministrator(targetStatus, activeAdministrators) ? AdminRefusal.LastAdmin : AdminRefusal.None;
    }

    /// <summary>Suspending the target.</summary>
    public static AdminRefusal CheckSuspend(
        Guid actorId,
        Guid targetId,
        IReadOnlySet<Role> targetRoles,
        UserStatus targetStatus,
        int activeAdministrators)
    {
        if (actorId == targetId)
        {
            return AdminRefusal.SelfAction;
        }

        return targetRoles.Contains(Role.Administrator) && LeavesNoActiveAdministrator(targetStatus, activeAdministrators)
            ? AdminRefusal.LastAdmin
            : AdminRefusal.None;
    }

    // Only an active Administrator counts; taking one away must leave at least one.
    private static bool LeavesNoActiveAdministrator(UserStatus targetStatus, int activeAdministrators) =>
        targetStatus == UserStatus.Active && activeAdministrators <= 1;
}
