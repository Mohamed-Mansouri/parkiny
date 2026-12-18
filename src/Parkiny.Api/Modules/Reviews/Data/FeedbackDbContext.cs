using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>
/// The only context that maps the <c>feedback</c> schema (M4, 006 data-model.md). Its own migrations and migrations
/// history table (<c>feedback.__EFMigrationsHistory</c>). No foreign key into other schemas: ids of bookings,
/// parkings and users are plain columns (constitution I). Enums are stored as <c>tinyint</c>.
/// </summary>
public sealed class FeedbackDbContext(DbContextOptions<FeedbackDbContext> options) : DbContext(options)
{
    public const string Schema = "feedback";

    /// <summary>The complaints that count for the one-per-booking rule: <c>Open</c> and <c>InProgress</c> (FR-010).</summary>
    public const string NonFinalFilter = "[Status] IN (0, 1)";

    public DbSet<Review> Reviews => Set<Review>();

    public DbSet<ReviewReply> ReviewReplies => Set<ReviewReply>();

    public DbSet<ReviewModeration> ReviewModerations => Set<ReviewModeration>();

    public DbSet<Complaint> Complaints => Set<Complaint>();

    public DbSet<ComplaintMessage> ComplaintMessages => Set<ComplaintMessage>();

    public DbSet<ReviewAnalysis> ReviewAnalyses => Set<ReviewAnalysis>();

    public DbSet<ReviewTag> ReviewTags => Set<ReviewTag>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Review>(e =>
        {
            e.ToTable("Reviews", t => t.HasCheckConstraint("CK_Reviews_Stars", "[Stars] BETWEEN 1 AND 5"));
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Stars).HasConversion<byte>(); // tinyint, 1–5 by the check constraint
            e.Property(r => r.Comment).HasMaxLength(FeedbackRules.MaxComment);
            e.Property(r => r.BookingStartUtc).HasColumnType("datetime2");
            e.Property(r => r.BookingEndUtc).HasColumnType("datetime2");
            e.Property(r => r.IsHidden).HasDefaultValue(false);

            e.HasIndex(r => r.BookingId).IsUnique().HasDatabaseName("IX_Reviews_Booking");
            e.HasIndex(r => new { r.ParkingId, r.IsHidden, r.CreatedAt }).IsDescending(false, false, true).HasDatabaseName("IX_Reviews_Parking_Hidden_Created");
            e.HasIndex(r => new { r.AuthorId, r.CreatedAt }).IsDescending(false, true).HasDatabaseName("IX_Reviews_Author_Created");

            e.HasOne(r => r.Reply).WithOne(p => p.Review).HasForeignKey<ReviewReply>(p => p.ReviewId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReviewReply>(e =>
        {
            e.ToTable("ReviewReplies");
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.Text).HasMaxLength(FeedbackRules.MaxReply).IsRequired();
            e.HasIndex(p => p.ReviewId).IsUnique().HasDatabaseName("IX_ReviewReplies_Review");
        });

        modelBuilder.Entity<ReviewModeration>(e =>
        {
            e.ToTable("ReviewModerations");
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.Action).HasConversion<byte>();
            e.Property(m => m.Reason).HasMaxLength(FeedbackRules.MaxReason);
            // No foreign key to Reviews (D4): the history survives the deletion of the review.
            e.HasIndex(m => m.ReviewId).HasDatabaseName("IX_ReviewModerations_Review");
        });

        modelBuilder.Entity<Complaint>(e =>
        {
            e.ToTable("Complaints");
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.Category).HasConversion<byte>();
            e.Property(c => c.Status).HasConversion<byte>();
            e.Property(c => c.Description).HasMaxLength(FeedbackRules.MaxDescription).IsRequired();
            e.Property(c => c.BookingStartUtc).HasColumnType("datetime2");
            e.Property(c => c.BookingEndUtc).HasColumnType("datetime2");

            // One non-final complaint per booking; a new one is allowed after Resolved or Rejected (FR-010).
            e.HasIndex(c => c.BookingId).IsUnique().HasFilter(NonFinalFilter).HasDatabaseName("IX_Complaints_Booking_NonFinal");
            e.HasIndex(c => new { c.ParkingId, c.Status, c.CreatedAt }).IsDescending(false, false, true).HasDatabaseName("IX_Complaints_Parking_Status_Created");
            e.HasIndex(c => new { c.DriverId, c.CreatedAt }).IsDescending(false, true).HasDatabaseName("IX_Complaints_Driver_Created");
            e.HasIndex(c => new { c.Status, c.CreatedAt }).IsDescending(false, true).HasDatabaseName("IX_Complaints_Status_Created");

            e.HasMany(c => c.Messages).WithOne(m => m.Complaint).HasForeignKey(m => m.ComplaintId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ComplaintMessage>(e =>
        {
            e.ToTable("ComplaintMessages");
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.AuthorRole).HasConversion<byte>();
            e.Property(m => m.Text).HasMaxLength(FeedbackRules.MaxMessage).IsRequired();
            e.HasIndex(m => new { m.ComplaintId, m.CreatedAt }).HasDatabaseName("IX_ComplaintMessages_Complaint_Created");
        });

        // 009: the last AI (or rule-based) analysis of a parking and the tag of each analysed review.
        modelBuilder.Entity<ReviewAnalysis>(e =>
        {
            e.ToTable("ReviewAnalyses");
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).ValueGeneratedNever();
            e.Property(a => a.Source).HasConversion<byte>();
            e.Property(a => a.AiNote).HasMaxLength(20);
            e.Property(a => a.SummaryFr).HasMaxLength(ReviewAnalysisRules.MaxSummary);
            e.Property(a => a.SummaryEn).HasMaxLength(ReviewAnalysisRules.MaxSummary);
            e.Property(a => a.SuggestionsJson).HasColumnType("nvarchar(max)");
            e.Property(a => a.ThemesJson).HasColumnType("nvarchar(max)").IsRequired();
            e.HasIndex(a => a.ParkingId).IsUnique().HasDatabaseName("IX_ReviewAnalyses_Parking");

            e.HasMany(a => a.Tags).WithOne(t => t.Analysis).HasForeignKey(t => t.AnalysisId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReviewTag>(e =>
        {
            // No foreign key to Reviews: the tag may outlive a deleted review. Flags are all null or all set.
            e.ToTable("ReviewTags", t =>
            {
                t.HasCheckConstraint("CK_ReviewTags_Themes", "[Themes] BETWEEN 1 AND 255");
                t.HasCheckConstraint(
                    "CK_ReviewTags_Flag",
                    "([FlagCode] IS NULL AND [FlagReasonFr] IS NULL AND [FlagReasonEn] IS NULL) "
                    + "OR ([FlagCode] IS NOT NULL AND [FlagReasonFr] IS NOT NULL AND [FlagReasonEn] IS NOT NULL)");
            });
            e.HasKey(t => t.ReviewId);
            e.Property(t => t.ReviewId).ValueGeneratedNever();
            e.Property(t => t.Sentiment).HasConversion<byte>();
            e.Property(t => t.Stamp).HasColumnType("datetime2");
            e.Property(t => t.FlagCode).HasConversion<byte?>();
            e.Property(t => t.FlagReasonFr).HasMaxLength(ReviewAnalysisRules.MaxFlagReason);
            e.Property(t => t.FlagReasonEn).HasMaxLength(ReviewAnalysisRules.MaxFlagReason);
            e.HasIndex(t => t.ParkingId).HasDatabaseName("IX_ReviewTags_Parking");
        });
    }
}
