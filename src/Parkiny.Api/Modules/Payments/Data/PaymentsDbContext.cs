using Microsoft.EntityFrameworkCore;

namespace Parkiny.Api.Modules.Payments.Data;

/// <summary>
/// The only context that maps the <c>payments</c> schema (M3, 005 data-model.md). Its own migrations and
/// migrations history table (<c>payments.__EFMigrationsHistory</c>). No foreign key into other schemas: ids
/// of parkings, bookings and users are plain columns (constitution I).
/// </summary>
public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public const string Schema = "payments";

    /// <summary>One live successful payment per booking (data-model.md, P-0126 H1).</summary>
    public const string LiveSuccessFilter = "[State] = 'Succeeded' AND [RefundState] = 'None'";

    public DbSet<Rate> Rates => Set<Rate>();

    public DbSet<BookingCharge> BookingCharges => Set<BookingCharge>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<PriceSuggestion> PriceSuggestions => Set<PriceSuggestion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<PriceSuggestion>(e =>
        {
            e.ToTable("PriceSuggestions", t =>
            {
                t.HasCheckConstraint("CK_PriceSuggestions_OldMillimes", "[OldMillimes] BETWEEN 100 AND 100000");
                t.HasCheckConstraint("CK_PriceSuggestions_SuggestedMillimes", "[SuggestedMillimes] BETWEEN 100 AND 100000");
            });
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedNever();
            e.Property(s => s.SpaceType).HasConversion<string>().HasMaxLength(PriceSuggestion.SpaceTypeMaxLength);
            e.Property(s => s.Source).HasConversion<string>().HasMaxLength(PriceSuggestion.SourceMaxLength);
            e.Property(s => s.Confidence).HasConversion<string>().HasMaxLength(PriceSuggestion.ConfidenceMaxLength);
            e.Property(s => s.Limited).HasConversion<string>().HasMaxLength(PriceSuggestion.LimitedMaxLength);
            e.Property(s => s.ReasonCode).HasMaxLength(PriceSuggestion.ReasonCodeMaxLength);
            e.Property(s => s.ReasonFr).HasMaxLength(Parkiny.Shared.Payments.PricingRules.MaxReasonLength);
            e.Property(s => s.ReasonEn).HasMaxLength(Parkiny.Shared.Payments.PricingRules.MaxReasonLength);
            e.Property(s => s.AiNote).HasMaxLength(PriceSuggestion.AiNoteMaxLength);
            e.Property(s => s.Decision).HasConversion<string>().HasMaxLength(PriceSuggestion.DecisionMaxLength);

            e.HasIndex(s => new { s.ParkingId, s.CreatedAt }).HasDatabaseName("IX_PriceSuggestions_Parking_Created");
            e.HasIndex(s => s.ParkingId).HasFilter("[Decision] = 'None'").HasDatabaseName("IX_PriceSuggestions_Parking_Undecided");
        });

        modelBuilder.Entity<Rate>(e =>
        {
            e.ToTable("Rates", t => t.HasCheckConstraint("CK_Rates_HourlyMillimes", "[HourlyMillimes] BETWEEN 100 AND 100000"));
            e.HasKey(r => new { r.ParkingId, r.SpaceType });
            e.Property(r => r.SpaceType).HasConversion<string>().HasMaxLength(10);
        });

        modelBuilder.Entity<BookingCharge>(e =>
        {
            e.ToTable("BookingCharges", t => t.HasCheckConstraint("CK_BookingCharges_Quarters", "[Quarters] BETWEEN 1 AND 96"));
            e.HasKey(c => c.BookingId);
            e.Property(c => c.BookingId).ValueGeneratedNever();
            e.Property(c => c.SpaceType).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(c => c.DriverId).HasDatabaseName("IX_BookingCharges_Driver");
        });

        modelBuilder.Entity<Payment>(e =>
        {
            e.ToTable("Payments");
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.Reference).HasMaxLength(Payment.ReferenceLength).IsFixedLength().IsUnicode(false).IsRequired();
            e.Property(p => p.Provider).HasMaxLength(Payment.ProviderMaxLength).IsRequired();
            e.Property(p => p.GatewayOrderId).HasMaxLength(Payment.GatewayOrderIdMaxLength);
            e.Property(p => p.State).HasConversion<string>().HasMaxLength(10);
            e.Property(p => p.RefundState).HasConversion<string>().HasMaxLength(10);
            e.Property(p => p.RefundReason).HasConversion<string>().HasMaxLength(12);
            e.Property(p => p.RefundLastError).HasMaxLength(Payment.RefundLastErrorMaxLength);
            e.Property(p => p.SimulatedOutcome).HasConversion<string>().HasMaxLength(10);

            e.HasIndex(p => p.Reference).IsUnique().HasDatabaseName("IX_Payments_Reference");
            e.HasIndex(p => p.GatewayOrderId).IsUnique().HasFilter("[GatewayOrderId] IS NOT NULL").HasDatabaseName("IX_Payments_GatewayOrderId");
            // Two indexes on BookingId: named, so EF keeps them apart.
            e.HasIndex(p => p.BookingId, "IX_Payments_Booking");
            e.HasIndex(p => p.BookingId, "IX_Payments_Booking_LiveSuccess").IsUnique().HasFilter(LiveSuccessFilter);
            e.HasIndex(p => new { p.DriverId, p.StartedAt }).HasDatabaseName("IX_Payments_Driver_Started");
            e.HasIndex(p => new { p.ParkingId, p.SettledAt }).HasDatabaseName("IX_Payments_Parking_Settled");
            e.HasIndex(p => new { p.RefundState, p.RefundNextTryAt }).HasFilter("[RefundState] = 'Requested'").HasDatabaseName("IX_Payments_Refund_Due");
        });
    }
}
