using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 US1 « Tarifs » (T015; FR-001–FR-003, FR-005): <c>GET</c> / <c>PUT /api/payments/owner/parkings/{id}/rates</c>.
/// The page lists only the types present in the parking; a save upserts or clears the types sent; each wrong
/// rate is refused with a code on its own field and nothing is saved; another Owner's, an archived or an
/// unknown parking is 404; a Driver and a suspended Owner are refused by the policy.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class RatesEndpointsTests : IAsyncDisposable
{
    private static readonly SpaceSeed[] StandardAndPmr = [new("A01"), new("A02"), new("A03", SpaceType.Pmr)];

    private readonly ParkinyApiFactory _api;

    public RatesEndpointsTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private static string Url(Guid parkingId) => $"/api/payments/owner/parkings/{parkingId}/rates";

    private static SaveRatesRequest Save(params (SpaceType Type, int? Millimes)[] rates) =>
        new(rates.Select(r => new RateDto(r.Type, r.Millimes)).ToList());

    [Fact]
    public async Task An_owner_saves_a_rate_and_reads_it_back_with_only_the_types_of_the_parking()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Parking Tarifs", spaces: StandardAndPmr, withRates: false);
        var client = _api.CreateUserClient(owner);

        var empty = await client.GetFromJsonAsync<RatesDto>(Url(parking.Id));
        Assert.Equal("Parking Tarifs", empty!.ParkingName);
        Assert.Equal([new RateDto(SpaceType.Standard, null), new RateDto(SpaceType.Pmr, null)], empty.Types);

        var response = await client.PutAsJsonAsync(Url(parking.Id), Save((SpaceType.Standard, 2500)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await response.Content.ReadFromJsonAsync<RatesDto>();
        Assert.Equal([new RateDto(SpaceType.Standard, 2500), new RateDto(SpaceType.Pmr, null)], saved!.Types);
        var read = await client.GetFromJsonAsync<RatesDto>(Url(parking.Id));
        Assert.Equal(saved.Types, read!.Types);

        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rate = await db.Rates.SingleAsync(r => r.ParkingId == parking.Id);
        Assert.Equal((SpaceType.Standard, 2500, owner, Now), (rate.SpaceType, rate.HourlyMillimes, rate.UpdatedBy, rate.UpdatedAt));
    }

    [Fact]
    public async Task A_save_changes_or_clears_the_types_sent_and_keeps_the_others()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, withRates: false); // Standard, PMR and electric spaces
        await _api.SeedRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 1500), (SpaceType.Electric, 3000));
        var client = _api.CreateUserClient(owner);

        var response = await client.PutAsJsonAsync(Url(parking.Id), Save((SpaceType.Standard, 100), (SpaceType.Pmr, null)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await response.Content.ReadFromJsonAsync<RatesDto>();
        Assert.Equal(
            [new RateDto(SpaceType.Standard, 100), new RateDto(SpaceType.Pmr, null), new RateDto(SpaceType.Electric, 3000)],
            saved!.Types);

        response = await client.PutAsJsonAsync(Url(parking.Id), Save((SpaceType.Electric, RateRules.MaxMillimes)));
        saved = await response.Content.ReadFromJsonAsync<RatesDto>();
        Assert.Equal(RateRules.MaxMillimes, saved!.Types.Single(t => t.Type == SpaceType.Electric).HourlyMillimes);
    }

    [Fact]
    public async Task A_draft_parking_has_its_rates_page_too()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, ParkingStatus.Draft, spaces: [new("B01", SpaceType.Electric)], withRates: false);

        var response = await _api.CreateUserClient(owner).PutAsJsonAsync(Url(parking.Id), Save((SpaceType.Electric, 4250)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([new RateDto(SpaceType.Electric, 4250)], (await response.Content.ReadFromJsonAsync<RatesDto>())!.Types);
    }

    [Fact]
    public async Task Each_wrong_rate_is_refused_on_its_own_field_and_nothing_is_saved()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, spaces: StandardAndPmr, withRates: false);
        await _api.SeedRatesAsync(parking, (SpaceType.Standard, 2000));
        var client = _api.CreateUserClient(owner);

        var response = await client.PutAsJsonAsync(
            Url(parking.Id),
            Save((SpaceType.Standard, 99), (SpaceType.Pmr, RateRules.MaxMillimes + 1), (SpaceType.Electric, 2000), (SpaceType.Standard, 2500)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, ProblemTypes.Validation);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["rates[0]"] = RateRules.Errors.OutOfRange,
                ["rates[1]"] = RateRules.Errors.OutOfRange,
                ["rates[2]"] = RateRules.Errors.TypeNotInParking,
                ["rates[3]"] = RateRules.Errors.DuplicateType,
            },
            await ErrorsAsync(response));

        foreach (var invalid in new[] { 0, -2500 })
        {
            response = await client.PutAsJsonAsync(Url(parking.Id), Save((SpaceType.Pmr, invalid)));
            Assert.Equal(new Dictionary<string, string> { ["rates[0]"] = RateRules.Errors.OutOfRange }, await ErrorsAsync(response));
        }

        response = await client.PutAsJsonAsync(Url(parking.Id), new { });
        Assert.Equal(new Dictionary<string, string> { ["rates"] = RateRules.Errors.Required }, await ErrorsAsync(response));

        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rate = await db.Rates.SingleAsync(r => r.ParkingId == parking.Id);
        Assert.Equal((SpaceType.Standard, 2000), (rate.SpaceType, rate.HourlyMillimes));
    }

    [Fact]
    public async Task Another_owners_an_archived_or_an_unknown_parking_is_not_found_and_unchanged()
    {
        var owner = await _api.SeedOwnerAsync();
        var foreign = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), spaces: StandardAndPmr, withRates: false);
        var archived = await _api.SeedBookingParkingAsync(owner, ParkingStatus.Archived, spaces: StandardAndPmr, withRates: false);
        var client = _api.CreateUserClient(owner);

        foreach (var parkingId in new[] { foreign.Id, archived.Id, Guid.NewGuid() })
        {
            await AssertProblemAsync(await client.GetAsync(Url(parkingId)), HttpStatusCode.NotFound, ProblemTypes.NotFound);
            await AssertProblemAsync(
                await client.PutAsJsonAsync(Url(parkingId), Save((SpaceType.Standard, 2500))), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        }

        await using var db = _api.Sql.CreatePaymentsDbContext();
        Assert.False(await db.Rates.AnyAsync(r => r.ParkingId == foreign.Id || r.ParkingId == archived.Id));
    }

    [Fact]
    public async Task A_driver_and_a_suspended_owner_are_refused()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner], UserStatus.Suspended);
        var parking = await _api.SeedBookingParkingAsync(owner, spaces: StandardAndPmr, withRates: false);
        var driver = await _api.SeedDriverAsync();

        var suspended = _api.CreateUserClient(owner);
        await AssertProblemAsync(await suspended.GetAsync(Url(parking.Id)), HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended);
        await AssertProblemAsync(
            await suspended.PutAsJsonAsync(Url(parking.Id), Save((SpaceType.Standard, 2500))), HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended);

        var asDriver = _api.CreateUserClient(driver.Id);
        await AssertProblemAsync(await asDriver.GetAsync(Url(parking.Id)), HttpStatusCode.Forbidden, ProblemTypes.Forbidden);
        await AssertProblemAsync(
            await asDriver.PutAsJsonAsync(Url(parking.Id), Save((SpaceType.Standard, 2500))), HttpStatusCode.Forbidden, ProblemTypes.Forbidden);

        await using var db = _api.Sql.CreatePaymentsDbContext();
        Assert.False(await db.Rates.AnyAsync(r => r.ParkingId == parking.Id));
    }

    /// <summary>The <c>errors</c> of a validation problem: field → its single code.</summary>
    private static async Task<Dictionary<string, string>> ErrorsAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("errors").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Single().GetString()!);
    }
}
