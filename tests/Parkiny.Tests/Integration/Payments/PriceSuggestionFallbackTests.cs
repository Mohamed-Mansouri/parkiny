using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 008 US2 (T030): whatever goes wrong with the AI (off, busy, slow, failing, rejected), the run still answers 200 with
/// the rule-based rows labelled by their <c>aiNote</c>, never a mix of AI and rules. Occupancy is set exactly: each of
/// the 6 standard spaces in service is booked for a share of the 30-day window starting at its first minute, plus 4
/// cancelled bookings so the parking has the 10 bookings the AI needs. The AI limit is 1 s so the timeout test is quick.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PriceSuggestionFallbackTests : IAsyncDisposable
{
    private static readonly DateTime WindowStart = Now.UtcDateTime.AddDays(-PricingRules.WindowDays);

    private readonly ParkinyApiFactory _api;

    public PriceSuggestionFallbackTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql) { PricingTimeoutSeconds = 1 };
        _api.Clock.Set(Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private static string Url(Guid parkingId) => $"/api/payments/owner/parkings/{parkingId}/price-suggestions";

    private sealed record Arranged(Guid Owner, TestParking Parking, HttpClient Client);

    /// <summary>A parking whose standard type is occupied <paramref name="occupancyPercent"/> % of the window, at <paramref name="rate"/>.</summary>
    private async Task<Arranged> ArrangeAsync(int occupancyPercent = 50, int rate = 2000)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, withRates: false);
        await _api.SetRatesAsync(parking, (SpaceType.Standard, rate), (SpaceType.Pmr, 2000));
        var driver = await _api.SeedDriverAsync(plates: "123TU4567");
        var hours = PricingRules.WindowDays * 24 * occupancyPercent / 100d;
        foreach (var code in new[] { "A01", "A02", "A03", "A04", "A05", "A06" })
        {
            await _api.SeedBookingAsync(parking, parking.Space(code), driver, WindowStart, WindowStart.AddHours(hours));
        }

        for (var i = 0; i < 4; i++)
        {
            await _api.SeedBookingAsync(parking, parking.Space("A07"), driver, WindowStart.AddDays(2 + i), WindowStart.AddDays(2 + i).AddHours(1), BookingState.Cancelled);
        }

        _api.Assistant.IsAvailable = true;
        _api.Assistant.Fails = false;
        _api.Assistant.Delay = TimeSpan.Zero;
        _api.Assistant.Answer = ValidAnswer();
        return new Arranged(owner, parking, _api.CreateUserClient(owner));
    }

    private static string ValidAnswer() =>
        """
        {"suggestions": [
          {"type": "standard", "rateTnd": 2.2, "reasonFr": "Fort.", "reasonEn": "High.", "confidence": "high"},
          {"type": "pmr", "rateTnd": 1.8, "reasonFr": "Faible.", "reasonEn": "Low.", "confidence": "low"}]}
        """;

    private static async Task<PriceSuggestionRunDto> RunAsync(HttpClient client, Guid parkingId)
    {
        var response = await client.PostAsync(Url(parkingId), null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PriceSuggestionRunDto>())!;
    }

    private static void AssertAutomatic(PriceSuggestionRunDto run, string note)
    {
        Assert.Equal(note, run.AiNote);
        Assert.False(run.InsufficientData);
        Assert.NotEmpty(run.Suggestions);
        Assert.All(run.Suggestions, s =>
        {
            Assert.Equal(PriceSource.Rules, s.Source); // never a mix of AI and rules
            Assert.Equal(note, s.AiNote);
            Assert.Null(s.Confidence);
            Assert.Null(s.ReasonFr);
            Assert.Null(s.ReasonEn);
            Assert.NotNull(s.ReasonCode);
            Assert.NotNull(s.OccupancyPercent);
        });
    }

    [Fact]
    public async Task A_failing_runner_gives_ai_failed_with_automatic_rows()
    {
        var a = await ArrangeAsync();
        _api.Assistant.Fails = true;

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertAutomatic(run, PricingRules.Notes.AiFailed);
        Assert.Equal(1, _api.Assistant.Calls);
    }

    [Fact]
    public async Task A_runner_slower_than_the_limit_gives_ai_timeout_within_the_limit()
    {
        var a = await ArrangeAsync();
        _api.Assistant.Delay = TimeSpan.FromSeconds(10);

        var clock = Stopwatch.StartNew();
        var run = await RunAsync(a.Client, a.Parking.Id);
        clock.Stop();

        AssertAutomatic(run, PricingRules.Notes.AiTimeout);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(6), $"took {clock.Elapsed}");
    }

    [Theory]
    [InlineData("this is not json")]
    [InlineData("""{"suggestions": [{"type": "standard", "rateTnd": 2.2, "reasonFr": "a", "reasonEn": "b", "confidence": "high"}]}""")] // pmr missing
    [InlineData("""{"suggestions": [{"type": "standard", "rateTnd": -2.0, "reasonFr": "a", "reasonEn": "b", "confidence": "high"},{"type": "pmr", "rateTnd": 1.8, "reasonFr": "a", "reasonEn": "b", "confidence": "low"}]}""")]
    [InlineData("""{"suggestions": [{"type": "standard", "rateTnd": 8.0, "reasonFr": "a", "reasonEn": "b", "confidence": "high"},{"type": "pmr", "rateTnd": 1.8, "reasonFr": "a", "reasonEn": "b", "confidence": "low"}]}""")] // 4x the rate
    public async Task A_rejected_answer_gives_ai_failed_with_every_row_automatic(string answer)
    {
        var a = await ArrangeAsync();
        _api.Assistant.Answer = answer;

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertAutomatic(run, PricingRules.Notes.AiFailed);
        Assert.Equal(2, run.Suggestions.Count);
        await using var db = _api.Sql.CreatePaymentsDbContext();
        Assert.All(await db.PriceSuggestions.Where(s => s.ParkingId == a.Parking.Id).ToListAsync(), s => Assert.Equal(PriceSource.Rules, s.Source));
    }

    [Fact]
    public async Task When_the_ai_is_off_the_rules_answer_and_the_runner_is_never_called()
    {
        var a = await ArrangeAsync();
        _api.Assistant.IsAvailable = false;

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertAutomatic(run, PricingRules.Notes.AiOff);
        Assert.Equal(0, _api.Assistant.Calls);
        var page = (await a.Client.GetFromJsonAsync<PriceSuggestionsDto>(Url(a.Parking.Id)))!;
        Assert.False(page.AiAvailable);
        Assert.Equal(2, page.Pending.Count);
    }

    [Fact]
    public async Task A_full_gate_gives_ai_busy_and_the_runner_is_never_called()
    {
        var a = await ArrangeAsync();
        var gate = _api.Services.GetRequiredService<PricingGate>();
        using var first = gate.TryEnter(Guid.NewGuid()).Lease;
        using var second = gate.TryEnter(Guid.NewGuid()).Lease;
        Assert.NotNull(first);
        Assert.NotNull(second);

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertAutomatic(run, PricingRules.Notes.AiBusy);
        Assert.Equal(0, _api.Assistant.Calls);
    }

    [Theory]
    [InlineData(85, 2200, PricingRules.Reasons.OccupancyHigh)]
    [InlineData(25, 1800, PricingRules.Reasons.OccupancyLow)]
    [InlineData(50, 2000, PricingRules.Reasons.OccupancyStable)]
    [InlineData(81, 2200, PricingRules.Reasons.OccupancyHigh)]
    [InlineData(80, 2000, PricingRules.Reasons.OccupancyStable)] // exactly at the threshold: unchanged
    [InlineData(30, 2000, PricingRules.Reasons.OccupancyStable)] // exactly at the threshold: unchanged
    [InlineData(29, 1800, PricingRules.Reasons.OccupancyLow)]
    public async Task The_rules_follow_the_occupancy_of_the_seeded_bookings(int occupancy, int expected, string reason)
    {
        var a = await ArrangeAsync(occupancy);
        _api.Assistant.IsAvailable = false;

        var run = await RunAsync(a.Client, a.Parking.Id);

        var standard = run.Suggestions.Single(s => s.SpaceType == SpaceType.Standard);
        Assert.Equal((expected, reason, occupancy, 2000), (standard.SuggestedMillimes, standard.ReasonCode, standard.OccupancyPercent, standard.OldMillimes));
        Assert.Equal(PriceLimit.None, standard.Limited);
    }

    [Fact]
    public async Task A_result_outside_the_allowed_range_is_clamped()
    {
        var a = await ArrangeAsync(occupancyPercent: 10, rate: 100); // -10 % of 0.100 TND is below the minimum
        _api.Assistant.IsAvailable = false;

        var run = await RunAsync(a.Client, a.Parking.Id);

        var standard = run.Suggestions.Single(s => s.SpaceType == SpaceType.Standard);
        Assert.Equal((100, PriceLimit.Range), (standard.SuggestedMillimes, standard.Limited));
    }

    [Fact]
    public async Task Automatic_rows_are_applied_and_ignored_through_the_same_calls_and_the_apply_goes_through_the_rate_service()
    {
        var a = await ArrangeAsync(occupancyPercent: 90);
        _api.Assistant.IsAvailable = false;
        var run = await RunAsync(a.Client, a.Parking.Id);
        var standard = run.Suggestions.Single(s => s.SpaceType == SpaceType.Standard);
        var pmr = run.Suggestions.Single(s => s.SpaceType == SpaceType.Pmr);
        _api.Clock.Advance(TimeSpan.FromMinutes(3));

        var applied = await a.Client.PostAsync($"/api/payments/owner/price-suggestions/{standard.Id}/apply", null);
        var ignored = await a.Client.PostAsync($"/api/payments/owner/price-suggestions/{pmr.Id}/ignore", null);

        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.Equal(PriceDecision.Applied, (await applied.Content.ReadFromJsonAsync<PriceSuggestionDto>())!.Decision);
        Assert.Equal(PriceDecision.Ignored, (await ignored.Content.ReadFromJsonAsync<PriceSuggestionDto>())!.Decision);
        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rate = await db.Rates.SingleAsync(r => r.ParkingId == a.Parking.Id && r.SpaceType == SpaceType.Standard);
        Assert.Equal((2200, a.Owner, Now.AddMinutes(3)), (rate.HourlyMillimes, rate.UpdatedBy, rate.UpdatedAt));
        Assert.Equal(2000, (await db.Rates.SingleAsync(r => r.ParkingId == a.Parking.Id && r.SpaceType == SpaceType.Pmr)).HourlyMillimes);
    }
}
