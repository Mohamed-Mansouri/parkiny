extern alias client;

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using Parkiny.Api.Bff;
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
/// The simulator's gateway-style page rendered with bUnit against the real API (P-0137, P-0138; FR-024, FR-025): the
/// Parkiny logo and no one else's branding, « Numéro de la commande » and its reference, the live countdown to the hold's
/// deadline and the expired state, step 1 (card number, month and year drop-downs, security code, name, optional e-mail,
/// the amount on the button), step 2 (0000 pays, any other 4 digits or « Annuler » is a refusal), and the proof that
/// nothing typed reaches the server: every request the page makes is recorded and searched. The values typed here are
/// obviously fake.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SimulatorPageTests : IAsyncDisposable
{
    private const string FakeNumber = "1234 5678 9012 3456";
    private const string FakeMonth = "07";
    private static readonly string FakeYear = (DateTime.UtcNow.Year + 3).ToString(CultureInfo.InvariantCulture);
    private const string FakeSecurity = "987";
    private const string FakeName = "Testeur Parkiny";
    private const string FakeEmail = "testeur@example.test";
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

    private static void FillCard(
        IRenderedComponent<Simulator> page, string number = FakeNumber, string month = FakeMonth, string year = "", string security = FakeSecurity,
        string name = FakeName, string? email = FakeEmail)
    {
        page.Find("#sim-card-number").Change(number);
        page.Find("#sim-month").Change(month);
        page.Find("#sim-year").Change(year.Length == 0 ? FakeYear : year);
        page.Find("#sim-security").Change(security);
        page.Find("#sim-name").Change(name);
        if (email is not null)
        {
            page.Find("#sim-email").Change(email);
        }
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

    private static bool InError(AngleSharp.Dom.IElement input)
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

    [Fact]
    public async Task Step_1_has_the_parkiny_logo_the_order_reference_the_countdown_and_every_field()
    {
        var a = await ArrangeAsync();

        var page = OpenStep1(a);

        Assert.Equal("Parkiny", page.Find("#sim-logo .brand-name").TextContent.Trim());
        Assert.Equal(T("Payments_SimOrderNumber"), page.Find("#sim-heading").TextContent.Trim());
        Assert.Matches("^REF[0-9A-F]{12}$", page.Find("#sim-reference").TextContent.Trim());
        Assert.Contains(T("Payments_SimSession"), page.Find("#sim-session").TextContent);
        Assert.Matches(@"^1[45] min\. \d{2} sec\.$", page.Find("#sim-session strong").TextContent.Trim()); // 15 minutes less the seconds that passed
        Assert.Contains("Parking Simulé", page.Find("#sim-booking").TextContent);

        Assert.Equal(T("Payments_SimCardNumber"), page.Find("#sim-card-number").GetAttribute("placeholder"));
        Assert.NotEmpty(page.FindAll(".mud-input-adornment-start")); // the card icon inside the field
        var months = page.FindAll("#sim-month option").Select(o => o.GetAttribute("value") ?? "").ToArray();
        string[] expectedMonths = ["", .. Enumerable.Range(1, 12).Select(m => m.ToString("00", CultureInfo.InvariantCulture))];
        Assert.Equal(expectedMonths, months);
        Assert.Equal(T("Payments_SimMonth"), page.Find("#sim-month option").TextContent);
        var years = page.FindAll("#sim-year option").Select(o => o.GetAttribute("value")).ToArray();
        Assert.Equal(11 + 1, years.Length);
        Assert.Equal(T("Payments_SimYear"), page.Find("#sim-year option").TextContent);
        Assert.Equal(T("Payments_SimSecurity"), page.Find("#sim-security").GetAttribute("placeholder"));
        Assert.Equal("password", page.Find("#sim-security").GetAttribute("type"));
        Assert.Equal(T("Payments_SimName"), page.Find("#sim-name").GetAttribute("placeholder"));
        Assert.True(page.Find("#sim-email-check").HasAttribute("checked"));
        Assert.Equal(T("Payments_SimEmailLabel"), page.Find("label[for='sim-email-check']").TextContent.Trim());
        Assert.NotNull(page.Find("#sim-email"));

        Assert.Equal(T("Payments_SimIntro"), page.Find("#sim-test-notice").TextContent.Trim());
        Assert.Equal(string.Format(T("Payments_SimPayAmount"), Money.Format(4000, CultureInfo.CurrentCulture)), page.Find("#sim-pay").TextContent.Trim());
        Assert.Contains(T("Payments_SimSecure"), page.Find(".gw-secure").TextContent);
        Assert.Equal(3, page.FindAll(".gw-mark").Count);
        Assert.Empty(page.FindAll("#sim-code"));
    }

    [Fact]
    public async Task The_page_carries_no_one_elses_branding()
    {
        var a = await ArrangeAsync();

        var page = OpenStep1(a);

        foreach (var brand in new[] { "ClicToPay", "Clic To Pay", "Monétique", "Monetique", "Visa", "Mastercard", "SMT" })
        {
            Assert.DoesNotContain(brand, page.Markup, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Empty(page.FindAll("img"));
    }

    [Fact]
    public async Task The_countdown_counts_down_live_to_the_deadline()
    {
        var a = await ArrangeAsync();
        var page = OpenStep1(a);
        var first = page.Find("#sim-session strong").TextContent.Trim();

        page.WaitForAssertion(() => Assert.NotEqual(first, page.Find("#sim-session strong").TextContent.Trim()), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task When_the_hold_is_over_the_page_says_it_has_expired_and_offers_no_payment()
    {
        var a = await ArrangeAsync();
        _api.Clock.Advance(TimeSpan.FromMinutes(16)); // past the 15-minute deadline

        var page = _ui.Render<Simulator>(p => p.Add(x => x.OrderId, a.OrderId));

        page.WaitForAssertion(() => Assert.Contains(T("Problem_hold_expired"), page.Find("#sim-expired").TextContent), Wait);
        Assert.Empty(page.FindAll("#sim-pay"));
        Assert.Empty(page.FindAll("#sim-card-number"));
    }

    public static TheoryData<string, string, string, string, string, string, string> BadFields => new()
    {
        // number, month, year, security, name, email, the field that is refused
        { "1234 5678 9012 345", "07", "", "987", "Salma", "a@b.test", "number" }, // 15 digits
        { "1234-5678-9012-3456", "07", "", "987", "Salma", "a@b.test", "number" },
        { "", "07", "", "987", "Salma", "a@b.test", "number" },
        { "1234567890123456", "", "", "987", "Salma", "a@b.test", "expiry" }, // no month chosen
        { "1234567890123456", "07", "none", "987", "Salma", "a@b.test", "expiry" }, // no year chosen
        { "1234567890123456", "07", "", "98", "Salma", "a@b.test", "security" },
        { "1234567890123456", "07", "", "98a", "Salma", "a@b.test", "security" },
        { "1234567890123456", "07", "", "9876", "Salma", "a@b.test", "security" }, // the field takes 3 characters at most
        { "1234567890123456", "07", "", "987", "   ", "a@b.test", "name" },
        { "1234567890123456", "07", "", "987", "Salma", "not an email", "email" },
        { "1234567890123456", "07", "", "987", "Salma", "a@b", "email" },
    };

    [Theory]
    [MemberData(nameof(BadFields))]
    public async Task A_badly_formed_field_stays_on_step_1_with_its_error_and_sends_nothing(
        string number, string month, string year, string security, string name, string email, string bad)
    {
        var a = await ArrangeAsync();
        var page = OpenStep1(a);
        var before = _requests.Count;

        page.Find("#sim-card-number").Change(number);
        page.Find("#sim-month").Change(month);
        if (year != "none")
        {
            page.Find("#sim-year").Change(year.Length == 0 ? FakeYear : year);
        }

        page.Find("#sim-security").Change(security);
        page.Find("#sim-name").Change(name);
        page.Find("#sim-email").Change(email);
        page.Find("#sim-pay").Click();

        page.WaitForAssertion(() =>
        {
            switch (bad)
            {
                case "number": Assert.True(InError(page.Find("#sim-card-number"))); break;
                case "expiry": Assert.NotEmpty(page.FindAll("#sim-expiry-error")); break;
                case "security": Assert.NotEmpty(page.FindAll("#sim-security-error")); break;
                case "name": Assert.True(InError(page.Find("#sim-name"))); break;
                default: Assert.True(InError(page.Find("#sim-email"))); break;
            }
        }, Wait);
        Assert.NotEmpty(page.FindAll("#sim-card-step"));
        Assert.Empty(page.FindAll("#sim-code"));
        Assert.Equal(before, _requests.Count); // nothing was sent
    }

    [Fact]
    public async Task The_email_is_optional_and_unticking_it_hides_the_field()
    {
        var a = await ArrangeAsync();
        var page = OpenStep1(a);
        FillCard(page, email: null); // the e-mail is left empty

        page.Find("#sim-pay").Click();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#sim-code")), Wait); // empty e-mail: accepted

        var second = OpenStep1(a);
        second.Find("#sim-email-check").Change(false);
        // The box re-renders the page: wait for it (the assertion used to run at once and failed under load).
        second.WaitForAssertion(() => Assert.Empty(second.FindAll("#sim-email")), Wait);
        FillCard(second, email: null);
        second.Find("#sim-pay").Click();
        second.WaitForAssertion(() => Assert.NotEmpty(second.FindAll("#sim-code")), Wait);
    }

    [Fact]
    public async Task Step_2_keeps_the_panel_logo_title_and_countdown_with_a_single_code_field()
    {
        var a = await ArrangeAsync();

        var page = OpenStep2(a);

        Assert.Equal("Parkiny", page.Find("#sim-logo .brand-name").TextContent.Trim());
        Assert.Equal(T("Payments_SimOrderNumber"), page.Find("#sim-heading").TextContent.Trim());
        Assert.NotEmpty(page.FindAll("#sim-reference"));
        Assert.Matches(@"^1[45] min\. \d{2} sec\.$", page.Find("#sim-session strong").TextContent.Trim());
        Assert.Equal(T("Payments_SimCodeText"), page.Find("#sim-code-text").TextContent.Trim());
        Assert.Single(page.FindAll("#sim-code-step input"));
        Assert.Empty(page.FindAll("#sim-card-number"));
        Assert.Empty(page.FindAll("#sim-month"));
        Assert.Empty(page.FindAll("#sim-security"));
        Assert.Empty(page.FindAll("#sim-name"));
        Assert.Empty(page.FindAll("#sim-email"));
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
    public async Task No_card_value_security_code_email_or_code_ever_reaches_the_server()
    {
        var a = await ArrangeAsync();
        var page = OpenStep2(a);
        page.Find("#sim-code").Change("4321");
        page.Find("#sim-confirm").Click();
        page.WaitForAssertion(() => Assert.Contains("/api/payments/return", Uri), Wait);

        var sent = string.Join('\n', _requests) + "\n" + Uri;
        sent = sent.Replace(a.PaymentId.ToString(), "").Replace(a.OrderId, "").Replace(a.BookingId.ToString(), "");

        foreach (var secret in new[]
                 {
                     FakeNumber, FakeNumber.Replace(" ", ""), "1234", "5678", "9012", "3456", FakeYear, FakeSecurity, FakeName, "Testeur",
                     FakeEmail, "example.test", "4321",
                 })
        {
            Assert.DoesNotContain(secret, sent);
        }

        // The only request that carries a choice is the outcome, a bare boolean.
        var post = Assert.Single(_requests, r => r.StartsWith("POST", StringComparison.Ordinal));
        Assert.EndsWith("{\"decline\":true}", post);
    }
}
