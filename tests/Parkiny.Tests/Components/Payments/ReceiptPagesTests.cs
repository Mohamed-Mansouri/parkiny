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
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using MyPayments = client::Parkiny.Client.Modules.Payments.Pages.MyPayments;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using Receipt = client::Parkiny.Client.Modules.Payments.Pages.Receipt;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Payments;

/// <summary>
/// 005 US4 pages rendered with bUnit against the real API (T042): the receipt shows its fields and its refund line,
/// everything around it carries the <c>no-print</c> class the print rules hide, and « Mes paiements » shows each
/// state with a receipt link only for a successful payment.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReceiptPagesTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public ReceiptPagesTests(SqlServerFixture sql)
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

    /// <summary>A Driver with a paid booking (and optionally a declined and an unsettled attempt on two others).</summary>
    private async Task<(Guid Paid, Guid Declined, Guid Started)> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Parking Reçu");
        var driver = await _api.SeedDriverAsync("Salma", plates: ["111TU1", "222TU2", "333TU3"]);
        var client = _api.CreateUserClient(driver.Id);

        async Task<Guid> BookAsync(string space, int vehicle, int hour) => (await (await client.PostAsJsonAsync("/api/bookings",
            Request(parking.Id, parking.Space(space).Id, driver.VehicleIds[vehicle], ("2026-12-15", $"{hour:00}:00", "2026-12-15", $"{hour + 2:00}:00"))))
            .Content.ReadFromJsonAsync<BookingDto>())!.Id;

        var paid = await client.PayAsync(await BookAsync("A01", 0, 10));
        _api.Clock.Advance(TimeSpan.FromMinutes(1));
        var declined = await client.PayAsync(await BookAsync("A02", 1, 10), decline: true);
        _api.Clock.Advance(TimeSpan.FromMinutes(1));
        var started = (await (await client.PostAsJsonAsync($"/api/payments/bookings/{await BookAsync("A03", 2, 10)}/start", new StartPaymentRequest("fr")))
            .Content.ReadFromJsonAsync<StartPaymentResponse>())!.PaymentId;

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(client);
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudBlazor.MudPopoverProvider>();
        return (paid, declined, started);
    }

    [Fact]
    public async Task The_receipt_shows_its_fields_and_only_the_receipt_is_printable()
    {
        var (paid, _, _) = await ArrangeAsync();

        var page = _ui.Render<Receipt>(p => p.Add(x => x.Id, paid));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#receipt")), Wait);
        Assert.Matches("^PK-[A-Z2-7]{9}$", page.Find("#receipt-reference").TextContent);
        Assert.Contains("Parking Reçu", page.Find("#receipt-parking").TextContent);
        Assert.Contains("Rue du Lac Léman", page.Find("#receipt-parking").TextContent);
        Assert.Contains("A01", page.Find("#receipt-space").TextContent);
        Assert.Contains("10:00", page.Find("#receipt-slot").TextContent);
        Assert.Equal("111TU1", page.Find("#receipt-plate").TextContent);
        Assert.Contains(Money.Format(4000, CultureInfo.CurrentCulture), page.Find("#receipt-amount").TextContent);
        Assert.Empty(page.FindAll("#receipt-refund"));

        // Everything that is not the receipt is hidden when printing; the receipt itself never is.
        Assert.DoesNotContain("no-print", page.Find("#receipt").ClassName ?? "");
        Assert.Contains("no-print", page.Find(".back-link").ClassName);
        Assert.Contains("no-print", page.Find("#receipt-print").ClosestOrSelfClass());
    }

    [Theory]
    [InlineData(RefundState.Requested, "Payments_RefundInProgress")]
    [InlineData(RefundState.Refunded, "Payments_Refunded")]
    public async Task A_refund_shows_as_a_line_of_the_receipt(RefundState state, string key)
    {
        var (paid, _, _) = await ArrangeAsync();
        await using (var db = _api.Sql.CreatePaymentsDbContext())
        {
            await db.Payments.Where(p => p.Id == paid).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.RefundState, state)
                .SetProperty(p => p.RefundReason, RefundReason.Driver)
                .SetProperty(p => p.RefundedAt, state == RefundState.Refunded ? Now : (DateTimeOffset?)null));
        }

        var page = _ui.Render<Receipt>(p => p.Add(x => x.Id, paid));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#receipt-refund")), Wait);
        Assert.Contains(T(key), page.Find("#receipt-refund").TextContent);
    }

    [Fact]
    public async Task Mes_paiements_shows_each_state_and_links_only_successful_payments_to_their_receipt()
    {
        var (paid, declined, started) = await ArrangeAsync();

        var page = _ui.Render<MyPayments>();

        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".payment-item").Count), Wait);
        var rows = page.FindAll(".payment-item");
        Assert.Equal(new[] { started, declined, paid }.Select(i => i.ToString()), rows.Select(r => r.GetAttribute("data-payment")!)); // newest first
        Assert.Contains(T("Payments_State_Started"), rows[0].TextContent);
        Assert.Contains(T("Payments_State_Declined"), rows[1].TextContent);
        Assert.Contains(T("Payments_State_Succeeded"), rows[2].TextContent);
        Assert.Empty(rows[0].QuerySelectorAll("a"));
        Assert.Empty(rows[1].QuerySelectorAll("a"));
        Assert.Equal($"/paiements/{paid}/recu", rows[2].QuerySelector("a")!.GetAttribute("href"));
    }
}

internal static class ReceiptPageHelpers
{
    /// <summary>The element's own class list plus those of its ancestors.</summary>
    public static string ClosestOrSelfClass(this AngleSharp.Dom.IElement element)
    {
        var classes = new List<string>();
        for (var e = element; e is not null; e = e.ParentElement)
        {
            classes.Add(e.ClassName ?? "");
        }

        return string.Join(' ', classes);
    }
}
