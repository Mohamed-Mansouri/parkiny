extern alias client;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using OwnerFeedback = client::Parkiny.Client.Modules.Reviews.Pages.OwnerFeedback;
using ReviewChips = client::Parkiny.Client.Modules.Reviews.Components.ReviewChips;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// 009 T016: the chips of one review, and on the Owner's page the chips only on analysed reviews and the theme and sentiment filters
/// alone and together (against the real API, the analysis made by the fake assistant).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewChipsAndOwnerFiltersTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public ReviewChipsAndOwnerFiltersTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    [Fact]
    public void The_chips_show_the_sentiment_then_each_theme_in_the_page_language()
    {
        _ui.Services.AddLocalization();
        var tag = new ReviewTagDto(Guid.NewGuid(), "negative", ["cleanliness", "price"]);

        var chips = _ui.Render<ReviewChips>(p => p.Add(c => c.Tag, tag));

        Assert.Equal(
            [T(_ui, "ReviewAi_Sentiment_Negative"), T(_ui, "ReviewAi_Theme_Cleanliness"), T(_ui, "ReviewAi_Theme_Price")],
            chips.FindAll(".chip").Select(c => c.TextContent.Trim()));
        Assert.Single(chips.FindAll(".chip-sentiment"));
        Assert.Equal(2, chips.FindAll(".chip-theme").Count);
    }

    [Fact]
    public void Without_a_tag_nothing_is_rendered()
    {
        _ui.Services.AddLocalization();

        var chips = _ui.Render<ReviewChips>(p => p.Add(c => c.Tag, null));

        Assert.Empty(chips.FindAll(".chip"));
        Assert.Empty(chips.FindAll(".review-chips"));
    }

    [Fact]
    public async Task Chips_show_only_on_analysed_reviews_and_the_filters_narrow_the_list_alone_and_together()
    {
        await _sql.ResetAsync();
        var scene = await _api.ArrangeAsync(commented: 6);
        var state = await scene.Client.RunAsync(scene.Parking.Id);
        var tags = state.Analysis!.Tags;
        Assert.Equal(6, tags.Count);

        // a seventh review arrives after the analysis: it has no tag, so no chips
        var late = await _api.SeedReviewForParkingAsync(scene.Parking.Id, 4, "Arrivé après l'analyse", createdAt: BookingTestData.Now);
        SetUp(_ui, _api, scene.Owner);

        var page = _ui.Render<OwnerFeedback>();

        page.WaitForAssertion(() => Assert.Equal(7, page.FindAll(".review-card").Count), Wait);
        page.WaitForAssertion(() => Assert.Equal(6, page.FindAll(".review-chips").Count), Wait);
        Assert.Empty(page.Find($".review-card[data-review='{late.Id}']").QuerySelectorAll(".review-chips"));

        var theme = tags.SelectMany(t => t.Themes).First();
        var sentiment = tags.First(t => t.Themes.Contains(theme)).Sentiment;

        page.Find("#filter-theme").Change(theme);
        page.WaitForAssertion(() => Assert.Equal(tags.Count(t => t.Themes.Contains(theme)), page.FindAll(".review-card").Count), Wait);

        page.Find("#filter-theme").Change("");
        page.Find("#filter-sentiment").Change(sentiment);
        page.WaitForAssertion(() => Assert.Equal(tags.Count(t => t.Sentiment == sentiment), page.FindAll(".review-card").Count), Wait);

        page.Find("#filter-theme").Change(theme);
        page.WaitForAssertion(
            () => Assert.Equal(tags.Count(t => t.Sentiment == sentiment && t.Themes.Contains(theme)), page.FindAll(".review-card").Count), Wait);

        // a combination that matches nothing says so calmly
        page.Find("#filter-sentiment").Change(sentiment == "positive" ? "negative" : "positive");
        var other = sentiment == "positive" ? "negative" : "positive";
        if (!tags.Any(t => t.Sentiment == other && t.Themes.Contains(theme)))
        {
            page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#owner-no-match")), Wait);
            Assert.Equal(T(_ui, "ReviewAi_NoMatch"), page.Find("#owner-no-match").TextContent.Trim());
        }
    }
}
