using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// The <c>feedback</c> schema (006 T003, T008; data-model.md): the unique index of reviews, the filtered unique index of
/// complaints, the stars check, the cascades, and the moderation history that has no foreign key (decision D4).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FeedbackSchemaTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public FeedbackSchemaTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<(TestParking Parking, SeededDriver Driver, IReadOnlyDictionary<Parkiny.Shared.Bookings.BookingStatus, Parkiny.Api.Modules.Bookings.Data.Booking> Bookings)> SeedAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        return (parking, actors.Driver, bookings);
    }

    [Fact]
    public async Task The_migration_creates_the_five_tables_in_the_feedback_schema()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        var tables = await db.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME AS [Value] FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'feedback' AND TABLE_TYPE = 'BASE TABLE'")
            .ToListAsync();
        Assert.Equal(
            ["ComplaintMessages", "Complaints", "ReviewModerations", "ReviewReplies", "Reviews", "__EFMigrationsHistory"], // ordinal order
            tables.Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public async Task A_second_review_of_a_booking_is_refused_by_the_unique_index()
    {
        var (_, _, bookings) = await SeedAsync();
        var ended = bookings[Parkiny.Shared.Bookings.BookingStatus.Ended];
        await _api.SeedReviewAsync(ended);

        await Assert.ThrowsAsync<DbUpdateException>(() => _api.SeedReviewAsync(ended, stars: 2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task Stars_outside_1_to_5_are_refused_by_the_check_constraint(int stars)
    {
        var (_, _, bookings) = await SeedAsync();
        await Assert.ThrowsAsync<DbUpdateException>(
            () => _api.SeedReviewAsync(bookings[Parkiny.Shared.Bookings.BookingStatus.Ended], stars));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task Stars_at_both_ends_are_accepted(int stars)
    {
        var (_, _, bookings) = await SeedAsync();
        var review = await _api.SeedReviewAsync(bookings[Parkiny.Shared.Bookings.BookingStatus.Ended], stars);

        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Equal(stars, (await db.Reviews.SingleAsync(r => r.Id == review.Id)).Stars);
    }

    [Fact]
    public async Task A_second_non_final_complaint_is_refused_but_one_after_a_final_one_is_allowed()
    {
        var (_, _, bookings) = await SeedAsync();
        var booking = bookings[Parkiny.Shared.Bookings.BookingStatus.Upcoming];
        var first = await _api.SeedComplaintAsync(booking);

        // Open and InProgress both count as non-final.
        await Assert.ThrowsAsync<DbUpdateException>(() => _api.SeedComplaintAsync(booking));
        await SetStatusAsync(first.Id, ComplaintStatus.InProgress);
        await Assert.ThrowsAsync<DbUpdateException>(() => _api.SeedComplaintAsync(booking));

        // After Resolved a new one is allowed; after Rejected too.
        await SetStatusAsync(first.Id, ComplaintStatus.Resolved);
        var second = await _api.SeedComplaintAsync(booking);
        await SetStatusAsync(second.Id, ComplaintStatus.Rejected);
        await _api.SeedComplaintAsync(booking);

        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Equal(3, await db.Complaints.CountAsync(c => c.BookingId == booking.Id));
    }

    [Fact]
    public async Task Two_complaints_of_different_bookings_can_be_open_together()
    {
        var (_, _, bookings) = await SeedAsync();
        await _api.SeedComplaintAsync(bookings[Parkiny.Shared.Bookings.BookingStatus.Upcoming]);
        await _api.SeedComplaintAsync(bookings[Parkiny.Shared.Bookings.BookingStatus.Ended]);

        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Equal(2, await db.Complaints.CountAsync());
    }

    [Fact]
    public async Task A_second_reply_to_a_review_is_refused_and_the_reply_goes_with_its_review()
    {
        var (_, _, bookings) = await SeedAsync();
        var review = await _api.SeedReviewAsync(bookings[Parkiny.Shared.Bookings.BookingStatus.Ended]);

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewReplies.Add(NewReply(review.Id));
            await db.SaveChangesAsync();
        }

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewReplies.Add(NewReply(review.Id));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Reviews.Where(r => r.Id == review.Id).ExecuteDeleteAsync();
            Assert.Equal(0, await db.ReviewReplies.CountAsync());
        }
    }

    [Fact]
    public async Task The_messages_go_with_their_complaint()
    {
        var (_, driver, bookings) = await SeedAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[Parkiny.Shared.Bookings.BookingStatus.Upcoming]);

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ComplaintMessages.Add(new ComplaintMessage
            {
                Id = Guid.NewGuid(),
                ComplaintId = complaint.Id,
                AuthorId = driver.Id,
                AuthorRole = AuthorRole.Driver,
                Text = "Bonjour",
                CreatedAt = BookingTestData.Now,
            });
            await db.SaveChangesAsync();
        }

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Complaints.Where(c => c.Id == complaint.Id).ExecuteDeleteAsync();
            Assert.Equal(0, await db.ComplaintMessages.CountAsync());
        }
    }

    [Fact]
    public async Task The_moderation_history_survives_the_deletion_of_its_review()
    {
        var (_, _, bookings) = await SeedAsync();
        var review = await _api.SeedReviewAsync(bookings[Parkiny.Shared.Bookings.BookingStatus.Ended]);

        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewModerations.Add(new ReviewModeration
            {
                Id = Guid.NewGuid(),
                ReviewId = review.Id,
                Action = ModerationAction.Hidden,
                Reason = "Propos injurieux",
                AdminId = Guid.NewGuid(),
                At = BookingTestData.Now,
            });
            await db.SaveChangesAsync();
        }

        await using var check = _sql.CreateFeedbackDbContext();
        await check.Reviews.Where(r => r.Id == review.Id).ExecuteDeleteAsync();
        Assert.Equal(1, await check.ReviewModerations.CountAsync(m => m.ReviewId == review.Id));
    }

    [Fact]
    public async Task Review_columns_keep_the_lengths_and_types_of_the_data_model()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        var columns = await db.Database
            .SqlQueryRaw<ColumnInfo>(
                "SELECT TABLE_NAME + '.' + COLUMN_NAME AS [Name], DATA_TYPE AS [Type], ISNULL(CHARACTER_MAXIMUM_LENGTH, 0) AS [Length] "
                + "FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'feedback'")
            .ToListAsync();
        var byName = columns.ToDictionary(c => c.Name);

        Assert.Equal(("nvarchar", 500), (byName["Reviews.Comment"].Type, byName["Reviews.Comment"].Length));
        Assert.Equal(("nvarchar", 500), (byName["ReviewReplies.Text"].Type, byName["ReviewReplies.Text"].Length));
        Assert.Equal(("nvarchar", 1000), (byName["Complaints.Description"].Type, byName["Complaints.Description"].Length));
        Assert.Equal(("nvarchar", 1000), (byName["ComplaintMessages.Text"].Type, byName["ComplaintMessages.Text"].Length));
        Assert.Equal(("nvarchar", 300), (byName["ReviewModerations.Reason"].Type, byName["ReviewModerations.Reason"].Length));
        Assert.Equal("tinyint", byName["Reviews.Stars"].Type);
        Assert.Equal("tinyint", byName["Complaints.Status"].Type);
        Assert.Equal("datetime2", byName["Reviews.BookingStartUtc"].Type);
        Assert.Equal("datetimeoffset", byName["Reviews.CreatedAt"].Type);
    }

    private async Task SetStatusAsync(Guid complaintId, ComplaintStatus status)
    {
        await using var db = _sql.CreateFeedbackDbContext();
        await db.Complaints.Where(c => c.Id == complaintId).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status));
    }

    private static ReviewReply NewReply(Guid reviewId) => new()
    {
        Id = Guid.NewGuid(),
        ReviewId = reviewId,
        OwnerId = Guid.NewGuid(),
        Text = "Merci de votre visite",
        CreatedAt = BookingTestData.Now,
    };

    private sealed record ColumnInfo(string Name, string Type, int Length);
}
