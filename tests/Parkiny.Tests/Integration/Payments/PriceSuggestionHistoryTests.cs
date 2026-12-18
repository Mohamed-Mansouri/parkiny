using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 008 US4 (T039): the page's history is the decided rows only, newest decision first, at most 20; it carries nothing
/// of the data sent to the AI; another Owner's parking is a 404. Rows are written straight into the table so the
/// order and the cap are exact.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PriceSuggestionHistoryTests : IAsyncDisposable
{
    private readonly ParkinyApiFactory _api;

    public PriceSuggestionHistoryTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private static string Url(Guid parkingId) => $"/api/payments/owner/parkings/{parkingId}/price-suggestions";

    private async Task SeedAsync(Guid parkingId, Guid owner, int minutesAgo, PriceDecision decision, SpaceType type = SpaceType.Standard, PriceSource source = PriceSource.Ai)
    {
        await using var db = _api.Sql.CreatePaymentsDbContext();
        db.PriceSuggestions.Add(new PriceSuggestion
        {
            Id = Guid.NewGuid(),
            ParkingId = parkingId,
            RequestedBy = owner,
            SpaceType = type,
            OldMillimes = 2000,
            SuggestedMillimes = 2200 + minutesAgo,
            Source = source,
            Confidence = source == PriceSource.Ai ? PriceConfidence.High : null,
            Limited = PriceLimit.None,
            ReasonCode = source == PriceSource.Rules ? PricingRules.Reasons.OccupancyHigh : null,
            OccupancyPercent = source == PriceSource.Rules ? 85 : null,
            ReasonFr = source == PriceSource.Ai ? "Raison secrète" : null,
            ReasonEn = source == PriceSource.Ai ? "Secret reason" : null,
            CreatedAt = Now.AddMinutes(-minutesAgo - 5),
            Decision = decision,
            DecidedAt = decision == PriceDecision.None ? null : Now.AddMinutes(-minutesAgo),
            DecidedBy = decision == PriceDecision.None ? null : owner,
        });
        await db.SaveChangesAsync();
    }

    private async Task<(Guid Owner, TestParking Parking, HttpClient Client)> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Parking Secret Lac", withRates: false);
        await _api.SetRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 2000));
        return (owner, parking, _api.CreateUserClient(owner));
    }

    [Fact]
    public async Task The_history_is_the_decided_rows_only_newest_decision_first()
    {
        var (owner, parking, client) = await ArrangeAsync();
        await SeedAsync(parking.Id, owner, 30, PriceDecision.Applied);
        await SeedAsync(parking.Id, owner, 10, PriceDecision.Ignored, SpaceType.Pmr, PriceSource.Rules);
        await SeedAsync(parking.Id, owner, 20, PriceDecision.Applied, SpaceType.Pmr);
        await SeedAsync(parking.Id, owner, 1, PriceDecision.None);

        var page = (await client.GetFromJsonAsync<PriceSuggestionsDto>(Url(parking.Id)))!;

        Assert.Equal([10, 20, 30], page.History.Select(h => Now.Subtract(h.DecidedAt!.Value).TotalMinutes).Select(m => (int)m));
        Assert.All(page.History, h => Assert.NotEqual(PriceDecision.None, h.Decision));
        Assert.Equal([PriceDecision.Ignored, PriceDecision.Applied, PriceDecision.Applied], page.History.Select(h => h.Decision));
        Assert.Single(page.Pending);
        Assert.Equal(PriceDecision.None, page.Pending[0].Decision);
    }

    [Fact]
    public async Task The_history_keeps_the_last_20_decisions()
    {
        var (owner, parking, client) = await ArrangeAsync();
        for (var i = 1; i <= 25; i++)
        {
            await SeedAsync(parking.Id, owner, i, i % 2 == 0 ? PriceDecision.Applied : PriceDecision.Ignored);
        }

        var page = (await client.GetFromJsonAsync<PriceSuggestionsDto>(Url(parking.Id)))!;

        Assert.Equal(PricingRules.HistorySize, page.History.Count);
        Assert.Equal(20, page.History.Count);
        Assert.Equal(Enumerable.Range(1, 20).Select(i => (double)i), page.History.Select(h => Now.Subtract(h.DecidedAt!.Value).TotalMinutes));
    }

    [Fact]
    public async Task The_history_belongs_to_the_parking_and_holds_nothing_of_the_data_sent()
    {
        var (owner, parking, client) = await ArrangeAsync();
        await SeedAsync(parking.Id, owner, 5, PriceDecision.Applied);
        var other = await _api.SeedBookingParkingAsync(owner, name: "Autre parking", withRates: false);
        await SeedAsync(other.Id, owner, 4, PriceDecision.Ignored);

        var json = await client.GetStringAsync(Url(parking.Id));

        using var doc = JsonDocument.Parse(json);
        var history = doc.RootElement.GetProperty("history");
        Assert.Equal(1, history.GetArrayLength());
        var names = history[0].EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
        string[] expected =
        [
            "aiNote", "confidence", "createdAt", "decidedAt", "decision", "id", "insufficientData", "limited",
            "occupancyPercent", "oldMillimes", "reasonCode", "reasonEn", "reasonFr", "source", "spaceType", "suggestedMillimes",
        ];
        Assert.Equal(expected.OrderBy(n => n), names);
        foreach (var forbidden in new[] { "prompt", "answer", "bookings", "plate", "123TU4567", "email", owner.ToString(), parking.Id.ToString(), "Autre parking" })
        {
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Another_owner_gets_404_for_the_history_of_a_parking_that_is_not_theirs()
    {
        var (owner, parking, _) = await ArrangeAsync();
        await SeedAsync(parking.Id, owner, 5, PriceDecision.Applied);
        var stranger = await _api.SeedOwnerAsync();

        var response = await _api.CreateUserClient(stranger).GetAsync(Url(parking.Id));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
