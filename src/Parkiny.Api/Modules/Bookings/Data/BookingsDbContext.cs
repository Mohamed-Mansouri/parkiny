using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Data;

/// <summary>
/// The only context that maps the <c>bookings</c> schema (M2, 004 data-model.md). Its own migrations and
/// migrations history table (<c>bookings.__EFMigrationsHistory</c>). No foreign key into other schemas.
/// </summary>
public sealed class BookingsDbContext(DbContextOptions<BookingsDbContext> options) : DbContext(options)
{
    public const string Schema = "bookings";

    /// <summary>
    /// Filter of the "active" indexes: every booking that is not cancelled or expired (005 D4). Written with
    /// <c>&lt;&gt;</c> and <c>AND</c>: SQL Server's filtered indexes don't accept <c>NOT IN</c>.
    /// </summary>
    public const string ActiveFilter = "[Status] <> 'Cancelled' AND [Status] <> 'Expired'";

    /// <summary>005: the pending bookings, by payment deadline, for the expiry sweep.</summary>
    public const string PendingFilter = "[Status] = 'Pending'";

    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Booking>(e =>
        {
            e.ToTable("Bookings");
            e.HasKey(b => b.Id);
            e.Property(b => b.Code).HasMaxLength(Booking.CodeLength).IsFixedLength().IsUnicode(false).IsRequired();
            e.Property(b => b.Plate).HasMaxLength(Booking.PlateMaxLength).IsRequired();
            e.Property(b => b.SpaceCode).HasMaxLength(Booking.SpaceCodeMaxLength).IsRequired();
            e.Property(b => b.LevelName).HasMaxLength(Booking.LevelNameMaxLength).IsRequired();
            e.Property(b => b.SpaceType).HasConversion<string>().HasMaxLength(10);
            e.Property(b => b.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(b => b.CancelledBy).HasConversion<string>().HasMaxLength(10);
            e.Property(b => b.CancelReason).HasMaxLength(Booking.CancelReasonMaxLength);
            e.Property(b => b.StartUtc).HasColumnType("datetime2");
            e.Property(b => b.EndUtc).HasColumnType("datetime2");
            e.Property(b => b.PaymentDueUtc).HasColumnType("datetime2");

            e.HasIndex(b => b.Code).IsUnique().HasDatabaseName("IX_Bookings_Code");
            e.HasIndex(b => new { b.SpaceId, b.StartUtc, b.EndUtc }).HasFilter(ActiveFilter).HasDatabaseName("IX_Bookings_Space_Time");
            e.HasIndex(b => new { b.VehicleId, b.StartUtc, b.EndUtc }).HasFilter(ActiveFilter).HasDatabaseName("IX_Bookings_Vehicle_Time");
            e.HasIndex(b => new { b.DriverId, b.EndUtc }).HasFilter(ActiveFilter).HasDatabaseName("IX_Bookings_Driver_End");
            e.HasIndex(b => new { b.ParkingId, b.StartUtc }).HasDatabaseName("IX_Bookings_Parking_Time");
            e.HasIndex(b => b.PaymentDueUtc).HasFilter(PendingFilter).HasDatabaseName("IX_Bookings_Pending_Due");
        });
    }

    /// <summary>
    /// Reads every <see cref="DateTime"/> as UTC (the column holds UTC, research.md R4), so callers never get
    /// an unspecified kind back.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    private sealed class UtcDateTimeConverter()
        : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
