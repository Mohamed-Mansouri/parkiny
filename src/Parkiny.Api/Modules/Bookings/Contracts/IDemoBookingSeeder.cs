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
}

/// <summary>How many demo bookings were deleted and created.</summary>
public sealed record DemoSeedResult(int Removed, int Created);

/// <summary>What marks a booking as demo data: the plate prefix and a driver id that has no user row.</summary>
public static class DemoBookings
{
    public const string PlatePrefix = "DEMO-";

    public static readonly Guid DriverId = new("de0b0000-0000-4000-8000-000000000001");

    public static readonly Guid VehicleId = new("de0b0000-0000-4000-8000-000000000002");
}
