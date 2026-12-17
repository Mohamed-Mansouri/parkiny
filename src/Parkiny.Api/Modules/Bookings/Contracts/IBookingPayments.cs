using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// Payment facts for M2's lists, and the refund hook on cancel (005 contracts/services.md; FR-019,
/// FR-030–FR-034; decision D5). Owned by M2 with the default <see cref="NoPayments"/>; M3 replaces it.
/// </summary>
public interface IBookingPayments
{
    /// <summary>What M3 knows about these bookings' payments; a booking without a charge is absent.</summary>
    Task<IReadOnlyDictionary<Guid, BookingPaymentInfo>> GetAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken ct = default);

    /// <summary>
    /// Called by M2 after a cancellation is committed; M3 applies the refund rule and answers what it decided. Must
    /// not throw into M2's endpoint: M3 records the refund request and retries it in the background (FR-033).
    /// </summary>
    Task<RefundOutcome> OnCancelledAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default);

    /// <summary>What cancelling now would do (FR-030): <c>Full</c> only if the booking is paid and the rule says so. Changes nothing.</summary>
    Task<RefundOutcome> PreviewCancelAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default);
}

/// <summary>A booking's price, its payment reference (when paid) and what the Driver sees.</summary>
public sealed record BookingPaymentInfo(int AmountMillimes, string? PaymentReference, PaymentDisplayState Payment);

/// <summary>M2's default until M3 is registered: nothing known, nothing refunded.</summary>
public sealed class NoPayments : IBookingPayments
{
    private static readonly IReadOnlyDictionary<Guid, BookingPaymentInfo> None = new Dictionary<Guid, BookingPaymentInfo>();

    public Task<IReadOnlyDictionary<Guid, BookingPaymentInfo>> GetAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken ct = default) => Task.FromResult(None);

    public Task<RefundOutcome> OnCancelledAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default) =>
        Task.FromResult(RefundOutcome.None);

    public Task<RefundOutcome> PreviewCancelAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default) =>
        Task.FromResult(RefundOutcome.None);
}
