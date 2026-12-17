using System.Net;
using System.Net.Http.Json;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 US6 « Revenus » (T050; FR-035, FR-036): paid, refunded and net per Tunisia day or month, a refund counting on
/// the day it was made, the midnight boundary, the parking filter and another Owner's parking. Payments are stored
/// directly (with the dates under test) so every instant is exact.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EarningsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public EarningsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private static DateTimeOffset Utc(int month, int day, int hour, int minute = 0, int second = 0) =>
        new(2026, month, day, hour, minute, second, TimeSpan.Zero);

    /// <summary>Stores a succeeded payment for a parking, refunded at <paramref name="refundedAt"/> when given.</summary>
    private async Task PaidAsync(TestParking parking, int millimes, DateTimeOffset settledAt, DateTimeOffset? refundedAt = null)
    {
        var id = Guid.NewGuid();
        await using var db = _sql.CreatePaymentsDbContext();
        db.Payments.Add(new Payment
        {
            Id = id,
            Reference = "PK-" + id.ToString("N")[..9].ToUpperInvariant(),
            BookingId = Guid.NewGuid(),
            DriverId = Guid.NewGuid(),
            ParkingId = parking.Id,
            AmountMillimes = millimes,
            Provider = "Simulator",
            GatewayOrderId = "SIM-" + id.ToString("N"),
            State = PaymentState.Succeeded,
            StartedAt = settledAt.AddMinutes(-1),
            SettledAt = settledAt,
            RefundState = refundedAt is null ? RefundState.None : RefundState.Refunded,
            RefundReason = refundedAt is null ? null : RefundReason.Driver,
            RefundRequestedAt = refundedAt,
            RefundedAt = refundedAt,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<List<EarningsRow>> RowsAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync("/api/payments/owner/earnings" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EarningsDto>())!.Rows.ToList();
    }

    [Fact]
    public async Task Payments_and_a_refund_of_one_day_give_its_paid_refunded_and_net()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        await PaidAsync(parking, 3000, Utc(12, 15, 8));
        await PaidAsync(parking, 2000, Utc(12, 15, 10), refundedAt: Utc(12, 15, 12));

        var rows = await RowsAsync(_api.CreateUserClient(owner), "?year=2026&month=12");

        var row = Assert.Single(rows);
        Assert.Equal((parking.Id, "2026-12-15", 5000, 2000, 3000), (row.ParkingId, row.Period, row.PaidMillimes, row.RefundedMillimes, row.NetMillimes));
        Assert.Equal("Parking Lac 1", row.ParkingName);
    }

    [Fact]
    public async Task Without_a_month_the_totals_are_per_month_of_the_year()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        await PaidAsync(parking, 3000, Utc(11, 10, 9));
        await PaidAsync(parking, 2000, Utc(12, 2, 9));
        await PaidAsync(parking, 1000, Utc(12, 20, 9));

        var rows = await RowsAsync(_api.CreateUserClient(owner), "?year=2026");

        Assert.Equal(new[] { ("2026-11", 3000), ("2026-12", 3000) }, rows.Select(r => (r.Period, r.PaidMillimes)).ToArray());
    }

    [Fact]
    public async Task A_refund_counts_on_its_own_day_and_never_changes_an_earlier_one()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        await PaidAsync(parking, 3000, Utc(11, 30, 12), refundedAt: Utc(12, 1, 9)); // paid 30 November, refunded 1 December
        var client = _api.CreateUserClient(owner);

        var november = Assert.Single(await RowsAsync(client, "?year=2026&month=11"));
        var december = Assert.Single(await RowsAsync(client, "?year=2026&month=12"));

        Assert.Equal(("2026-11-30", 3000, 0, 3000), (november.Period, november.PaidMillimes, november.RefundedMillimes, november.NetMillimes));
        Assert.Equal(("2026-12-01", 0, 3000, -3000), (december.Period, december.PaidMillimes, december.RefundedMillimes, december.NetMillimes));
    }

    [Fact]
    public async Task Tunisia_midnight_splits_the_days_and_the_months()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        await PaidAsync(parking, 1000, Utc(12, 14, 22, 59, 59)); // 23:59:59 on 14 December in Tunisia
        await PaidAsync(parking, 2000, Utc(12, 14, 23)); // 00:00:00 on 15 December
        await PaidAsync(parking, 4000, Utc(11, 30, 22, 59)); // 23:59 on 30 November
        await PaidAsync(parking, 8000, Utc(11, 30, 23)); // 00:00 on 1 December
        var client = _api.CreateUserClient(owner);

        var december = await RowsAsync(client, "?year=2026&month=12");
        var months = await RowsAsync(client, "?year=2026");

        Assert.Equal(new[] { ("2026-12-01", 8000), ("2026-12-14", 1000), ("2026-12-15", 2000) }, december.Select(r => (r.Period, r.PaidMillimes)).ToArray());
        Assert.Equal(new[] { ("2026-11", 4000), ("2026-12", 11000) }, months.Select(r => (r.Period, r.PaidMillimes)).ToArray());
    }

    [Fact]
    public async Task The_parking_filter_keeps_one_parking_and_without_it_each_has_its_rows()
    {
        var owner = await _api.SeedOwnerAsync();
        var first = await _api.SeedBookingParkingAsync(owner, name: "Parking Alpha");
        var second = await _api.SeedBookingParkingAsync(owner, name: "Parking Beta");
        await PaidAsync(first, 3000, Utc(12, 15, 8));
        await PaidAsync(second, 2000, Utc(12, 15, 8));
        var client = _api.CreateUserClient(owner);

        var all = await RowsAsync(client, "?year=2026&month=12");
        var only = await RowsAsync(client, $"?year=2026&month=12&parkingId={second.Id}");

        Assert.Equal(new[] { ("Parking Alpha", 3000), ("Parking Beta", 2000) }, all.Select(r => (r.ParkingName, r.PaidMillimes)).ToArray());
        Assert.Equal(new[] { ("Parking Beta", 2000) }, only.Select(r => (r.ParkingName, r.PaidMillimes)).ToArray());
    }

    [Fact]
    public async Task Another_owners_parking_is_not_found_and_its_payments_never_show()
    {
        var owner = await _api.SeedOwnerAsync();
        var mine = await _api.SeedBookingParkingAsync(owner);
        var other = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), name: "Parking Autre");
        await PaidAsync(mine, 3000, Utc(12, 15, 8));
        await PaidAsync(other, 9000, Utc(12, 15, 8));
        var client = _api.CreateUserClient(owner);

        var rows = await RowsAsync(client, "?year=2026&month=12");
        var refused = await client.GetAsync($"/api/payments/owner/earnings?year=2026&month=12&parkingId={other.Id}");
        var unknown = await client.GetAsync($"/api/payments/owner/earnings?year=2026&month=12&parkingId={Guid.NewGuid()}");

        Assert.Equal(new[] { 3000 }, rows.Select(r => r.PaidMillimes).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Declined_and_unsettled_payments_and_requested_refunds_do_not_count()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        await PaidAsync(parking, 3000, Utc(12, 15, 8));
        await using (var db = _sql.CreatePaymentsDbContext())
        {
            foreach (var (state, settled, refund) in new[]
                     {
                         (PaymentState.Declined, (DateTimeOffset?)Utc(12, 15, 9), RefundState.None),
                         (PaymentState.Started, (DateTimeOffset?)null, RefundState.None),
                         (PaymentState.Succeeded, (DateTimeOffset?)Utc(12, 15, 10), RefundState.Requested), // paid, refund not done yet
                     })
            {
                var id = Guid.NewGuid();
                db.Payments.Add(new Payment
                {
                    Id = id, Reference = "PK-" + id.ToString("N")[..9].ToUpperInvariant(), BookingId = Guid.NewGuid(), DriverId = Guid.NewGuid(),
                    ParkingId = parking.Id, AmountMillimes = 500, Provider = "Simulator", GatewayOrderId = "SIM-" + id.ToString("N"),
                    State = state, StartedAt = Utc(12, 15, 7), SettledAt = settled, RefundState = refund,
                    RefundReason = refund == RefundState.None ? null : RefundReason.Driver, RefundRequestedAt = refund == RefundState.None ? null : Utc(12, 15, 11),
                });
            }

            await db.SaveChangesAsync();
        }

        var row = Assert.Single(await RowsAsync(_api.CreateUserClient(owner), "?year=2026&month=12"));

        Assert.Equal((3500, 0, 3500), (row.PaidMillimes, row.RefundedMillimes, row.NetMillimes)); // 3000 + the paid one whose refund is pending
    }

    [Fact]
    public async Task A_period_without_activity_has_no_rows()
    {
        var owner = await _api.SeedOwnerAsync();
        await _api.SeedBookingParkingAsync(owner);

        Assert.Empty(await RowsAsync(_api.CreateUserClient(owner), "?year=2026&month=3"));
    }

    [Theory]
    [InlineData("?year=2026&month=13")]
    [InlineData("?year=2026&month=0")]
    [InlineData("?year=1999")]
    [InlineData("?year=2101&month=5")]
    public async Task A_year_or_month_out_of_range_is_refused(string query)
    {
        var owner = await _api.SeedOwnerAsync();

        var response = await _api.CreateUserClient(owner).GetAsync("/api/payments/owner/earnings" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Only_a_parking_owner_reads_earnings()
    {
        var driver = await _api.SeedDriverAsync("Salma Ben Ali");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateAnonymousClient().GetAsync("/api/payments/owner/earnings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(driver.Id).GetAsync("/api/payments/owner/earnings")).StatusCode);
    }
}
