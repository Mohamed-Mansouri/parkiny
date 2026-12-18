using Microsoft.EntityFrameworkCore;
using System.Text.Json;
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
    public async Task The_migration_creates_the_seven_tables_in_the_feedback_schema()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        var tables = await db.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME AS [Value] FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'feedback' AND TABLE_TYPE = 'BASE TABLE'")
            .ToListAsync();
        Assert.Equal(
            ["ComplaintMessages", "Complaints", "ReviewAnalyses", "ReviewModerations", "ReviewReplies", "ReviewTags", "Reviews", "__EFMigrationsHistory"], // ordinal order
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

    private static ReviewAnalysis NewAnalysis(Guid parkingId) => new()
    {
        Id = Guid.NewGuid(),
        ParkingId = parkingId,
        RequestedBy = Guid.NewGuid(),
        Source = AnalysisSource.Ai,
        CreatedAt = BookingTestData.Now,
        ReviewCount = 12,
        PositivePercent = 60,
        NeutralPercent = 20,
        NegativePercent = 20,
        SummaryFr = "Résumé.",
        SummaryEn = "Summary.",
        ThemesJson = "[]",
    };

    private static ReviewTag NewTag(ReviewAnalysis analysis, int themes = 1) => new()
    {
        ReviewId = Guid.NewGuid(),
        AnalysisId = analysis.Id,
        ParkingId = analysis.ParkingId,
        Sentiment = ReviewSentiment.Positive,
        Themes = (short)themes,
        Stamp = BookingTestData.Now.UtcDateTime,
    };

    [Fact]
    public async Task A_second_analysis_of_a_parking_is_refused_by_the_unique_index()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewAnalyses.Add(NewAnalysis(parkingId));
            await db.SaveChangesAsync();
        }

        await using var again = _sql.CreateFeedbackDbContext();
        again.ReviewAnalyses.Add(NewAnalysis(parkingId));
        await Assert.ThrowsAsync<DbUpdateException>(() => again.SaveChangesAsync());
    }

    [Fact]
    public async Task The_tags_go_with_their_analysis_and_have_no_foreign_key_to_reviews()
    {
        await _sql.ResetAsync();
        var analysis = NewAnalysis(Guid.NewGuid());
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewAnalyses.Add(analysis);
            db.ReviewTags.Add(NewTag(analysis)); // the review id exists nowhere: accepted
            db.ReviewTags.Add(NewTag(analysis, 2));
            await db.SaveChangesAsync();
        }

        await using var check = _sql.CreateFeedbackDbContext();
        Assert.Equal(2, await check.ReviewTags.CountAsync());
        await check.ReviewAnalyses.Where(a => a.Id == analysis.Id).ExecuteDeleteAsync();
        Assert.Equal(0, await check.ReviewTags.CountAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(256)]
    public async Task Tag_themes_outside_1_to_255_are_refused_by_the_check_constraint(int themes)
    {
        await _sql.ResetAsync();
        var analysis = NewAnalysis(Guid.NewGuid());
        await using var db = _sql.CreateFeedbackDbContext();
        db.ReviewAnalyses.Add(analysis);
        db.ReviewTags.Add(NewTag(analysis, themes));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task A_flag_is_all_null_or_all_set()
    {
        await _sql.ResetAsync();
        var analysis = NewAnalysis(Guid.NewGuid());
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewAnalyses.Add(analysis);
            var ok = NewTag(analysis);
            ok.FlagCode = ReviewFlagCode.Insulting;
            ok.FlagReasonFr = "Insulte";
            ok.FlagReasonEn = "Insult";
            db.ReviewTags.Add(ok);
            await db.SaveChangesAsync();
        }

        await using var bad = _sql.CreateFeedbackDbContext();
        var half = NewTag(analysis);
        half.FlagCode = ReviewFlagCode.Spam; // no reasons
        bad.ReviewTags.Add(half);
        await Assert.ThrowsAsync<DbUpdateException>(() => bad.SaveChangesAsync());
    }

    [Fact]
    public async Task Accent_heavy_maximum_length_suggestions_and_themes_round_trip_unchanged()
    {
        await _sql.ResetAsync();
        var options = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var fr = new string('é', ReviewAnalysisRules.MaxSuggestion);
        var en = new string('ç', ReviewAnalysisRules.MaxSuggestion);
        var suggestions = JsonSerializer.Serialize(Enumerable.Range(0, 3).Select(_ => new { fr, en }), options);
        var themes = JsonSerializer.Serialize(
            ReviewAnalysisRules.Themes.Take(5).Select(t => new { theme = ReviewAnalysisRules.ThemeCode(t), count = 12, sentiment = "positive" }), options);
        var analysis = NewAnalysis(Guid.NewGuid());
        analysis.SummaryFr = new string('à', ReviewAnalysisRules.MaxSummary);
        analysis.SummaryEn = new string('ü', ReviewAnalysisRules.MaxSummary);
        analysis.SuggestionsJson = suggestions;
        analysis.ThemesJson = themes;
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewAnalyses.Add(analysis);
            await db.SaveChangesAsync();
        }

        await using var check = _sql.CreateFeedbackDbContext();
        var back = await check.ReviewAnalyses.AsNoTracking().SingleAsync(a => a.Id == analysis.Id);
        Assert.Equal(suggestions, back.SuggestionsJson);
        Assert.Equal(themes, back.ThemesJson);
        Assert.Equal(analysis.SummaryFr, back.SummaryFr);
        Assert.Equal(analysis.SummaryEn, back.SummaryEn);
        var parsed = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(back.SuggestionsJson!)!;
        Assert.Equal(3, parsed.Count);
        Assert.All(parsed, x => { Assert.Equal(fr, x["fr"]); Assert.Equal(en, x["en"]); });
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
