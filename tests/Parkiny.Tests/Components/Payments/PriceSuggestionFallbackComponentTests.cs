extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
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
/// 008 US2 (T032): when the AI cannot answer, each <c>aiNote</c> shows its calm line and every row carries the
/// « Suggestion automatique (sans IA) » badge; the apply and ignore flow is the one of an AI row; no row mixes badges.
/// The parking has one hour of bookings in 30 days on one of six spaces: occupancy below 30 %, so −10 % (2.000 → 1.800).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PriceSuggestionFallbackComponentTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();
    private IRenderedComponent<MudDialogProvider> _dialogs = default!;

    public PriceSuggestionFallbackComponentTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql) { PricingTimeoutSeconds = 1 };
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private static string Money(int millimes) => Parkiny.Shared.Payments.Money.Format(millimes, CultureInfo.CurrentCulture);

    private async Task<(TestParking Parking, IRenderedComponent<PriceSuggestions> Page)> ArrangeAsync(int bookings = 12)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, withRates: false);
        await _api.SetRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 2000));
        var driver = await _api.SeedDriverAsync(plates: "123TU4567");
        await _api.SeedPastBookingsAsync(parking, driver, "A01", Utc(-1, 10), bookings);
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
        var page = _ui.Render<PriceSuggestions>(p => p.Add(x => x.ParkingId, parking.Id));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-suggest")), Wait);
        return (parking, page);
    }

    private static void Suggest(IRenderedComponent<PriceSuggestions> page)
    {
        page.Find("#price-suggest").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#price-rows")), Wait);
    }

    private void ClickInDialog(string text)
    {
        _dialogs.WaitForAssertion(() => Assert.Contains(_dialogs.FindAll(".mud-dialog button"), b => b.TextContent.Trim() == text), Wait);
        _dialogs.FindAll(".mud-dialog button").First(b => b.TextContent.Trim() == text).Click();
    }

    private void AssertAutomatic(IRenderedComponent<PriceSuggestions> page, string noteKey)
    {
        Assert.Equal(T(noteKey), page.Find("#price-note").TextContent.Trim());
        var rows = page.FindAll(".price-row[id^='price-row-']").Where(r => r.QuerySelector(".price-set-rate") is null).ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Contains("auto-suggestion", row.ClassList);
            Assert.DoesNotContain("ai-suggestion", row.ClassList);
            Assert.Equal(T("Pricing_BadgeAuto"), row.QuerySelector(".badge-auto")!.TextContent.Trim());
            Assert.Null(row.QuerySelector(".badge-ai")); // never both badges
            Assert.Null(row.QuerySelector(".price-confidence")); // no confidence on an automatic row
            Assert.Contains("10 %", row.QuerySelector(".price-reason")!.TextContent); // the rule's reason, not an AI text
        });
        Assert.Empty(page.FindAll(".badge-ai"));
        Assert.Equal(Money(1800), page.Find("#price-row-standard .price-new").TextContent.Trim());
    }

    [Fact]
    public async Task When_the_ai_is_off_the_line_and_the_automatic_rows_show()
    {
        var (_, page) = await ArrangeAsync();
        _api.Assistant.IsAvailable = false;

        Suggest(page);

        AssertAutomatic(page, "Pricing_NoteAiOff");
    }

    [Fact]
    public async Task When_the_ai_is_busy_the_line_and_the_automatic_rows_show()
    {
        var (_, page) = await ArrangeAsync();
        var gate = _api.Services.GetRequiredService<PricingGate>();
        using var first = gate.TryEnter(Guid.NewGuid()).Lease;
        using var second = gate.TryEnter(Guid.NewGuid()).Lease;

        Suggest(page);

        AssertAutomatic(page, "Pricing_NoteAiBusy");
    }

    [Fact]
    public async Task When_the_ai_is_too_slow_the_line_and_the_automatic_rows_show()
    {
        var (_, page) = await ArrangeAsync();
        _api.Assistant.Delay = TimeSpan.FromSeconds(10);

        Suggest(page);

        AssertAutomatic(page, "Pricing_NoteAiTimeout");
    }

    [Fact]
    public async Task When_the_ai_fails_the_line_and_the_automatic_rows_show()
    {
        var (_, page) = await ArrangeAsync();
        _api.Assistant.Fails = true;

        Suggest(page);

        AssertAutomatic(page, "Pricing_NoteAiFailed");
    }

    [Fact]
    public async Task When_the_answer_is_rejected_the_failed_line_and_the_automatic_rows_show()
    {
        var (_, page) = await ArrangeAsync();
        _api.Assistant.Answer = "not json";

        Suggest(page);

        AssertAutomatic(page, "Pricing_NoteAiFailed");
    }

    [Fact]
    public async Task With_too_few_bookings_the_insufficient_line_and_the_automatic_rows_show()
    {
        var (_, page) = await ArrangeAsync(bookings: 3);

        Suggest(page);

        Assert.Equal(T("Pricing_NoteInsufficient"), page.Find("#price-note").TextContent.Trim());
        Assert.Equal(2, page.FindAll(".auto-suggestion").Count);
        Assert.Empty(page.FindAll(".badge-ai"));
        Assert.Equal(0, _api.Assistant.Calls);
    }

    [Fact]
    public async Task Apply_and_ignore_work_on_automatic_rows_like_on_ai_rows()
    {
        var (parking, page) = await ArrangeAsync();
        _api.Assistant.IsAvailable = false;
        Suggest(page);

        page.Find("#price-row-standard .price-apply").Click();
        ClickInDialog(T("Pricing_Apply"));
        page.WaitForAssertion(() => Assert.Equal(T("Pricing_Applied"), page.Find("#price-status").TextContent.Trim()), Wait);
        page.Find("#price-row-pmr .price-ignore").Click();
        page.WaitForAssertion(() => Assert.Equal(T("Pricing_Ignored"), page.Find("#price-status").TextContent.Trim()), Wait);

        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rates = await db.Rates.Where(r => r.ParkingId == parking.Id).ToDictionaryAsync(r => r.SpaceType, r => r.HourlyMillimes);
        Assert.Equal(1800, rates[SpaceType.Standard]);
        Assert.Equal(2000, rates[SpaceType.Pmr]);
        Assert.Empty(page.FindAll(".price-row[id^='price-row-']").Where(r => r.QuerySelector(".price-apply") is not null));
    }
}
