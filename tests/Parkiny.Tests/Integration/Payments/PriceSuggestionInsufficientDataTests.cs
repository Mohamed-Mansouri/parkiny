using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 008 US3 (T035): fewer than 10 bookings in the last 30 days (any state, by start) means the AI is not called, no
/// gate is taken, and the rows are automatic with the « not enough data » notice. Bookings are seeded on three
/// standard spaces (one per state) so none overlaps another; the clock is fixed on <see cref="Now"/>.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PriceSuggestionInsufficientDataTests : IAsyncDisposable
{
    private readonly ParkinyApiFactory _api;

    public PriceSuggestionInsufficientDataTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private static string Url(Guid parkingId) => $"/api/payments/owner/parkings/{parkingId}/price-suggestions";

    private sealed record Arranged(Guid Owner, TestParking Parking, HttpClient Client);

    private async Task<Arranged> ArrangeAsync(int confirmed, int cancelled = 0, int expired = 0, ParkingStatus status = ParkingStatus.Published)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, status, withRates: false);
        await _api.SetRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 2000));
        var driver = await _api.SeedDriverAsync(plates: "123TU4567");
        await _api.SeedPastBookingsAsync(parking, driver, "A01", Utc(-1, 10), confirmed);
        await _api.SeedPastBookingsAsync(parking, driver, "A02", Utc(-1, 10), cancelled, BookingState.Cancelled);
        await _api.SeedPastBookingsAsync(parking, driver, "A03", Utc(-1, 10), expired, BookingState.Expired);
        _api.Assistant.IsAvailable = true;
        _api.Assistant.Answer = """
            {"suggestions": [
              {"type": "standard", "rateTnd": 2.2, "reasonFr": "Fort.", "reasonEn": "High.", "confidence": "high"},
              {"type": "pmr", "rateTnd": 1.8, "reasonFr": "Faible.", "reasonEn": "Low.", "confidence": "low"}]}
            """;
        return new Arranged(owner, parking, _api.CreateUserClient(owner));
    }

    private static async Task<PriceSuggestionRunDto> RunAsync(HttpClient client, Guid parkingId)
    {
        var response = await client.PostAsync(Url(parkingId), null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PriceSuggestionRunDto>())!;
    }

    private void AssertInsufficient(PriceSuggestionRunDto run)
    {
        Assert.True(run.InsufficientData);
        Assert.Equal(PricingRules.Notes.InsufficientData, run.AiNote);
        Assert.Equal(2, run.Suggestions.Count);
        Assert.All(run.Suggestions, s =>
        {
            Assert.Equal(PriceSource.Rules, s.Source);
            Assert.True(s.InsufficientData);
            Assert.Equal(PricingRules.Notes.InsufficientData, s.AiNote);
            Assert.Null(s.Confidence);
        });
        Assert.Equal(0, _api.Assistant.Calls);
    }

    [Fact]
    public async Task Nine_bookings_do_not_call_the_ai_and_give_automatic_rows_with_the_notice()
    {
        var a = await ArrangeAsync(confirmed: 9);

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertInsufficient(run);
    }

    [Fact]
    public async Task Exactly_ten_bookings_call_the_ai()
    {
        var a = await ArrangeAsync(confirmed: 10);

        var run = await RunAsync(a.Client, a.Parking.Id);

        Assert.False(run.InsufficientData);
        Assert.Null(run.AiNote);
        Assert.All(run.Suggestions, s => Assert.Equal(PriceSource.Ai, s.Source));
        Assert.Equal(1, _api.Assistant.Calls);
    }

    [Fact]
    public async Task Zero_bookings_give_an_occupancy_of_0_percent_and_a_decrease_with_the_notice()
    {
        var a = await ArrangeAsync(confirmed: 0);

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertInsufficient(run);
        var standard = run.Suggestions.Single(s => s.SpaceType == SpaceType.Standard);
        Assert.Equal((0, 1800, PricingRules.Reasons.OccupancyLow), (standard.OccupancyPercent, standard.SuggestedMillimes, standard.ReasonCode));
    }

    [Fact]
    public async Task Cancelled_and_expired_bookings_count_toward_the_ten()
    {
        var a = await ArrangeAsync(confirmed: 4, cancelled: 3, expired: 3);

        var run = await RunAsync(a.Client, a.Parking.Id);

        Assert.False(run.InsufficientData);
        Assert.Equal(1, _api.Assistant.Calls);
    }

    [Fact]
    public async Task Nine_bookings_of_mixed_states_are_still_too_few()
    {
        var a = await ArrangeAsync(confirmed: 3, cancelled: 3, expired: 3);

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertInsufficient(run);
    }

    [Fact]
    public async Task An_unpublished_parking_gets_the_notice_and_automatic_rows_at_0_percent_without_calling_the_ai()
    {
        var a = await ArrangeAsync(confirmed: 12, status: ParkingStatus.Draft);

        var run = await RunAsync(a.Client, a.Parking.Id);

        AssertInsufficient(run);
        Assert.All(run.Suggestions, s => Assert.Equal(0, s.OccupancyPercent));
    }

    [Fact]
    public async Task Two_simultaneous_presses_without_the_ai_are_not_refused_and_one_set_of_rows_remains()
    {
        var a = await ArrangeAsync(confirmed: 3);

        var responses = await Task.WhenAll(
            a.Client.PostAsync(Url(a.Parking.Id), null),
            a.Client.PostAsync(Url(a.Parking.Id), null));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(0, _api.Assistant.Calls);
        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rows = await db.PriceSuggestions.Where(s => s.ParkingId == a.Parking.Id && s.Decision == PriceDecision.None).ToListAsync();
        Assert.Equal([SpaceType.Standard, SpaceType.Pmr], rows.Select(r => r.SpaceType).OrderBy(t => t));
    }
}
