using System.Net;
using System.Net.Http.Json;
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
    /// Stores rates for a parking directly in <c>payments.Rates</c>. Without <paramref name="rates"/>, every
    /// space type gets <see cref="DefaultHourlyMillimes"/>.
    /// </summary>
    public static async Task SeedRatesAsync(
        this ParkinyApiFactory api, TestParking parking, params (SpaceType Type, int HourlyMillimes)[] rates)
    {
        var chosen = rates.Length > 0
            ? rates
            : Enum.GetValues<SpaceType>().Select(t => (Type: t, HourlyMillimes: DefaultHourlyMillimes)).ToArray();

        await using var db = api.Sql.CreatePaymentsDbContext();
        db.Rates.AddRange(chosen.Select(r => new Rate
        {
            ParkingId = parking.Id,
            SpaceType = r.Type,
            HourlyMillimes = r.HourlyMillimes,
            UpdatedAt = DateTimeOffset.UtcNow,
            UpdatedBy = parking.OwnerId,
        }));
        await db.SaveChangesAsync();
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

    /// <summary>Pays (or, with <paramref name="decline"/>, refuses) a pending booking on the simulator; returns the payment id.</summary>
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
