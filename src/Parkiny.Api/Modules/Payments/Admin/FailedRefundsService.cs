using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Admin;

/// <summary>
/// The Administrator's « Remboursements en échec » (005 FR-033a): refunds still not done 24 hours after they were
/// first asked for. They keep being retried by the sweep; this only lists them, oldest first, with the Driver's
/// display name (no email), the last gateway error code and the number of tries.
/// </summary>
public sealed class FailedRefundsService(PaymentsDbContext db, ICoreUserService users, TimeProvider time)
{
    /// <summary>A refund is listed once it has been failing this long.</summary>
    public static readonly TimeSpan After = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<FailedRefundDto>> ListAsync(CancellationToken ct = default)
    {
        var limit = time.GetUtcNow() - After;
        var rows = await db.Payments.AsNoTracking()
            .Where(p => p.RefundState == RefundState.Requested && p.RefundRequestedAt <= limit)
            .OrderBy(p => p.RefundRequestedAt)
            .ToListAsync(ct);
        var names = await users.GetDisplayNamesAsync(rows.Select(p => p.DriverId).Distinct(), ct);
        return rows.Select(p => new FailedRefundDto(
            p.Id, p.Reference, p.BookingId, names.GetValueOrDefault(p.DriverId, ""), p.AmountMillimes,
            p.RefundRequestedAt!.Value, p.RefundTries, p.RefundLastError)).ToList();
    }
}
