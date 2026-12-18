extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using PriceSuggestions = client::Parkiny.Client.Modules.Payments.Components.PriceSuggestions;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Payments;

/// <summary>
/// 008 US4 (T039): the history under the « Tarifs » suggestions: the empty message, both decisions listed right after
/// apply and ignore (and after a reload), undecided rows never in the list.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PriceSuggestionHistoryComponentTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();
    private IRenderedComponent<MudDialogProvider> _dialogs = default!;

    public PriceSuggestionHistoryComponentTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private static string Money(int millimes) => Parkiny.Shared.Payments.Money.Format(millimes, CultureInfo.CurrentCulture);

    private async Task<(TestParking Parking, Guid Owner, IRenderedComponent<PriceSuggestions> Page)> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, withRates: false);
        await _api.SetRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 2000));
        var driver = await _api.SeedDriverAsync(plates: "123TU4567");
        await _api.SeedPastBookingsAsync(parking, driver, "A01", Utc(-1, 10), 12);
        _api.Assistant.IsAvailable = true;
        _api.Assistant.Answer = """
            {"suggestions": [
              {"type": "standard", "rateTnd": 2.2, "reasonFr": "Fort.", "reasonEn": "High.", "confidence": "high"},
              {"type": "pmr", "rateTnd": 1.8, "reasonFr": "Faible.", "reasonEn": "Low.", "confidence": "low"}]}
            """;

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(_api.CreateUserClient(owner));
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudPopoverProvider>();
        _dialogs = _ui.Render<MudDialogProvider>();
        return (parking, owner, Show(parking.Id));
    }

    private IRenderedComponent<PriceSuggestions> Show(Guid parkingId)
    {
        var page = _ui.Render<PriceSuggestions>(p => p.Add(x => x.ParkingId, parkingId));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-suggest")), Wait);
        return page;
    }

    private void ClickInDialog(string text)
    {
        _dialogs.WaitForAssertion(() => Assert.Contains(_dialogs.FindAll(".mud-dialog button"), b => b.TextContent.Trim() == text), Wait);
        _dialogs.FindAll(".mud-dialog button").First(b => b.TextContent.Trim() == text).Click();
    }

    [Fact]
    public async Task With_no_decision_yet_the_empty_message_shows_and_there_is_no_table()
    {
        var (_, _, page) = await ArrangeAsync();

        Assert.Equal(T("Pricing_HistoryHeading"), page.Find("#price-history-title").TextContent.Trim());
        Assert.Equal(T("Pricing_HistoryEmpty"), page.Find("#price-history-empty").TextContent.Trim());
        Assert.Empty(page.FindAll("#price-history"));
    }

    [Fact]
    public async Task Suggested_rows_that_are_not_decided_are_not_in_the_history()
    {
        var (_, _, page) = await ArrangeAsync();

        page.Find("#price-suggest").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-rows")), Wait);

        Assert.Equal(2, page.FindAll(".ai-suggestion").Count);
        Assert.Empty(page.FindAll(".price-history-row"));
        Assert.NotEmpty(page.FindAll("#price-history-empty"));
    }

    [Fact]
    public async Task Both_decisions_are_listed_after_apply_and_ignore_and_again_after_a_reload()
    {
        var (parking, _, page) = await ArrangeAsync();
        page.Find("#price-suggest").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-rows")), Wait);

        page.Find("#price-row-standard .price-apply").Click();
        ClickInDialog(T("Pricing_Apply"));
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".price-history-row")), Wait);
        _api.Clock.Advance(TimeSpan.FromMinutes(1)); // the clock is fixed: give the second decision a later time
        page.Find("#price-row-pmr .price-ignore").Click();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".price-history-row").Count), Wait);

        AssertHistory(page);
        Assert.Empty(page.FindAll("#price-history-empty"));

        var reloaded = Show(parking.Id); // a fresh page reads the same list from the server
        reloaded.WaitForAssertion(() => Assert.Equal(2, reloaded.FindAll(".price-history-row").Count), Wait);
        AssertHistory(reloaded);
    }

    /// <summary>Newest decision first: the ignored PMR row, then the applied Standard row.</summary>
    private void AssertHistory(IRenderedComponent<PriceSuggestions> page)
    {
        var rows = page.FindAll(".price-history-row");
        Assert.Equal(T("SpaceType_Pmr"), rows[0].QuerySelector(".history-type")!.TextContent.Trim());
        Assert.Equal(T("Pricing_DecisionIgnored"), rows[0].QuerySelector(".history-decision")!.TextContent.Trim());
        Assert.Equal(Money(2000), rows[0].QuerySelector(".history-old")!.TextContent.Trim());
        Assert.Equal(Money(1800), rows[0].QuerySelector(".history-new")!.TextContent.Trim());
        Assert.Equal(T("Pricing_Source_Ai"), rows[0].QuerySelector(".history-source")!.TextContent.Trim());
        Assert.Equal(T("SpaceType_Standard"), rows[1].QuerySelector(".history-type")!.TextContent.Trim());
        Assert.Equal(T("Pricing_DecisionApplied"), rows[1].QuerySelector(".history-decision")!.TextContent.Trim());
        Assert.Equal(Money(2200), rows[1].QuerySelector(".history-new")!.TextContent.Trim());
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(r.QuerySelector(".history-date")!.TextContent)));
        Assert.All(rows, r => Assert.Equal(T("Pricing_Col_Decision"), r.QuerySelector(".history-decision")!.GetAttribute("data-label"))); // stacked cards label each value
    }

    [Fact]
    public async Task An_automatic_row_is_listed_with_the_automatic_source()
    {
        var (_, _, page) = await ArrangeAsync();
        _api.Assistant.IsAvailable = false;
        page.Find("#price-suggest").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-rows")), Wait);

        page.Find("#price-row-pmr .price-ignore").Click();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".price-history-row")), Wait);
        Assert.Equal(T("Pricing_Source_Rules"), page.Find(".price-history-row .history-source").TextContent.Trim());
    }
}
