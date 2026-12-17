extern alias client;

using System.Globalization;
using System.Net.Http.Json;
using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using FailedRefunds = client::Parkiny.Client.Modules.Payments.Pages.FailedRefunds;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Payments;

/// <summary>
/// 005 US5 « Remboursements en échec » rendered with bUnit against the real API (T048; FR-033a): an empty list says
/// so, a refund still failing after 24 hours shows its reference, Driver, amount, tries and last error code.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FailedRefundsPageTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public FailedRefundsPageTests(SqlServerFixture sql)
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

    private async Task<HttpClient> AdminAsync()
    {
        var client = _api.CreateUserClient(await _api.SeedUserAsync([Role.Administrator]));
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(client);
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudBlazor.MudPopoverProvider>();
        return client;
    }

    [Fact]
    public async Task With_no_failed_refund_the_page_says_so()
    {
        // The database is shared with other tests: refunds they left failing are made recent again.
        await using (var db = _api.Sql.CreatePaymentsDbContext())
        {
            await db.Payments.Where(p => p.RefundState == RefundState.Requested)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.RefundRequestedAt, Now));
        }

        await AdminAsync();

        var page = _ui.Render<FailedRefunds>();

        page.WaitForAssertion(() => Assert.Contains(T("Payments_FailedRefundsEmpty"), page.Find("#failed-refunds-empty").TextContent), Wait);
    }

    [Fact]
    public async Task A_refund_still_failing_after_24_hours_is_listed_with_its_details()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1"]);
        var driverClient = _api.CreateUserClient(driver.Id);
        var booking = (await (await driverClient.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0])))
            .Content.ReadFromJsonAsync<BookingDto>())!;
        var paymentId = await driverClient.PayAsync(booking.Id);
        await using (var db = _api.Sql.CreatePaymentsDbContext())
        {
            await db.Payments.Where(p => p.Id == paymentId).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.RefundState, RefundState.Requested)
                .SetProperty(p => p.RefundReason, RefundReason.Driver)
                .SetProperty(p => p.RefundRequestedAt, Now.AddHours(-25))
                .SetProperty(p => p.RefundTries, 7)
                .SetProperty(p => p.RefundLastError, "gateway_unavailable"));
        }

        await AdminAsync();
        var page = _ui.Render<FailedRefunds>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".failed-refund")), Wait);
        var row = page.Find(".failed-refund");
        Assert.Equal(paymentId.ToString(), row.GetAttribute("data-payment"));
        Assert.Matches("PK-[A-Z2-7]{9}", row.TextContent);
        Assert.Contains("Salma Ben Ali", row.TextContent);
        Assert.Contains(booking.Id.ToString(), row.TextContent);
        Assert.Contains(Money.Format(4000, CultureInfo.CurrentCulture), row.TextContent);
        Assert.Contains(string.Format(T("Payments_FailedRefundsTries"), 7), row.TextContent);
        Assert.Contains("gateway_unavailable", row.TextContent);
    }
}
