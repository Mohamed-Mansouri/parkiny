using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// 005 T008: M2's new states as M3 and M1 see them (contracts/services.md <c>IBookingStates</c>; FR-012,
/// FR-013, FR-017, FR-018). A pending booking holds its space, counts in the 3-booking limit and as a future
/// booking while held; an expired one doesn't. Clock fixed at Monday 12:00 (<see cref="Now"/>).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookingStatesTests : IDisposable
{
    private static readonly DateTime NowUtc = Now.UtcDateTime;

    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public BookingStatesTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql) { RealFutureBookings = true };
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<T> WithAsync<TService, T>(Func<TService, Task<T>> use)
        where TService : notnull
    {
        using var scope = _api.Services.CreateScope();
        return await use(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private Task<T> WithStatesAsync<T>(Func<IBookingStates, Task<T>> use) => WithAsync(use);

    private async Task<BookingState> StateOfAsync(Guid bookingId)
    {
        await using var db = _sql.CreateBookingsDbContext();
        return await db.Bookings.Where(b => b.Id == bookingId).Select(b => b.Status).SingleAsync();
    }

    private async Task<(TestParking Parking, SeededDriver Driver)> ArrangeAsync(params string[] plates)
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: plates.Length == 0 ? ["123TU4567"] : plates);
        return (parking, driver);
    }

    /// <summary>A pending booking tomorrow 10:00–12:00, held until <paramref name="dueInMinutes"/> after now.</summary>
    private Task<Parkiny.Api.Modules.Bookings.Data.Booking> SeedPendingAsync(
        TestParking parking, SeededDriver driver, string space = "A01", int dueInMinutes = 15, int vehicle = 0) =>
        _api.SeedBookingAsync(parking, parking.Space(space), driver, Utc(1, 10), Utc(1, 12), BookingState.Pending, vehicle,
            paymentDueUtc: NowUtc.AddMinutes(dueInMinutes));

    [Fact]
    public async Task A_pending_booking_is_marked_paid_before_its_deadline_only_once()
    {
        var (parking, driver) = await ArrangeAsync();
        var booking = await SeedPendingAsync(parking, driver);

        Assert.True(await WithStatesAsync(s => s.MarkPaidAsync(booking.Id)));
        Assert.Equal(BookingState.Confirmed, await StateOfAsync(booking.Id));
        Assert.False(await WithStatesAsync(s => s.MarkPaidAsync(booking.Id))); // already paid
    }

    [Fact]
    public async Task A_late_cancelled_or_expired_booking_is_never_marked_paid()
    {
        var (parking, driver) = await ArrangeAsync("123TU4567", "200TU1", "201TU1");
        var late = await SeedPendingAsync(parking, driver, "A01", dueInMinutes: 0); // the deadline is now
        var cancelled = await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(1, 10), Utc(1, 12), BookingState.Cancelled, 1);
        var expired = await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(1, 10), Utc(1, 12), BookingState.Expired, 2,
            paymentDueUtc: NowUtc.AddMinutes(-1));

        foreach (var id in new[] { late.Id, cancelled.Id, expired.Id })
        {
            Assert.False(await WithStatesAsync(s => s.MarkPaidAsync(id)));
        }

        Assert.Equal(BookingState.Pending, await StateOfAsync(late.Id));
        Assert.Equal(BookingState.Cancelled, await StateOfAsync(cancelled.Id));
        Assert.Equal(BookingState.Expired, await StateOfAsync(expired.Id));
    }

    [Fact]
    public async Task Holds_expire_at_their_deadline_and_not_before()
    {
        var (parking, driver) = await ArrangeAsync("123TU4567", "200TU1");
        var booking = await SeedPendingAsync(parking, driver);
        var confirmed = await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(1, 10), Utc(1, 12), vehicle: 1);

        _api.Clock.Set(Now.AddMinutes(15).AddSeconds(-1));
        await WithStatesAsync(s => s.ExpireDueAsync());
        Assert.Equal(BookingState.Pending, await StateOfAsync(booking.Id));

        _api.Clock.Set(Now.AddMinutes(15));
        Assert.True(await WithStatesAsync(s => s.ExpireDueAsync()) >= 1);
        Assert.Equal(BookingState.Expired, await StateOfAsync(booking.Id));
        Assert.Equal(BookingState.Confirmed, await StateOfAsync(confirmed.Id));
    }

    [Fact]
    public async Task A_pending_booking_holds_its_space_until_it_expires()
    {
        var (parking, driver) = await ArrangeAsync();
        var other = await _api.SeedDriverAsync(plates: ["300TU1"]);
        await SeedPendingAsync(parking, driver);
        var client = _api.CreateUserClient(other.Id);
        var request = Request(parking.Id, parking.Space("A01").Id, other.VehicleIds[0]);

        await AssertProblemAsync(await client.PostAsJsonAsync("/api/bookings", request), HttpStatusCode.Conflict, BookingProblemTypes.SpaceTaken);

        _api.Clock.Set(Now.AddMinutes(15));
        await WithStatesAsync(s => s.ExpireDueAsync());
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/bookings", request)).StatusCode);
    }

    [Fact]
    public async Task A_pending_booking_counts_in_the_three_booking_limit_while_held()
    {
        var (parking, driver) = await ArrangeAsync("123TU4567", "200TU1", "201TU1", "202TU1");
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 12), vehicle: 0);
        await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(1, 10), Utc(1, 12), vehicle: 1);
        await SeedPendingAsync(parking, driver, "A03", vehicle: 2);
        var client = _api.CreateUserClient(driver.Id);
        var request = Request(parking.Id, parking.Space("A04").Id, driver.VehicleIds[3]);

        await AssertProblemAsync(await client.PostAsJsonAsync("/api/bookings", request), HttpStatusCode.Conflict, BookingProblemTypes.BookingLimit);

        _api.Clock.Set(Now.AddMinutes(15));
        await WithStatesAsync(s => s.ExpireDueAsync());
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/bookings", request)).StatusCode);
    }

    [Fact]
    public async Task M1_sees_a_pending_booking_as_a_future_booking_and_an_expired_one_as_none()
    {
        var (parking, driver) = await ArrangeAsync("123TU4567", "200TU1");
        var pending = await SeedPendingAsync(parking, driver, "A01");
        var expired = await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(1, 10), Utc(1, 12), BookingState.Expired, 1,
            paymentDueUtc: NowUtc.AddMinutes(-1));

        var booked = await WithAsync<IFutureBookings, IReadOnlySet<Guid>>(f => f.BookedSpacesAsync([pending.SpaceId, expired.SpaceId]));
        Assert.Equal(pending.SpaceId, Assert.Single(booked));
        Assert.True(await WithAsync<IFutureBookings, bool>(f => f.HasAnyAsync(parking.Id)));

        _api.Clock.Set(Now.AddMinutes(15));
        await WithStatesAsync(s => s.ExpireDueAsync());
        Assert.False(await WithAsync<IFutureBookings, bool>(f => f.HasAnyAsync(parking.Id)));
    }

    [Fact]
    public async Task Payment_and_receipt_facts_are_read_for_the_right_Driver_only()
    {
        var (parking, driver) = await ArrangeAsync();
        var booking = await SeedPendingAsync(parking, driver);

        var payable = await WithStatesAsync(s => s.GetForPaymentAsync(driver.Id, booking.Id));
        Assert.Equal(
            new PayableBooking(booking.Id, driver.Id, parking.Id, "Parking Lac 1", BookingState.Pending, NowUtc.AddMinutes(15), Utc(1, 10), Utc(1, 12)),
            payable);
        Assert.Null(await WithStatesAsync(s => s.GetForPaymentAsync(Guid.NewGuid(), booking.Id)));
        Assert.Null(await WithStatesAsync(s => s.GetForPaymentAsync(driver.Id, Guid.NewGuid())));

        var receipt = await WithStatesAsync(s => s.GetForReceiptAsync(booking.Id));
        Assert.Equal(
            new ReceiptBooking(booking.Id, driver.Id, "Parking Lac 1", "Rue du Lac Léman, Les Berges du Lac, Tunis", "Niveau 0", "A01",
                "123TU4567", "2026-12-15T10:00", "2026-12-15T12:00", BookingStatus.AwaitingPayment),
            receipt);
    }

    [Fact]
    public async Task Without_M3_the_ports_keep_the_004_behaviour()
    {
        // Until 005's user stories replace them, M2's defaults give no price, no hold and no payment facts.
        var hold = await WithAsync<IBookingPricing, TimeSpan?>(p => Task.FromResult(p.HoldFor));
        Assert.Null(hold);
        Assert.Empty(await WithAsync<IBookingPricing, IReadOnlyDictionary<Guid, IReadOnlyDictionary<Parkiny.Shared.ParkingBuilder.SpaceType, int>>>(
            p => p.RatesAsync([Guid.NewGuid()])));
        Assert.Empty(await WithAsync<IBookingPayments, IReadOnlyDictionary<Guid, BookingPaymentInfo>>(p => p.GetAsync([Guid.NewGuid()])));

        var (parking, driver) = await ArrangeAsync();
        var response = await _api.CreateUserClient(driver.Id)
            .PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));
        Assert.Equal(BookingStatus.Upcoming, (await response.Content.ReadFromJsonAsync<BookingDto>())!.Status);
    }
}
