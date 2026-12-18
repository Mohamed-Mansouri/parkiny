using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Reviews.Contracts;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// M4's two interfaces (006 T005, T006, T008; SC-003, decision D5): <see cref="IReviewsDirectory"/> averages the visible
/// reviews only, to one decimal half up, one call for several parkings; <see cref="IReviewTexts"/> returns visible
/// non-empty comments with their stars and nothing else.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewsDirectoryTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReviewsDirectoryTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<IReadOnlyDictionary<Guid, RatingSummary>> RatingsAsync(params Guid[] parkingIds) =>
        WithScopeAsync(sp => sp.GetRequiredService<IReviewsDirectory>().GetRatingsAsync(parkingIds));

    private Task<IReadOnlyList<ReviewText>> TextsAsync(Guid parkingId, int? max = null) =>
        WithScopeAsync(sp => max is { } m
            ? sp.GetRequiredService<IReviewTexts>().GetAsync(parkingId, m)
            : sp.GetRequiredService<IReviewTexts>().GetAsync(parkingId));

    [Fact]
    public async Task A_parking_without_review_is_absent()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();

        var ratings = await RatingsAsync(parkingId);

        Assert.DoesNotContain(parkingId, ratings.Keys);
        Assert.Empty(await RatingsAsync());
    }

    [Fact]
    public async Task One_review_gives_its_stars_and_a_count_of_one()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        await _api.SeedReviewForParkingAsync(parkingId, 4);

        var rating = (await RatingsAsync(parkingId))[parkingId];

        Assert.Equal(4.0, rating.Average);
        Assert.Equal(1, rating.Count);
    }

    [Fact]
    public async Task The_average_ignores_hidden_reviews_and_changes_back_when_restored()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        await _api.SeedReviewForParkingAsync(parkingId, 5);
        var hidden = await _api.SeedReviewForParkingAsync(parkingId, 1);

        // Both visible: (5 + 1) / 2 = 3.0.
        Assert.Equal(new RatingSummary(3.0, 2), (await RatingsAsync(parkingId))[parkingId]);

        await SetHiddenAsync(hidden.Id, true);
        Assert.Equal(new RatingSummary(5.0, 1), (await RatingsAsync(parkingId))[parkingId]);

        await SetHiddenAsync(hidden.Id, false);
        Assert.Equal(new RatingSummary(3.0, 2), (await RatingsAsync(parkingId))[parkingId]);
    }

    [Fact]
    public async Task A_parking_with_only_hidden_reviews_is_absent()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        await _api.SeedReviewForParkingAsync(parkingId, 2, hidden: true);
        await _api.SeedReviewForParkingAsync(parkingId, 3, hidden: true);

        Assert.DoesNotContain(parkingId, (await RatingsAsync(parkingId)).Keys);
    }

    [Theory]
    [InlineData(new[] { 3, 3, 3, 4 }, 3.3, 4)] // 3.25 rounds half up
    [InlineData(new[] { 4, 4, 4, 5 }, 4.3, 4)] // 4.25
    [InlineData(new[] { 3, 3, 4 }, 3.3, 3)] // 3.333…
    [InlineData(new[] { 4, 5, 5 }, 4.7, 3)] // 4.667
    [InlineData(new[] { 5, 5 }, 5.0, 2)]
    public async Task The_average_has_one_decimal_rounded_half_up(int[] stars, double average, int count)
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        foreach (var s in stars)
        {
            await _api.SeedReviewForParkingAsync(parkingId, s);
        }

        Assert.Equal(new RatingSummary(average, count), (await RatingsAsync(parkingId))[parkingId]);
    }

    [Fact]
    public async Task One_call_answers_several_parkings_and_leaves_out_the_ones_without_review()
    {
        await _sql.ResetAsync();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var none = Guid.NewGuid();
        await _api.SeedReviewForParkingAsync(a, 5);
        await _api.SeedReviewForParkingAsync(a, 4);
        await _api.SeedReviewForParkingAsync(b, 2);

        var ratings = await RatingsAsync(a, b, none, a);

        Assert.Equal(2, ratings.Count);
        Assert.Equal(new RatingSummary(4.5, 2), ratings[a]);
        Assert.Equal(new RatingSummary(2.0, 1), ratings[b]);
        Assert.DoesNotContain(none, ratings.Keys);
    }

    [Fact]
    public async Task Texts_leave_out_hidden_and_empty_comments_and_come_newest_first()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        var t = BookingTestData.Now;
        await _api.SeedReviewForParkingAsync(parkingId, 3, "Ancien", createdAt: t.AddDays(-3));
        await _api.SeedReviewForParkingAsync(parkingId, 5, "Récent", createdAt: t.AddDays(-1));
        await _api.SeedReviewForParkingAsync(parkingId, 4, "Milieu", createdAt: t.AddDays(-2));
        await _api.SeedReviewForParkingAsync(parkingId, 1, "Masqué", hidden: true, createdAt: t);
        await _api.SeedReviewForParkingAsync(parkingId, 2, comment: null, createdAt: t);
        await _api.SeedReviewForParkingAsync(Guid.NewGuid(), 5, "Autre parking", createdAt: t);

        var texts = await TextsAsync(parkingId);

        Assert.Equal(
            [new ReviewText(5, "Récent"), new ReviewText(4, "Milieu"), new ReviewText(3, "Ancien")],
            texts);
    }

    [Fact]
    public async Task Texts_honour_the_default_the_cap_and_a_small_maximum()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            var start = BookingTestData.Now.UtcDateTime.AddHours(-3);
            for (var i = 0; i < 210; i++)
            {
                db.Reviews.Add(new Parkiny.Api.Modules.Reviews.Data.Review
                {
                    Id = Guid.NewGuid(),
                    BookingId = Guid.NewGuid(),
                    ParkingId = parkingId,
                    AuthorId = Guid.NewGuid(),
                    Stars = 1 + (i % 5),
                    Comment = $"Avis {i}",
                    BookingStartUtc = start,
                    BookingEndUtc = start.AddHours(2),
                    CreatedAt = BookingTestData.Now.AddMinutes(-i),
                });
            }

            await db.SaveChangesAsync();
        }

        Assert.Equal(50, (await TextsAsync(parkingId)).Count);
        Assert.Equal(200, (await TextsAsync(parkingId, 5000)).Count);
        Assert.Equal(200, (await TextsAsync(parkingId, 200)).Count);
        Assert.Equal(3, (await TextsAsync(parkingId, 3)).Count);
        Assert.Empty(await TextsAsync(parkingId, 0));
        Assert.Empty(await TextsAsync(parkingId, -4));
        Assert.Equal("Avis 0", (await TextsAsync(parkingId, 1)).Single().Comment); // the newest
    }

    [Fact]
    public void A_review_text_carries_only_the_stars_and_the_comment()
    {
        // Nothing about the author, the booking, the user or the date can leave through the 009 extension point.
        var properties = typeof(ReviewText).GetProperties().Select(p => p.Name).Order().ToList();
        Assert.Equal(["Comment", "Stars"], properties);
    }

    [Fact]
    public void A_rating_summary_carries_only_the_average_and_the_count()
    {
        var properties = typeof(RatingSummary).GetProperties().Select(p => p.Name).Order().ToList();
        Assert.Equal(["Average", "Count"], properties);
    }

    private async Task SetHiddenAsync(Guid reviewId, bool hidden)
    {
        await using var db = _sql.CreateFeedbackDbContext();
        await db.Reviews
            .Where(r => r.Id == reviewId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.IsHidden, hidden));
    }
}
