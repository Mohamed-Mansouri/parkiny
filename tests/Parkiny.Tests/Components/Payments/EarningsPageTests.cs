extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Earnings = client::Parkiny.Client.Modules.Payments.Pages.Earnings;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Payments;

/// <summary>
/// 005 US6 « Revenus » rendered with bUnit against the real API (T051; FR-035): a table per parking for the current
/// month with paid, refunded, net and a total, the whole-year view per month, the parking filter, and the empty
/// state. The payments are stored "now", so the page's default period (this month, Tunisia time) shows them.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EarningsPageTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public EarningsPageTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private void Wire(Guid ownerId)
    {
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(_api.CreateUserClient(ownerId));
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudBlazor.MudPopoverProvider>();
    }

    private async Task PaidAsync(TestParking parking, int millimes, bool refunded = false)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = _sql.CreatePaymentsDbContext();
        db.Payments.Add(new Payment
        {
            Id = id, Reference = "PK-" + id.ToString("N")[..9].ToUpperInvariant(), BookingId = Guid.NewGuid(), DriverId = Guid.NewGuid(),
            ParkingId = parking.Id, AmountMillimes = millimes, Provider = "Simulator", GatewayOrderId = "SIM-" + id.ToString("N"),
            State = PaymentState.Succeeded, StartedAt = now.AddMinutes(-1), SettledAt = now,
            RefundState = refunded ? RefundState.Refunded : RefundState.None, RefundReason = refunded ? RefundReason.Owner : null,
            RefundRequestedAt = refunded ? now : null, RefundedAt = refunded ? now : null,
        });
        await db.SaveChangesAsync();
    }

    private async Task<(Guid Owner, TestParking Alpha, TestParking Beta)> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var alpha = await _api.SeedBookingParkingAsync(owner, name: "Parking Alpha");
        var beta = await _api.SeedBookingParkingAsync(owner, name: "Parking Beta");
        await PaidAsync(alpha, 3000);
        await PaidAsync(alpha, 2000, refunded: true);
        await PaidAsync(beta, 1500);
        Wire(owner);
        return (owner, alpha, beta);
    }

    private static string Money(int millimes) => Parkiny.Shared.Payments.Money.Format(millimes, CultureInfo.CurrentCulture);

    [Fact]
    public async Task This_month_shows_a_table_per_parking_with_paid_refunded_net_and_total()
    {
        var (_, alpha, beta) = await ArrangeAsync();

        var page = _ui.Render<Earnings>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".earnings-parking").Count), Wait);
        var first = page.Find($".earnings-parking[data-parking='{alpha.Id}']");
        Assert.Equal("Parking Alpha", first.QuerySelector(".earnings-parking-name")!.TextContent);
        var row = Assert.Single(first.QuerySelectorAll(".earnings-row"));
        Assert.Equal(Money(5000), row.QuerySelector(".earnings-paid")!.TextContent.Trim());
        Assert.Equal(Money(2000), row.QuerySelector(".earnings-refunded")!.TextContent.Trim());
        Assert.Equal(Money(3000), row.QuerySelector(".earnings-net")!.TextContent.Trim());
        Assert.Equal(Money(3000), first.QuerySelector(".earnings-total .earnings-net")!.TextContent.Trim());
        var second = page.Find($".earnings-parking[data-parking='{beta.Id}']");
        Assert.Equal(Money(1500), second.QuerySelector(".earnings-total .earnings-net")!.TextContent.Trim());
    }

    [Fact]
    public async Task The_whole_year_shows_months_and_the_parking_filter_keeps_one_table()
    {
        var (_, alpha, _) = await ArrangeAsync();
        var page = _ui.Render<Earnings>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".earnings-parking").Count), Wait);

        page.Find("#earnings-month").Change("0");

        page.WaitForAssertion(() =>
        {
            Assert.Equal(2, page.FindAll(".earnings-parking").Count);
            Assert.All(page.FindAll(".earnings-row"), r => Assert.Equal(7, r.GetAttribute("data-period")!.Length)); // yyyy-MM
            Assert.Contains(T("Payments_EarningsMonthCol"), page.Find(".earnings-table thead").TextContent);
        }, Wait);

        page.Find("#earnings-parking").Change(alpha.Id.ToString());

        page.WaitForAssertion(() =>
        {
            var only = Assert.Single(page.FindAll(".earnings-parking"));
            Assert.Equal(alpha.Id.ToString(), only.GetAttribute("data-parking"));
        }, Wait);
    }

    [Fact]
    public async Task An_owner_without_payments_sees_the_empty_state()
    {
        Wire(await _api.SeedOwnerAsync());

        var page = _ui.Render<Earnings>();

        page.WaitForAssertion(() => Assert.Contains(T("Payments_EarningsEmpty"), page.Find("#earnings-empty").TextContent), Wait);
    }
}
