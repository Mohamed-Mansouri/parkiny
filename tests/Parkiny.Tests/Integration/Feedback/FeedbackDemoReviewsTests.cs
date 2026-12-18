using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Reviews.Demo;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// 009 demo data (T020): <c>seed-feedback-demo --reviews &lt;parkingA&gt; &lt;parkingB&gt; [--remove]</c>: about 25 labelled sample reviews,
/// two abusive, never twice, never a reply, a complaint or an analysis; <c>--remove</c> deletes only them (and the two parkings' stored
/// analyses); it refuses outside Development and on bad arguments; 006's forms are unchanged. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FeedbackDemoReviewsTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public FeedbackDemoReviewsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private ServiceProvider Development(string environment = "Development") =>
        new ServiceCollection()
            .AddSingleton<IHostEnvironment>(new FakeHostEnvironment(environment))
            .AddSingleton<TimeProvider>(_api.Clock)
            .AddScoped<IParkingDirectory>(_ => new ParkingDirectory(_sql.CreateBuilderDbContext()))
            .AddScoped(_ => _sql.CreateFeedbackDbContext())
            .BuildServiceProvider();

    private async Task<(Guid Owner, TestParking A, TestParking B)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var a = await _api.SeedBookingParkingAsync(actors.Owner, name: "Parking A");
        var b = await _api.SeedBookingParkingAsync(actors.Owner, name: "Parking B");
        return (actors.Owner, a, b);
    }

    private static Task<int> RunAsync(IServiceProvider services, StringWriter output, StringWriter error, params string[] args) =>
        FeedbackDemoCommand.RunAsync(services, args, output, error);

    private async Task<int> CountAsync(Guid parkingId)
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.Reviews.CountAsync(r => r.ParkingId == parkingId);
    }

    [Fact]
    public async Task It_creates_about_25_labelled_reviews_with_two_abusive_ones_and_nothing_else()
    {
        var (_, a, b) = await ArrangeAsync();
        using var services = Development();
        var output = new StringWriter();

        var exit = await RunAsync(services, output, new StringWriter(), "seed-feedback-demo", "--reviews", a.Id.ToString(), b.Id.ToString());

        Assert.Equal(FeedbackDemoCommand.Done, exit);
        Assert.Contains("13 sample review(s) created", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("12 sample review(s) created", output.ToString(), StringComparison.Ordinal);
        await using var db = _sql.CreateFeedbackDbContext();
        var reviews = await db.Reviews.AsNoTracking().ToListAsync();
        Assert.Equal(25, reviews.Count);
        Assert.Equal(13, reviews.Count(r => r.ParkingId == a.Id));
        Assert.Equal(12, reviews.Count(r => r.ParkingId == b.Id));
        Assert.All(reviews, r =>
        {
            Assert.StartsWith(FeedbackDemoReviews.Label, r.Comment, StringComparison.Ordinal);
            Assert.Equal(FeedbackDemoReviews.DemoAuthorId, r.AuthorId);
            Assert.InRange(r.Stars, 1, 5);
            Assert.True(r.Comment!.Length <= FeedbackRules.MaxComment);
            Assert.False(r.IsHidden);
        });
        Assert.Single(reviews, r => r.Comment!.EndsWith(FeedbackDemoReviews.InsultingText, StringComparison.Ordinal));
        Assert.Single(reviews, r => r.Comment!.EndsWith(FeedbackDemoReviews.SpamText, StringComparison.Ordinal));
        Assert.Equal(5, reviews.Select(r => r.Stars).Distinct().Count());
        Assert.Equal(0, await db.ReviewReplies.CountAsync() + await db.Complaints.CountAsync() + await db.ReviewAnalyses.CountAsync() + await db.ReviewTags.CountAsync());
    }

    [Fact]
    public async Task A_second_run_adds_nothing()
    {
        var (_, a, b) = await ArrangeAsync();
        using var services = Development();
        string[] args = ["seed-feedback-demo", "--reviews", a.Id.ToString(), b.Id.ToString()];
        await RunAsync(services, new StringWriter(), new StringWriter(), args);
        var output = new StringWriter();

        var exit = await RunAsync(services, output, new StringWriter(), args);

        Assert.Equal(FeedbackDemoCommand.Done, exit);
        Assert.Contains("0 sample review(s) created, 13 already there", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(13, await CountAsync(a.Id));
        Assert.Equal(12, await CountAsync(b.Id));
    }

    [Fact]
    public async Task Remove_deletes_only_the_samples_and_the_analyses_and_leaves_a_real_review_and_the_006_bookings()
    {
        var (owner, a, b) = await ArrangeAsync();
        var real = await _api.SeedReviewForParkingAsync(a.Id, 4, "Un vrai avis", createdAt: BookingTestData.Now);
        using var services = Development();
        string[] args = ["seed-feedback-demo", "--reviews", a.Id.ToString(), b.Id.ToString()];
        await RunAsync(services, new StringWriter(), new StringWriter(), args);
        _api.Assistant.IsAvailable = false;
        await _api.CreateUserClient(owner).RunAsync(a.Id); // stores an analysis of the parking
        Assert.NotNull(await _sql.StoredAsync(a.Id));

        var exit = await RunAsync(services, new StringWriter(), new StringWriter(), [.. args, "--remove"]);

        Assert.Equal(FeedbackDemoCommand.Done, exit);
        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Equal([real.Id], await db.Reviews.Select(r => r.Id).ToListAsync());
        Assert.Equal(0, await db.ReviewAnalyses.CountAsync() + await db.ReviewTags.CountAsync());
    }

    [Fact]
    public async Task It_refuses_outside_development_on_bad_arguments_and_an_unknown_or_archived_parking_and_changes_nothing()
    {
        var (owner, a, b) = await ArrangeAsync();
        var archived = await _api.SeedBookingParkingAsync(owner, Parkiny.Shared.ParkingBuilder.ParkingStatus.Archived, name: "Archivé");

        using var production = Development("Production");
        Assert.Equal(FeedbackDemoCommand.Refused, await RunAsync(production, new StringWriter(), new StringWriter(), "seed-feedback-demo", "--reviews", a.Id.ToString(), b.Id.ToString()));

        using var services = Development();
        string[][] bad =
        [
            ["seed-feedback-demo", "--reviews"],
            ["seed-feedback-demo", "--reviews", a.Id.ToString()],
            ["seed-feedback-demo", "--reviews", a.Id.ToString(), "not-a-guid"],
            ["seed-feedback-demo", "--reviews", a.Id.ToString(), a.Id.ToString()],
            ["seed-feedback-demo", "--reviews", a.Id.ToString(), b.Id.ToString(), "--delete"],
            ["seed-feedback-demo", "--reviews", a.Id.ToString(), Guid.NewGuid().ToString()],
            ["seed-feedback-demo", "--reviews", a.Id.ToString(), archived.Id.ToString()],
        ];
        foreach (var args in bad)
        {
            var error = new StringWriter();
            Assert.Equal(FeedbackDemoCommand.Failed, await RunAsync(services, new StringWriter(), error, args));
            Assert.Contains("Nothing was changed", error.ToString(), StringComparison.Ordinal);
        }

        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Equal(0, await db.Reviews.CountAsync());
    }

    [Fact]
    public async Task The_006_form_still_works_and_the_host_never_runs_the_command_by_itself()
    {
        var (_, a, b) = await ArrangeAsync();
        using var services = Development();
        var error = new StringWriter();

        // The 006 form needs two GUIDs of a parking and a user: with the --reviews flag in place of the parking it is not mistaken for it.
        var exit = await RunAsync(services, new StringWriter(), error, "seed-feedback-demo", Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        Assert.Equal(FeedbackDemoCommand.Failed, exit);
        Assert.Contains("does not exist", error.ToString(), StringComparison.Ordinal);

        Assert.Equal(0, await CountAsync(a.Id) + await CountAsync(b.Id)); // starting the API under test created no sample
        Assert.False(FeedbackDemoCommand.IsRequested([]));
    }

    [Fact]
    public async Task An_analysis_of_the_sample_set_gives_themes_and_the_ai_flags_the_abusive_one()
    {
        var (owner, a, b) = await ArrangeAsync();
        using var services = Development();
        await RunAsync(services, new StringWriter(), new StringWriter(), "seed-feedback-demo", "--reviews", a.Id.ToString(), b.Id.ToString());
        var client = _api.CreateUserClient(owner);
        var admin = await _api.SeedUserAsync([Parkiny.Shared.Core.Role.Administrator]);

        _api.Assistant.IsAvailable = false;
        var rules = await client.RunAsync(a.Id);
        Assert.Equal(13, rules.Analysis!.ReviewCount);
        var themes = rules.Analysis.Themes.Select(t => t.Theme).ToList();
        Assert.Contains("cleanliness", themes);
        Assert.Contains("price", themes);

        // The insulting sample is index 11 of the first parking: the 12th newest review (position 12).
        _api.Assistant.IsAvailable = true;
        _api.Assistant.Answer = ReviewAnalysisTestData.Answer(13, flagged: 12);
        var ai = await client.RunAsync(a.Id);
        Assert.Equal("ai", ai.Analysis!.Source);

        var flagged = await _api.CreateUserClient(admin).GetFromJsonListAsync($"/api/feedback/admin/reviews?aiFlagged=true&parkingId={a.Id}");
        var one = Assert.Single(flagged);
        Assert.EndsWith(FeedbackDemoReviews.InsultingText, one.Comment, StringComparison.Ordinal);
    }
}

internal static class AdminListExtensions
{
    public static async Task<IReadOnlyList<AdminReviewDto>> GetFromJsonListAsync(this HttpClient client, string url) =>
        (await System.Net.Http.Json.HttpClientJsonExtensions.GetFromJsonAsync<List<AdminReviewDto>>(client, url))!;
}
