extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
/// 008 US1 (T027): the « Suggérer un prix » component rendered with bUnit against the real API and the scripted
/// assistant: rows and badge, the confirmation dialog (old → new), cancel, confirm, ignore, the « rate changed »
/// message, a type without a rate, unchanged rows, the language of the reason, and the waiting lines.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PriceSuggestionsTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private const string ReasonFr = "Forte occupation, on peut monter.";
    private const string ReasonEn = "High occupancy, the rate can go up.";

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();
    private IRenderedComponent<MudDialogProvider> _dialogs = default!;

    public PriceSuggestionsTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        foreach (var f in _extra)
        {
            await f.DisposeAsync();
        }

        await _api.DisposeAsync();
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private static string Money(int millimes) => Parkiny.Shared.Payments.Money.Format(millimes, CultureInfo.CurrentCulture);

    private static string Answer(string standard = "2.200", string pmr = "1.800") =>
        $$"""
        {"suggestions": [
          {"type": "standard", "rateTnd": {{standard}}, "reasonFr": "{{ReasonFr}}", "reasonEn": "{{ReasonEn}}", "confidence": "high"},
          {"type": "pmr", "rateTnd": {{pmr}}, "reasonFr": "Peu utilisé.", "reasonEn": "Little used.", "confidence": "low"}]}
        """;

    private readonly List<Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>> _extra = [];

    /// <summary>A client of the same host with other services (e.g. statistics that fail).</summary>
    private HttpClient ClientWith(Guid userId, Action<IServiceCollection> services)
    {
        var factory = _api.WithWebHostBuilder(b => b.ConfigureTestServices(services));
        _extra.Add(factory);
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(Parkiny.Api.Bff.CsrfHeaderMiddleware.HeaderName, Parkiny.Api.Bff.CsrfHeaderMiddleware.HeaderValue);
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, userId.ToString());
        return client;
    }

    private sealed class ThrowingStatistics : Parkiny.Api.Modules.Bookings.Contracts.IBookingStatistics
    {
        public Task<Parkiny.Api.Modules.Bookings.Contracts.BookingStatisticsResult> GetAsync(
            Guid parkingId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
            throw new InvalidOperationException("M2 is down.");
    }

    private async Task<(TestParking Parking, IRenderedComponent<PriceSuggestions> Page)> ArrangeAsync(
        bool pmrRate = true, bool anyRate = true, TimeSpan? slowAfter = null, bool statsDown = false)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, withRates: false);
        if (anyRate)
        {
            await _api.SetRatesAsync(parking, pmrRate
                ? [(SpaceType.Standard, 2000), (SpaceType.Pmr, 2000)]
                : [(SpaceType.Standard, 2000)]);
        }

        var driver = await _api.SeedDriverAsync(plates: "123TU4567");
        await _api.SeedPastBookingsAsync(parking, driver, "A01", Utc(-1, 10), 12);
        _api.Assistant.Answer = Answer();
        _api.Assistant.IsAvailable = true;

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(statsDown
            ? ClientWith(owner, s => { s.RemoveAll<Parkiny.Api.Modules.Bookings.Contracts.IBookingStatistics>(); s.AddScoped<Parkiny.Api.Modules.Bookings.Contracts.IBookingStatistics, ThrowingStatistics>(); })
            : _api.CreateUserClient(owner));
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudPopoverProvider>();
        _dialogs = _ui.Render<MudDialogProvider>();
        var page = _ui.Render<PriceSuggestions>(p =>
        {
            p.Add(x => x.ParkingId, parking.Id);
            if (slowAfter is { } slow)
            {
                p.Add(x => x.SlowAfter, slow);
            }
        });
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-suggest")), Wait);
        return (parking, page);
    }

    private static async Task SuggestAsync(IRenderedComponent<PriceSuggestions> page)
    {
        page.Find("#price-suggest").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-rows")), Wait);
        await Task.CompletedTask;
    }

    private async Task<Dictionary<SpaceType, int>> RatesAsync(Guid parkingId)
    {
        await using var db = _api.Sql.CreatePaymentsDbContext();
        return await db.Rates.Where(r => r.ParkingId == parkingId).ToDictionaryAsync(r => r.SpaceType, r => r.HourlyMillimes);
    }

    private async Task<int> DecisionsAsync(Guid parkingId)
    {
        await using var db = _api.Sql.CreatePaymentsDbContext();
        return await db.PriceSuggestions.CountAsync(s => s.ParkingId == parkingId && s.Decision != PriceDecision.None);
    }

    private void ClickInDialog(string text)
    {
        _dialogs.WaitForAssertion(() => Assert.Contains(_dialogs.FindAll(".mud-dialog button"), b => b.TextContent.Trim() == text), Wait);
        _dialogs.FindAll(".mud-dialog button").First(b => b.TextContent.Trim() == text).Click();
    }

    [Fact]
    public async Task The_rows_show_current_and_suggested_rates_with_the_ai_badge_and_the_confidence()
    {
        var (_, page) = await ArrangeAsync();

        await SuggestAsync(page);

        var rows = page.FindAll(".ai-suggestion");
        Assert.Equal(2, rows.Count);
        Assert.Contains(T("Pricing_BadgeAi"), rows[0].QuerySelector(".badge-ai")!.TextContent);
        Assert.Equal(Money(2000), rows[0].QuerySelector(".price-old")!.TextContent.Trim());
        Assert.Equal(Money(2200), rows[0].QuerySelector(".price-new")!.TextContent.Trim());
        Assert.Equal(T("Pricing_Confidence_High"), rows[0].QuerySelector(".price-confidence")!.TextContent.Trim());
        Assert.Equal(T("Pricing_Confidence_Low"), rows[1].QuerySelector(".price-confidence")!.TextContent.Trim());
        Assert.Empty(page.FindAll(".auto-suggestion"));
        Assert.Contains(T("Pricing_NothingApplied"), page.Find("#price-nothing-applied").TextContent); // FR-014
    }

    [Fact]
    public async Task A_clamped_row_says_so()
    {
        var (_, page) = await ArrangeAsync();
        _api.Assistant.Answer = Answer(standard: "3.000");

        await SuggestAsync(page);

        Assert.Equal(Money(2600), page.Find("#price-row-standard .price-new").TextContent.Trim());
        Assert.Equal(T("Pricing_LimitedPercent"), page.Find("#price-row-standard .price-limited").TextContent.Trim());
    }

    [Fact]
    public async Task The_dialog_shows_the_old_and_the_new_rate_and_cancelling_changes_and_calls_nothing()
    {
        var (parking, page) = await ArrangeAsync();
        await SuggestAsync(page);

        page.Find("#price-row-standard .price-apply").Click();

        _dialogs.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll(".confirm-dialog")), Wait);
        var text = _dialogs.Find("#confirm-dialog-message").TextContent;
        Assert.Contains(Money(2000), text);
        Assert.Contains(Money(2200), text);
        Assert.Contains(T("SpaceType_Standard"), text);

        ClickInDialog(T("Common_Cancel"));

        _dialogs.WaitForAssertion(() => Assert.Empty(_dialogs.FindAll(".confirm-dialog")), Wait);
        Assert.Equal(2000, (await RatesAsync(parking.Id))[SpaceType.Standard]);
        Assert.Equal(0, await DecisionsAsync(parking.Id));
        Assert.Equal(2, page.FindAll(".ai-suggestion").Count); // both rows are still there
    }

    [Fact]
    public async Task Confirming_applies_the_rate_removes_the_row_and_tells_the_parent()
    {
        var (parking, page) = await ArrangeAsync();
        await SuggestAsync(page);

        page.Find("#price-row-standard .price-apply").Click();
        ClickInDialog(T("Pricing_Apply"));

        page.WaitForAssertion(() => Assert.Equal(T("Pricing_Applied"), page.Find("#price-status").TextContent.Trim()), Wait);
        Assert.Equal(2200, (await RatesAsync(parking.Id))[SpaceType.Standard]);
        Assert.Empty(page.FindAll("#price-row-standard"));
        Assert.Single(page.FindAll(".ai-suggestion"));
    }

    [Fact]
    public async Task Ignoring_records_the_decision_and_changes_no_rate()
    {
        var (parking, page) = await ArrangeAsync();
        await SuggestAsync(page);

        page.Find("#price-row-pmr .price-ignore").Click();

        page.WaitForAssertion(() => Assert.Equal(T("Pricing_Ignored"), page.Find("#price-status").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("#price-row-pmr"));
        Assert.Equal(1, await DecisionsAsync(parking.Id));
        Assert.Equal(2000, (await RatesAsync(parking.Id))[SpaceType.Pmr]);
    }

    [Fact]
    public async Task A_rate_changed_meanwhile_shows_the_message_and_disables_apply()
    {
        var (parking, page) = await ArrangeAsync();
        await SuggestAsync(page);
        await using (var db = _api.Sql.CreatePaymentsDbContext())
        {
            await db.Rates.Where(r => r.ParkingId == parking.Id && r.SpaceType == SpaceType.Standard)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.HourlyMillimes, 2500));
        }

        page.Find("#price-row-standard .price-apply").Click();
        ClickInDialog(T("Pricing_Apply"));

        page.WaitForAssertion(() => Assert.Equal(T("Problem_rate_changed"), page.Find("#price-row-standard .price-row-error").TextContent.Trim()), Wait);
        Assert.True(page.Find("#price-row-standard .price-apply").HasAttribute("disabled"));
        Assert.Equal(2500, (await RatesAsync(parking.Id))[SpaceType.Standard]);
    }

    [Fact]
    public async Task A_type_without_a_rate_is_told_to_set_one_first_with_a_link_to_its_field()
    {
        var (_, page) = await ArrangeAsync(pmrRate: false);
        _api.Assistant.Answer = """{"suggestions": [{"type": "standard", "rateTnd": 2.200, "reasonFr": "Forte demande.", "reasonEn": "High demand.", "confidence": "medium"}]}""";

        await SuggestAsync(page);

        Assert.Single(page.FindAll(".ai-suggestion"));
        var link = page.Find("#price-row-pmr .price-set-rate");
        Assert.Equal(T("Pricing_NoRate"), link.TextContent.Trim());
        Assert.Equal("#rate-pmr", link.GetAttribute("href"));
        Assert.Empty(page.FindAll("#price-row-pmr .price-apply"));
    }

    [Fact]
    public async Task With_no_rate_at_all_the_button_is_disabled_and_says_why()
    {
        var (_, page) = await ArrangeAsync(anyRate: false);

        Assert.True(page.Find("#price-suggest").HasAttribute("disabled"));
        Assert.Equal(T("Pricing_NoRateAtAll"), page.Find("#price-no-rate-at-all").TextContent.Trim());
    }

    [Fact]
    public async Task An_unchanged_row_has_no_apply_button()
    {
        var (_, page) = await ArrangeAsync();
        _api.Assistant.Answer = Answer(standard: "2.000");

        await SuggestAsync(page);

        Assert.Equal(T("Pricing_Unchanged"), page.Find("#price-row-standard .price-unchanged").TextContent.Trim());
        Assert.Empty(page.FindAll("#price-row-standard .price-apply"));
        Assert.NotEmpty(page.FindAll("#price-row-standard .price-ignore"));
        Assert.NotEmpty(page.FindAll("#price-row-pmr .price-apply"));
    }

    [Theory]
    [InlineData("fr-FR", ReasonFr)]
    [InlineData("en", ReasonEn)]
    public async Task The_reason_follows_the_page_language(string culture, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            var (_, page) = await ArrangeAsync();

            await SuggestAsync(page);

            Assert.Contains(expected, page.Find("#price-row-standard .price-reason").TextContent);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public async Task While_waiting_the_button_is_disabled_with_analysing_then_a_calm_line_says_nothing_is_applied()
    {
        var (_, page) = await ArrangeAsync(slowAfter: TimeSpan.FromMilliseconds(200));
        _api.Assistant.Delay = TimeSpan.FromSeconds(2);

        page.Find("#price-suggest").Click();

        page.WaitForAssertion(() => Assert.Equal(T("Pricing_Analysing"), page.Find("#price-status").TextContent.Trim()), Wait);
        Assert.True(page.Find("#price-suggest").HasAttribute("disabled"));
        Assert.Equal(T("Pricing_Analysing"), page.Find("#price-suggest").TextContent.Trim());
        Assert.Equal("polite", page.Find("#price-status").GetAttribute("aria-live"));

        page.WaitForAssertion(() => Assert.Equal(T("Pricing_SlowLine"), page.Find("#price-status").TextContent.Trim()), Wait);
        Assert.Contains(T("Pricing_NothingApplied"), page.Find("#price-status").TextContent);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-rows")), Wait);
        Assert.False(page.Find("#price-suggest").HasAttribute("disabled"));
        Assert.Equal(string.Empty, page.Find("#price-status").TextContent.Trim());
    }

    [Fact]
    public async Task Unavailable_statistics_show_their_calm_message_and_no_row()
    {
        var (_, page) = await ArrangeAsync(statsDown: true);

        page.Find("#price-suggest").Click();

        page.WaitForAssertion(() => Assert.Equal(T("Problem_stats_unavailable"), page.Find("#price-error").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("#price-rows"));
        Assert.False(page.Find("#price-suggest").HasAttribute("disabled"));
    }

    [Fact]
    public async Task A_second_ai_run_of_the_same_owner_shows_the_calm_running_message()
    {
        var (parking, page) = await ArrangeAsync();
        _api.Assistant.Delay = TimeSpan.FromSeconds(2);
        var first = _ui.Services.GetRequiredService<HttpClient>().PostAsync($"api/payments/owner/parkings/{parking.Id}/price-suggestions", null);
        for (var i = 0; i < 100 && _api.Assistant.Calls == 0; i++)
        {
            await Task.Delay(50);
        }

        page.Find("#price-suggest").Click();

        page.WaitForAssertion(() => Assert.Equal(T("Problem_pricing_running"), page.Find("#price-error").TextContent.Trim()), Wait);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await first).StatusCode);
    }
}
