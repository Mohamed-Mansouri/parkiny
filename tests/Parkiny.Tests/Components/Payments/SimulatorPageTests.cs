extern alias client;

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using Parkiny.Api.Bff;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using Simulator = client::Parkiny.Client.Modules.Payments.Pages.Simulator;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Payments;

/// <summary>
/// The simulator's card page rendered with bUnit against the real API (P-0137; FR-024, FR-025): step 1 « Paiement par
/// carte » (format checks in the browser only), step 2 « Code de confirmation » (0000 pays, any other 4 digits or
/// « Annuler » is a refusal), and the proof that the card number, expiry, name and code never reach the server: every
/// request the page makes is recorded and searched for them. The numbers typed here are obviously fake.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SimulatorPageTests : IAsyncDisposable
{
    private const string FakeNumber = "1234 5678 9012 3456";
    private const string FakeExpiry = "12/29";
    private const string FakeName = "Testeur Parkiny";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();
    private readonly List<string> _requests = [];

    public SimulatorPageTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    /// <summary>Writes every request (method, full URL, body) the page sends, then passes it on.</summary>
    private sealed class Recorder(List<string> log) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            log.Add($"{request.Method} {request.RequestUri} {body}");
            return await base.SendAsync(request, cancellationToken);
        }
    }

    private sealed record Arranged(string OrderId, Guid PaymentId, Guid BookingId, HttpClient Browser);

    /// <summary>A pending booking with a payment started, and a UI whose HTTP client records its requests.</summary>
    private async Task<Arranged> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Parking Simulé");
        var driver = await _api.SeedDriverAsync("Salma", plates: ["111TU1"]);
        var client = _api.CreateUserClient(driver.Id);
        var created = await client.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));
        var booking = (await created.Content.ReadFromJsonAsync<BookingDto>())!;
        var start = await client.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"));
        var started = (await start.Content.ReadFromJsonAsync<StartPaymentResponse>())!;
        var orderId = started.RedirectUrl[(started.RedirectUrl.LastIndexOf('/') + 1)..];

        var recorded = _api.CreateDefaultClient(new Recorder(_requests));
        recorded.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, driver.Id.ToString());
        recorded.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(recorded);
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudBlazor.MudPopoverProvider>();
        return new Arranged(orderId, started.PaymentId, booking.Id, _api.CreateUserClient(driver.Id, csrf: false));
    }

    private IRenderedComponent<Simulator> OpenStep1(Arranged a)
    {
        var page = _ui.Render<Simulator>(p => p.Add(x => x.OrderId, a.OrderId));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#sim-pay")), Wait);
        return page;
    }

    private static void FillCard(IRenderedComponent<Simulator> page, string number = FakeNumber, string expiry = FakeExpiry, string name = FakeName)
    {
        page.Find("#sim-card-number").Change(number);
        page.Find("#sim-expiry").Change(expiry);
        page.Find("#sim-name").Change(name);
    }

    private IRenderedComponent<Simulator> OpenStep2(Arranged a)
    {
        var page = OpenStep1(a);
        FillCard(page);
        page.Find("#sim-pay").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#sim-code")), Wait);
        return page;
    }

    private async Task<(PaymentState State, BookingState Booking)> StatesAsync(Arranged a)
    {
        await using var payments = _sql.CreatePaymentsDbContext();
        await using var bookings = _sql.CreateBookingsDbContext();
        return ((await payments.Payments.AsNoTracking().SingleAsync(p => p.Id == a.PaymentId)).State,
            (await bookings.Bookings.AsNoTracking().SingleAsync(b => b.Id == a.BookingId)).Status);
    }

    private string Uri => _ui.Services.GetRequiredService<NavigationManager>().Uri;

    [Fact]
    public async Task Step_1_shows_the_merchant_booking_amount_test_notice_and_three_card_fields()
    {
        var a = await ArrangeAsync();

        var page = OpenStep1(a);

        Assert.Equal(T("Payments_SimHeading"), page.Find("#sim-heading").TextContent.Trim());
        Assert.Equal(T("Payments_SimMerchant"), page.Find("#sim-title").TextContent.Trim());
        Assert.Contains("Parking Simulé", page.Find("#sim-booking").TextContent);
        Assert.Contains(Money.Format(4000, CultureInfo.CurrentCulture), page.Find("#sim-amount").TextContent);
        Assert.Equal(T("Payments_SimIntro"), page.Find("#sim-test-notice").TextContent.Trim());
        Assert.Equal(3, page.FindAll("#sim-card-step input").Count);
        Assert.Equal(T("Payments_SimPay"), page.Find("#sim-pay").TextContent.Trim());
        Assert.Empty(page.FindAll("#sim-decline"));
        Assert.Empty(page.FindAll("#sim-code"));
    }

    [Theory]
    [InlineData("1234 5678 9012 345", "12/29", "Salma", "sim-card-number")] // 15 digits
    [InlineData("1234 5678 9012 34567", "12/29", "Salma", "sim-card-number")] // 17 digits
    [InlineData("1234-5678-9012-3456", "12/29", "Salma", "sim-card-number")]
    [InlineData("abcd 5678 9012 3456", "12/29", "Salma", "sim-card-number")]
    [InlineData("", "12/29", "Salma", "sim-card-number")]
    [InlineData("1234567890123456", "13/29", "Salma", "sim-expiry")]
    [InlineData("1234567890123456", "00/29", "Salma", "sim-expiry")]
    [InlineData("1234567890123456", "1229", "Salma", "sim-expiry")]
    [InlineData("1234567890123456", "", "Salma", "sim-expiry")]
    [InlineData("1234567890123456", "12/29", "   ", "sim-name")]
    public async Task A_badly_formed_field_stays_on_step_1_with_its_error_and_sends_nothing(string number, string expiry, string name, string badField)
    {
        var a = await ArrangeAsync();
        var page = OpenStep1(a);
        var before = _requests.Count;

        FillCard(page, number, expiry, name);
        page.Find("#sim-pay").Click();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".mud-input-error")), Wait);
        Assert.NotEmpty(page.FindAll("#sim-card-step"));
        Assert.Empty(page.FindAll("#sim-code"));
        Assert.True(page.Find($"#{badField}").ClosestParentIsInError());
        Assert.Equal(before, _requests.Count); // nothing was sent
    }

    [Fact]
    public async Task A_well_formed_card_opens_step_2_and_the_card_fields_are_gone()
    {
        var a = await ArrangeAsync();

        var page = OpenStep2(a);

        Assert.Equal(T("Payments_SimCodeTitle"), page.Find("#sim-heading").TextContent.Trim());
        Assert.Equal(T("Payments_SimCodeText"), page.Find("#sim-code-text").TextContent.Trim());
        Assert.Empty(page.FindAll("#sim-card-number"));
        Assert.Empty(page.FindAll("#sim-expiry"));
        Assert.Empty(page.FindAll("#sim-name"));
        Assert.Equal(T("Payments_SimConfirm"), page.Find("#sim-confirm").TextContent.Trim());
        Assert.Equal(T("Payments_SimCancel"), page.Find("#sim-cancel").TextContent.Trim());
        Assert.Equal((PaymentState.Started, BookingState.Pending), await StatesAsync(a)); // nothing decided yet
    }

    [Fact]
    public async Task The_code_0000_pays_and_the_booking_becomes_upcoming_after_the_return()
    {
        var a = await ArrangeAsync();
        var page = OpenStep2(a);

        page.Find("#sim-code").Change(SimulatorCard.ValidCode);
        page.Find("#sim-confirm").Click();

        page.WaitForAssertion(() => Assert.Contains($"/api/payments/return?paymentId={a.PaymentId}", Uri), Wait);
        var back = await a.Browser.GetAsync($"/api/payments/return?paymentId={a.PaymentId}"); // what the browser does next
        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        Assert.Equal($"/paiements/{a.PaymentId}/recu", back.Headers.Location!.OriginalString);
        Assert.Equal((PaymentState.Succeeded, BookingState.Confirmed), await StatesAsync(a));
    }

    [Theory]
    [InlineData("1234")]
    [InlineData("0001")]
    [InlineData("9999")]
    public async Task Any_other_4_digit_code_refuses_the_payment_and_the_booking_stays_pending(string wrongCode)
    {
        var a = await ArrangeAsync();
        var page = OpenStep2(a);

        page.Find("#sim-code").Change(wrongCode);
        page.Find("#sim-confirm").Click();

        page.WaitForAssertion(() => Assert.Contains($"/api/payments/return?paymentId={a.PaymentId}", Uri), Wait);
        var back = await a.Browser.GetAsync($"/api/payments/return?paymentId={a.PaymentId}");
        Assert.Equal($"/reservations/{a.BookingId}/payer?erreur={PaymentProblemTypes.PaymentDeclined}", back.Headers.Location!.OriginalString);
        Assert.Equal((PaymentState.Declined, BookingState.Pending), await StatesAsync(a));
    }

    [Fact]
    public async Task Annuler_ends_as_a_refusal_too()
    {
        var a = await ArrangeAsync();
        var page = OpenStep2(a);

        page.Find("#sim-cancel").Click();

        page.WaitForAssertion(() => Assert.Contains($"/api/payments/return?paymentId={a.PaymentId}", Uri), Wait);
        await a.Browser.GetAsync($"/api/payments/return?paymentId={a.PaymentId}");
        Assert.Equal((PaymentState.Declined, BookingState.Pending), await StatesAsync(a));
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    public async Task A_code_that_is_not_4_digits_is_an_error_and_decides_nothing(string badCode)
    {
        var a = await ArrangeAsync();
        var page = OpenStep2(a);
        var before = _requests.Count;

        page.Find("#sim-code").Change(badCode);
        page.Find("#sim-confirm").Click();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".mud-input-error")), Wait);
        Assert.Equal(before, _requests.Count);
        Assert.Equal((PaymentState.Started, BookingState.Pending), await StatesAsync(a));
    }

    [Fact]
    public async Task No_card_value_or_code_ever_reaches_the_server()
    {
        var a = await ArrangeAsync();
        var page = OpenStep2(a);
        page.Find("#sim-code").Change("4321");
        page.Find("#sim-confirm").Click();
        page.WaitForAssertion(() => Assert.Contains("/api/payments/return", Uri), Wait);

        var sent = string.Join('\n', _requests) + "\n" + Uri;

        foreach (var secret in new[] { FakeNumber, FakeNumber.Replace(" ", ""), "1234", "5678", "9012", "3456", FakeExpiry, FakeName, "Testeur", "4321" })
        {
            Assert.DoesNotContain(secret, sent.Replace(a.PaymentId.ToString(), "").Replace(a.OrderId, "").Replace(a.BookingId.ToString(), ""));
        }

        // The only request that carries a choice is the outcome, a bare boolean.
        var post = Assert.Single(_requests, r => r.StartsWith("POST", StringComparison.Ordinal));
        Assert.EndsWith("{\"decline\":true}", post);
    }
}

internal static class SimulatorPageHelpers
{
    /// <summary>True when the MudBlazor input holding this element is marked as having an error.</summary>
    public static bool ClosestParentIsInError(this AngleSharp.Dom.IElement input)
    {
        for (var e = input; e is not null; e = e.ParentElement)
        {
            if (e.ClassList.Contains("mud-input-error"))
            {
                return true;
            }
        }

        return false;
    }
}
