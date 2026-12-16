using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Users;

/// <summary>What other modules may know about a user.</summary>
public sealed record CoreUserInfo(Guid Id, string DisplayName, string Email, IReadOnlyList<Role> Roles, UserStatus Status);

/// <summary>Read access to users for modules M1–M4 (they never query <c>core</c> tables).</summary>
public interface ICoreUserService
{
    Task<CoreUserInfo?> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Display names of the given users (unknown ids are left out), for the Owner's day view (004 D5).</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default);
}

public sealed class CoreUserService(CoreDbContext db) : ICoreUserService
{
    public async Task<CoreUserInfo?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.DisplayName, u.Email, u.Status, Roles = u.Roles.Select(r => r.Role).ToList() })
            .FirstOrDefaultAsync(cancellationToken);

        return user is null
            ? null
            : new CoreUserInfo(user.Id, user.DisplayName, user.Email, user.Roles.Order().ToList(), user.Status);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(
        IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
    }
}
