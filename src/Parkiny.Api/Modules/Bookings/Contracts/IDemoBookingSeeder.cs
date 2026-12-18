namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// 008 (contracts/services.md): M2's Development-only port that fills one parking with labelled sample past bookings,
/// so the AI price suggestion has something to read. M3's <c>seed-pricing-demo</c> command is the only caller.
/// </summary>
public interface IDemoBookingSeeder
{
    /// <summary>
    /// Replaces the parking's demo bookings by about 30 days of labelled ones. Throws
    /// <see cref="InvalidOperationException"/> unless the host environment is Development, or when the parking is not
    /// published or has no space in service. Real bookings are never touched.
    /// </summary>
    Task<DemoSeedResult> SeedAsync(Guid parkingId, CancellationToken ct = default);

    /// <summary>
    /// 006: gives one real Driver five labelled sample bookings on a published parking that are already over: three
    /// <c>Ended</c> (checked in), one <c>NoShow</c> (confirmed, never checked in) and one <c>Cancelled</c>. They are
    /// ordinary <see cref="Parkiny.Api.Modules.Bookings.Data.Booking"/> rows, so every rule of the real flow applies to
    /// them. Repeatable: sample bookings that already exist are returned, not duplicated. Same refusals as
    /// <see cref="SeedAsync"/>. Real bookings are never touched.
    /// </summary>
    Task<IReadOnlyList<PastDemoBooking>> SeedPastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default);

    /// <summary>The ids of the sample bookings <see cref="SeedPastForDriverAsync"/> made for this Driver on this parking.</summary>
    Task<IReadOnlyList<Guid>> ListPastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default);

    /// <summary>Deletes those sample bookings; returns how many. Development only.</summary>
    Task<int> RemovePastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default);
}

/// <summary>A sample past booking; <see cref="Created"/> is false when it was already there.</summary>
public sealed record PastDemoBooking(Guid Id, string Plate, Parkiny.Shared.Bookings.BookingStatus Status, bool Created);

/// <summary>How many demo bookings were deleted and created.</summary>
public sealed record DemoSeedResult(int Removed, int Created);

/// <summary>What marks a booking as demo data: the plate prefix and a driver id that has no user row.</summary>
public static class DemoBookings
{
    public const string PlatePrefix = "DEMO-";

    /// <summary>006: the plate prefix of the past sample bookings of a real Driver (« AVIS-1 » … « AVIS-5 »).</summary>
    public const string PastPlatePrefix = "AVIS-";

    public static readonly Guid DriverId = new("de0b0000-0000-4000-8000-000000000001");

    public static readonly Guid VehicleId = new("de0b0000-0000-4000-8000-000000000002");
}
