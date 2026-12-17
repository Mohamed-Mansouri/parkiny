using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// Shared steps of the 005 tests (T012; decision D10): rates seeded directly in M3's table, and a booking made
/// and paid through the real endpoints and the simulator, the way a Driver does it.
/// </summary>
public static class PaymentsTestHelper
{
    /// <summary>The default rates: 2,000 TND/h for every type (spec US2's example).</summary>
    public const int DefaultHourlyMillimes = 2000;

    /// <summary>
    /// Stores rates for a parking directly in <c>payments.Rates</c> (a type that already has one is changed).
    /// Without <paramref name="rates"/>, every space type gets <see cref="DefaultHourlyMillimes"/>.
    /// </summary>
    public static async Task SeedRatesAsync(
        this ParkinyApiFactory api, TestParking parking, params (SpaceType Type, int HourlyMillimes)[] rates)
    {
        var chosen = rates.Length > 0
            ? rates
            : Enum.GetValues<SpaceType>().Select(t => (Type: t, HourlyMillimes: DefaultHourlyMillimes)).ToArray();

        await using var db = api.Sql.CreatePaymentsDbContext();
        var existing = await db.Rates.Where(r => r.ParkingId == parking.Id).ToListAsync();
        foreach (var (type, millimes) in chosen)
        {
            var rate = existing.FirstOrDefault(r => r.SpaceType == type);
            if (rate is null)
            {
                rate = new Rate { ParkingId = parking.Id, SpaceType = type };
                db.Rates.Add(rate);
            }

            rate.HourlyMillimes = millimes;
            rate.UpdatedAt = DateTimeOffset.UtcNow;
            rate.UpdatedBy = parking.OwnerId;
        }

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Stores the price of a booking seeded directly (<c>SeedBookingAsync</c> doesn't go through M2's service, so
    /// nothing fixed its price): <c>BookingCharges</c> at the given hourly rate, as M3 would have stored it.
    /// </summary>
    public static async Task<int> SeedChargeAsync(
        this ParkinyApiFactory api, TestParking parking, Api.Modules.Bookings.Data.Booking booking, int hourlyMillimes = DefaultHourlyMillimes)
    {
        var quarters = Api.Modules.Payments.Pricing.PriceRules.Quarters(booking.StartUtc, booking.EndUtc);
        var amount = Api.Modules.Payments.Pricing.PriceRules.Price(hourlyMillimes, quarters);
        await using var db = api.Sql.CreatePaymentsDbContext();
        db.BookingCharges.Add(new BookingCharge
        {
            BookingId = booking.Id,
            DriverId = booking.DriverId,
            ParkingId = parking.Id,
            SpaceType = booking.SpaceType,
            HourlyMillimes = hourlyMillimes,
            Quarters = quarters,
            AmountMillimes = amount,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        return amount;
    }

    /// <summary>
    /// Books through <c>POST /api/bookings</c> and, when the booking awaits payment, pays it on the simulator:
    /// start → « Payer » on the simulator page → return. Returns the booking as <c>GET /api/bookings/{id}</c>
    /// shows it afterwards (« À venir » once paid). Before the payment step exists (005 US3), bookings are
    /// confirmed at once and this only books.
    /// </summary>
    public static async Task<BookingDto> BookAndPayAsync(this HttpClient driver, CreateBookingRequest request)
    {
        var created = await driver.PostAsJsonAsync("/api/bookings", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var booking = (await created.Content.ReadFromJsonAsync<BookingDto>())!;
        if (booking.Status != BookingStatus.AwaitingPayment)
        {
            return booking;
        }

        await driver.PayAsync(booking.Id);
        return (await driver.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!;
    }

    /// <summary>Pays (or, with <paramref name="decline"/>, refuses) a pending booking on the simulator; returns the payment id.
    /// On the simulator's page this is a fake test number (any 16 digits) and the confirmation code <c>0000</c> (any other
    /// 4 digits, or « Annuler », is <paramref name="decline"/>); the page checks them in the browser and sends the server
    /// only the outcome, so the helper sends the same: one boolean (P-0137, FR-025).
    /// </summary>
    public static async Task<Guid> PayAsync(this HttpClient driver, Guid bookingId, bool decline = false)
    {
        var start = await driver.PostAsJsonAsync($"/api/payments/bookings/{bookingId}/start", new StartPaymentRequest("fr"));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var started = (await start.Content.ReadFromJsonAsync<StartPaymentResponse>())!;

        var orderId = started.RedirectUrl[(started.RedirectUrl.LastIndexOf('/') + 1)..];
        var chosen = await driver.PostAsJsonAsync($"/api/payments/simulator/{orderId}", new SimulatorPayRequest(decline));
        Assert.Equal(HttpStatusCode.NoContent, chosen.StatusCode);

        var returned = await driver.GetAsync($"/api/payments/return?paymentId={started.PaymentId}");
        Assert.Equal(HttpStatusCode.Redirect, returned.StatusCode);
        return started.PaymentId;
    }
}
