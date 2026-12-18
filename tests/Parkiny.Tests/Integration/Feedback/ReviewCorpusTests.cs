using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Reviews.Analysis;
using Parkiny.Api.Modules.Reviews.Contracts;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// <see cref="ReviewCorpus"/> (009 T004, decision D1): visible reviews with a comment, newest 50, with the id and the stamp;
/// the same reviews in the same order as <see cref="IReviewTexts"/>.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewCorpusTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReviewCorpusTests(SqlServerFixture sql)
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

    private Task<IReadOnlyList<CorpusReview>> CorpusAsync(Guid parkingId) =>
        WithScopeAsync(sp => sp.GetRequiredService<ReviewCorpus>().GetAsync(parkingId));

    [Fact]
    public async Task Hidden_and_stars_only_reviews_are_excluded()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        var kept = await _api.SeedReviewForParkingAsync(parkingId, 4, "Propre et calme");
        await _api.SeedReviewForParkingAsync(parkingId, 1, "Caché", hidden: true);
        await _api.SeedReviewForParkingAsync(parkingId, 5);
        await _api.SeedReviewForParkingAsync(parkingId, 5, "");
        await _api.SeedReviewForParkingAsync(Guid.NewGuid(), 3, "Autre parking");

        var corpus = await CorpusAsync(parkingId);

        var only = Assert.Single(corpus);
        Assert.Equal(kept.Id, only.Id);
        Assert.Equal(4, only.Stars);
        Assert.Equal("Propre et calme", only.Comment);
    }

    [Fact]
    public async Task Fifty_one_reviews_give_the_newest_fifty()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        var oldest = await _api.SeedReviewForParkingAsync(parkingId, 3, "Le plus ancien", createdAt: BookingTestData.Now.AddDays(-100));
        for (var i = 1; i <= 50; i++)
        {
            await _api.SeedReviewForParkingAsync(parkingId, 4, $"Avis {i}", createdAt: BookingTestData.Now.AddDays(-i));
        }

        var corpus = await CorpusAsync(parkingId);

        Assert.Equal(50, corpus.Count);
        Assert.DoesNotContain(corpus, r => r.Id == oldest.Id);
        Assert.Equal("Avis 1", corpus[0].Comment);
        Assert.Equal("Avis 50", corpus[^1].Comment);
    }

    [Fact]
    public async Task The_stamp_is_the_creation_then_the_edit_in_utc()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        var created = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(1));
        var review = await _api.SeedReviewForParkingAsync(parkingId, 4, "Bien", createdAt: created);

        var before = Assert.Single(await CorpusAsync(parkingId));
        Assert.Equal(created.UtcDateTime, before.Stamp);
        Assert.Equal(DateTimeKind.Utc, before.Stamp.Kind);

        var edited = new DateTimeOffset(2026, 12, 5, 8, 30, 0, TimeSpan.FromHours(1));
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Reviews.Where(r => r.Id == review.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.EditedAt, edited));
        }

        var after = Assert.Single(await CorpusAsync(parkingId));
        Assert.Equal(edited.UtcDateTime, after.Stamp);
        Assert.NotEqual(before.Stamp, after.Stamp);
    }

    [Fact]
    public async Task The_corpus_returns_the_same_reviews_in_the_same_order_as_the_review_texts()
    {
        await _sql.ResetAsync();
        var parkingId = Guid.NewGuid();
        for (var i = 0; i < 12; i++)
        {
            await _api.SeedReviewForParkingAsync(parkingId, 1 + (i % 5), $"Commentaire {i}", createdAt: BookingTestData.Now.AddHours(-i));
        }

        await _api.SeedReviewForParkingAsync(parkingId, 2, "Caché", hidden: true, createdAt: BookingTestData.Now.AddHours(1));
        await _api.SeedReviewForParkingAsync(parkingId, 5, null, createdAt: BookingTestData.Now.AddHours(2));
        await _api.SeedReviewForParkingAsync(parkingId, 3, "", createdAt: BookingTestData.Now.AddHours(3));

        var corpus = await CorpusAsync(parkingId);
        var texts = await WithScopeAsync(sp => sp.GetRequiredService<IReviewTexts>().GetAsync(parkingId, 50));

        Assert.Equal(12, corpus.Count);
        Assert.Equal(
            texts.Select(t => (t.Stars, t.Comment)),
            corpus.Select(c => (c.Stars, c.Comment)));
    }
}
