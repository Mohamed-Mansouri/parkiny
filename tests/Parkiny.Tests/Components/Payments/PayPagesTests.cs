extern alias client;

using System.Globalization;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using Pay = client::Parkiny.Client.Modules.Payments.Pages.Pay;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using Simulator = client::Parkiny.Client.Modules.Payments.Pages.Simulator;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Payments;

/// <summary>
/// 005 US3 payment pages rendered with bUnit against the real API (T038): the pay page shows the amount and a
/// countdown, offers « Réessayer le paiement » after a refusal and the expiry message once the hold is over; the
/// simulator's page has two buttons and no card field of any kind (FR-024, FR-025).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PayPagesTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public PayPagesTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    /// <summary>A booking made through the API (so it awaits payment) and a UI signed in as its Driver.</summary>
    private async Task<(BookingDto Booking, HttpClient Client)> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Parking Paiement");
        var driver = await _api.SeedDriverAsync("Salma", plates: "111TU1");
        var client = _api.CreateUserClient(driver.Id);
        var created = await client.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));
        var booking = (await created.Content.ReadFromJsonAsync<BookingDto>())!;

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(client);
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudBlazor.MudPopoverProvider>();
        return (booking, client);
    }

    [Fact]
    public async Task The_pay_page_shows_the_amount_and_a_countdown_to_the_deadline()
    {
        var (booking, _) = await ArrangeAsync();

        var page = _ui.Render<Pay>(p => p.Add(x => x.Id, booking.Id));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#pay-amount")), Wait);
        Assert.Contains(Money.Format(4000, CultureInfo.CurrentCulture), page.Find("#pay-amount").TextContent);
        Assert.Contains("Parking Paiement", page.Markup);
        Assert.Matches(@"1[45]:\d\d", page.Find("#pay-countdown").TextContent); // 15:00 on the server's clock, a moment later here
        Assert.Equal(T("Payments_PayNow"), page.Find("#pay-start").TextContent.Trim());
        Assert.Empty(page.FindAll("#pay-declined"));
    }

    [Fact]
    public async Task After_a_refusal_the_page_says_so_and_offers_to_try_again()
    {
        var (booking, client) = await ArrangeAsync();
        await client.PayAsync(booking.Id, decline: true);

        var nav = _ui.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("erreur", "payment_declined")); // the gateway's return redirects like this
        var page = _ui.Render<Pay>(p => p.Add(x => x.Id, booking.Id));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#pay-declined")), Wait);
        Assert.Contains(T("Problem_payment_declined"), page.Find("#pay-declined").TextContent);
        Assert.Equal(T("Payments_PayRetry"), page.Find("#pay-start").TextContent.Trim());
    }

    [Fact]
    public async Task Once_the_hold_is_over_the_page_says_the_booking_expired_and_offers_no_payment()
    {
        var (booking, _) = await ArrangeAsync();
        _api.Clock.Advance(TimeSpan.FromMinutes(16));

        var page = _ui.Render<Pay>(p => p.Add(x => x.Id, booking.Id));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#pay-load-error")), Wait);
        Assert.Contains(T("Problem_hold_expired"), page.Find("#pay-load-error").TextContent);
        Assert.Empty(page.FindAll("#pay-start"));
    }

    [Fact]
    public async Task The_simulator_page_has_two_buttons_the_amount_and_no_card_field()
    {
        var (booking, client) = await ArrangeAsync();
        var start = await client.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"));
        var started = (await start.Content.ReadFromJsonAsync<StartPaymentResponse>())!;
        var orderId = started.RedirectUrl[(started.RedirectUrl.LastIndexOf('/') + 1)..];

        var page = _ui.Render<Simulator>(p => p.Add(x => x.OrderId, orderId));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#sim-pay")), Wait);
        Assert.Equal(T("Payments_SimPay"), page.Find("#sim-pay").TextContent.Trim());
        Assert.Equal(T("Payments_SimDecline"), page.Find("#sim-decline").TextContent.Trim());
        Assert.Contains(Money.Format(4000, CultureInfo.CurrentCulture), page.Find("#sim-amount").TextContent);
        Assert.Empty(page.FindAll("input"));
        Assert.Empty(page.FindAll("textarea"));
    }
}
