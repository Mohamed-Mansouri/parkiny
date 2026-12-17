using System.Net;
using System.Net.Http.Json;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// P-0136 (bug found in the browser, parent P-0131): the gateway sends the browser back to
/// <c>GET /api/payments/return</c> by a plain navigation, which cannot carry the <c>X-CSRF</c> header, so the CSRF check
/// answered <c>403 Missing anti-forgery header</c>. That one GET is exempt; every other <c>/api</c> call, in particular the
/// state-changing ones, still needs the header.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class GatewayReturnCsrfTests : IDisposable
{
    private readonly ParkinyApiFactory _api;

    public GatewayReturnCsrfTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    /// <summary>A Driver with a pending booking, and a payment started and answered on the simulator (not yet returned).</summary>
    private async Task<(HttpClient Api, HttpClient Browser, Guid PaymentId, Guid BookingId)> ArrangeAsync(bool decline)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1"]);
        var api = _api.CreateUserClient(driver.Id);
        var browser = _api.CreateUserClient(driver.Id, csrf: false); // a navigation: the cookie, no custom header

        var created = await api.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var booking = (await created.Content.ReadFromJsonAsync<BookingDto>())!;
        var start = await api.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"));
        var started = (await start.Content.ReadFromJsonAsync<StartPaymentResponse>())!;
        var orderId = started.RedirectUrl[(started.RedirectUrl.LastIndexOf('/') + 1)..];
        Assert.Equal(HttpStatusCode.NoContent, (await api.PostAsJsonAsync($"/api/payments/simulator/{orderId}", new SimulatorPayRequest(decline))).StatusCode);
        return (api, browser, started.PaymentId, booking.Id);
    }

    [Fact]
    public async Task Coming_back_from_the_gateway_without_the_header_settles_the_payment_and_redirects_to_the_receipt()
    {
        var (api, browser, paymentId, bookingId) = await ArrangeAsync(decline: false);

        var response = await browser.GetAsync($"/api/payments/return?paymentId={paymentId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/paiements/{paymentId}/recu", response.Headers.Location!.OriginalString);
        Assert.Equal(BookingStatus.Upcoming, (await api.GetFromJsonAsync<BookingDto>($"/api/bookings/{bookingId}"))!.Status);
    }

    [Fact]
    public async Task A_refused_payment_comes_back_the_same_way_to_the_payment_page()
    {
        var (_, browser, paymentId, bookingId) = await ArrangeAsync(decline: true);

        var response = await browser.GetAsync($"/api/payments/return?paymentId={paymentId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/reservations/{bookingId}/payer?erreur={PaymentProblemTypes.PaymentDeclined}", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_second_return_of_a_paid_payment_is_a_duplicate_redirect_not_a_403()
    {
        var (_, browser, paymentId, _) = await ArrangeAsync(decline: false);
        await browser.GetAsync($"/api/payments/return?paymentId={paymentId}");

        var again = await browser.GetAsync($"/api/payments/return?paymentId={paymentId}");

        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.Equal($"/paiements/{paymentId}/recu", again.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task An_unknown_payment_is_not_found_not_forbidden()
    {
        var driver = await _api.SeedDriverAsync("Salma Ben Ali");

        var response = await _api.CreateUserClient(driver.Id, csrf: false).GetAsync($"/api/payments/return?paymentId={Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_session_the_return_still_needs_sign_in()
    {
        var response = await _api.CreateAnonymousClient(csrf: false).GetAsync($"/api/payments/return?paymentId={Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/payments/mine")]
    [InlineData("GET", "/api/payments/return/")] // only the exact path is exempt
    [InlineData("GET", "/api/payments/return/extra")]
    [InlineData("GET", "/api/payments/returned")]
    [InlineData("POST", "/api/payments/return")] // only a navigation (GET) is exempt
    [InlineData("PUT", "/api/payments/return")]
    [InlineData("DELETE", "/api/payments/return")]
    [InlineData("POST", "/api/payments/bookings/00000000-0000-0000-0000-000000000001/start")]
    [InlineData("POST", "/api/payments/simulator/SIM-unknown")]
    [InlineData("GET", "/api/payments/admin/failed-refunds")]
    [InlineData("GET", "/api/payments/owner/earnings")]
    [InlineData("POST", "/api/bookings/00000000-0000-0000-0000-000000000001/cancel")]
    public async Task Every_other_api_call_still_refuses_a_missing_header(string method, string path)
    {
        var driver = await _api.SeedDriverAsync("Salma Ben Ali");
        var browser = _api.CreateUserClient(driver.Id, csrf: false);

        var response = await browser.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal(ProblemTypes.Forbidden, problem.GetProperty("type").GetString());
        Assert.Equal("Missing anti-forgery header.", problem.GetProperty("title").GetString());
    }
}
