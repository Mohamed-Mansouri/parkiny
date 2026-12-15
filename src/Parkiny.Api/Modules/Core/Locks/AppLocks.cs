using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Parkiny.Api.Modules.Core.Locks;

/// <summary>
/// SQL Server application locks (<c>sp_getapplock</c>), exclusive and owned by the current transaction:
/// released at commit or rollback (004 research.md R1, D1). Lock names are database-wide, so two modules
/// using different contexts (and connections) on the same database still exclude each other.
/// </summary>
public static class AppLocks
{
    /// <summary>How long a request waits for a lock before giving up.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>Takes one lock in the context's open transaction; throws when there is none or the wait times out.</summary>
    public static async Task AcquireAsync(DatabaseFacade db, string resource, CancellationToken ct = default)
    {
        RequireTransaction(db);
        var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.ExecuteSqlRawAsync(
            "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @timeout;",
            [result, new SqlParameter("@resource", resource), new SqlParameter("@timeout", (int)Timeout.TotalMilliseconds)],
            ct);

        // 0 granted, 1 granted after waiting; negative: timeout, cancelled, deadlock victim or error.
        if (result.Value is not int code || code < 0)
        {
            throw new TimeoutException($"Lock '{resource}' was not granted (sp_getapplock returned {result.Value}).");
        }
    }

    /// <summary>Gives a lock back before the transaction ends (« Choisir pour moi »: next candidate, U2).</summary>
    public static async Task ReleaseAsync(DatabaseFacade db, string resource, CancellationToken ct = default)
    {
        RequireTransaction(db);
        await db.ExecuteSqlRawAsync(
            "EXEC sp_releaseapplock @Resource = @resource, @LockOwner = 'Transaction';",
            [new SqlParameter("@resource", resource)],
            ct);
    }

    private static void RequireTransaction(DatabaseFacade db)
    {
        if (db.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Application locks need an open transaction (they are released at its end).");
        }
    }
}
