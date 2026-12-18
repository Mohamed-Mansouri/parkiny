using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Payments.Pricing;
using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 008 T012: <see cref="PricingInputBuilder"/> on a real parking and real rates (M1's directory and 005's
/// <see cref="RateService"/>) with a scripted booking-statistics source: types without a rate are left out, whole
/// percents, weekday order, the window comes from the clock, and no personal data reaches the input (SC-003).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PricingInputBuilderTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public PricingInputBuilderTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private sealed class FakeUser(Guid? id) : ICurrentUser
    {
        public Guid? UserId => id;
        public IReadOnlyList<Role> Roles => [Role.ParkingOwner];
        public bool IsOnboarding => false;
        public bool IsSuspended => false;
        public bool IsInRole(Role role) => Roles.Contains(role);
    }

    /// <summary>
    /// A booking source that knows names, e-mails and plates (to prove none of them comes out) and answers
    /// with the numbers the test scripted, as the real <see cref="IBookingStatistics"/> does.
    /// </summary>
    private sealed class FakeStatistics : IBookingStatistics
    {
        public static readonly string[] PersonalData = ["Samia Ben Salah", "samia.bensalah@example.com", "123TU4567", "Karim Trabelsi", "karim@example.org", "987TU6543"];

        public (DateTime From, DateTime To)? Window { get; private set; }

        public Task<BookingStatisticsResult> GetAsync(Guid parkingId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        {
            Window = (fromUtc, toUtc);
            return Task.FromResult(new BookingStatisticsResult(
                Bookings: 32,
                Cancelled: 4,
                Expired: 1,
                OccupancyByType: new Dictionary<SpaceType, double>
                {
                    [SpaceType.Standard] = 0.864,
                    [SpaceType.Pmr] = 0.875,
                    [SpaceType.Electric] = 0.5,
                },
                OccupancyByHour: Enumerable.Range(0, 24).Select(h => h / 100d).ToList(),
                OccupancyByWeekday: [0.70, 0.68, 0.66, 0.71, 0.82, 0.40, 0.25]));
        }
    }

    private async Task<(PricingSnapshot? Snapshot, FakeStatistics Stats)> BuildAsync(Guid callerId, TestParking parking)
    {
        using var scope = _api.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IParkingDirectory>();
        await using var db = _sql.CreatePaymentsDbContext();
        var stats = new FakeStatistics();
        var rates = new RateService(db, directory, new FakeUser(callerId), _api.Clock);
        var builder = new PricingInputBuilder(rates, directory, stats, _api.Clock);
        return (await builder.BuildAsync(parking.Id), stats);
    }

    private async Task<TestParking> ArrangeAsync(Guid ownerId)
    {
        var parking = await _api.SeedBookingParkingAsync(ownerId, withRates: false);
        await _api.SetRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 2500)); // no electric rate
        return parking;
    }

    [Fact]
    public async Task Types_without_a_rate_are_left_out_and_percents_are_whole()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await ArrangeAsync(owner);

        var (snapshot, _) = await BuildAsync(owner, parking);

        var input = Assert.IsType<PricingSnapshot>(snapshot).Input;
        Assert.Equal([SpaceType.Standard, SpaceType.Pmr], input.Types.Select(t => t.Type));
        var standard = input.Types[0];
        Assert.Equal(6, standard.Spaces); // A10 is out of service
        Assert.Equal(2000, standard.RateMillimes);
        Assert.Equal(86, standard.OccupancyPercent);
        Assert.Equal(2, input.Types[1].Spaces);
        Assert.Equal(88, input.Types[1].OccupancyPercent); // 87.5 → half up
        Assert.Equal(32, input.Bookings);
        Assert.Equal(13, input.CancelledPercent); // 4 / 32 = 12.5 → 13
        Assert.Equal(3, input.ExpiredPercent); // 1 / 32 = 3.125 → 3
        Assert.Equal(PricingRulesWindow, input.WindowDays);
    }

    private const int PricingRulesWindow = Parkiny.Shared.Payments.PricingRules.WindowDays;

    [Fact]
    public async Task Hours_and_weekdays_keep_their_order_in_whole_percents()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await ArrangeAsync(owner);

        var input = (await BuildAsync(owner, parking)).Snapshot!.Input;

        Assert.Equal(Enumerable.Range(0, 24), input.OccupancyByHourPercent);
        Assert.Equal([70, 68, 66, 71, 82, 40, 25], input.OccupancyByWeekdayPercent);
        var json = input.ToJson();
        Assert.Contains("\"monday\": 70", json);
        Assert.Contains("\"sunday\": 25", json);
        Assert.Contains("\"currentRateTnd\": 2.000", json);
        Assert.Contains("\"type\": \"pmr\"", json);
        Assert.DoesNotContain("electric", json);
    }

    [Fact]
    public async Task The_window_is_the_last_30_days_up_to_the_clock()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await ArrangeAsync(owner);

        var (_, stats) = await BuildAsync(owner, parking);

        Assert.Equal((Now.UtcDateTime.AddDays(-30), Now.UtcDateTime), stats.Window);
    }

    [Fact]
    public async Task Another_owners_parking_gives_nothing()
    {
        var parking = await ArrangeAsync(await _api.SeedOwnerAsync());

        var (snapshot, stats) = await BuildAsync(await _api.SeedOwnerAsync(), parking);

        Assert.Null(snapshot);
        Assert.Null(stats.Window); // the statistics are not even asked
    }

    [Fact]
    public async Task No_personal_data_reaches_the_input()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await ArrangeAsync(owner);
        var driver = await _api.SeedDriverAsync(displayName: "Samia Ben Salah", plates: "123TU4567");
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(-3, 10), Utc(-3, 12), BookingState.Confirmed, plate: "123TU4567");

        var snapshot = (await BuildAsync(owner, parking)).Snapshot!;
        var text = snapshot.Input.ToJson() + System.Text.Json.JsonSerializer.Serialize(snapshot.Input);

        foreach (var secret in FakeStatistics.PersonalData.Append(driver.Id.ToString()).Append(parking.Id.ToString()).Append("Parking Lac").Append("Rue du Lac"))
        {
            Assert.DoesNotContain(secret, text);
        }
    }
}
