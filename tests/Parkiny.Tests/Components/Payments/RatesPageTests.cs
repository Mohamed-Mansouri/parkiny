extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using Rates = client::Parkiny.Client.Modules.Payments.Pages.Rates;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Payments;

/// <summary>
/// 005 US1 « Tarifs » rendered with bUnit against the real API (T017): one field per space type present in
/// the parking with its current rate, a message next to a wrong field (nothing sent), and a save that
/// confirms, stores the typed rate and clears an emptied one.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class RatesPageTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private static readonly SpaceSeed[] StandardAndPmr = [new("A01"), new("A02"), new("A03", SpaceType.Pmr)];

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public RatesPageTests(SqlServerFixture sql)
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

    private async Task<(TestParking Parking, IRenderedComponent<Rates> Page)> ArrangeAsync(params (SpaceType Type, int HourlyMillimes)[] rates)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Parking Tarifs", spaces: StandardAndPmr, withRates: false);
        if (rates.Length > 0)
        {
            await _api.SeedRatesAsync(parking, rates);
        }

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(_api.CreateUserClient(owner));
        _ui.Services.AddScoped<PaymentsApi>();
        _ui.Render<MudBlazor.MudPopoverProvider>();
        var page = _ui.Render<Rates>(p => p.Add(r => r.Id, parking.Id));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#rate-standard")), Wait);
        return (parking, page);
    }

    [Fact]
    public async Task Only_the_types_of_the_parking_show_with_their_current_rate()
    {
        var (_, page) = await ArrangeAsync((SpaceType.Standard, 2500), (SpaceType.Electric, 3000));

        Assert.Contains("Parking Tarifs", page.Find("h1").TextContent);
        Assert.Equal(RateRules.ToInput(2500, CultureInfo.CurrentCulture), page.Find("#rate-standard").GetAttribute("value"));
        Assert.True(string.IsNullOrEmpty(page.Find("#rate-pmr").GetAttribute("value")));
        Assert.Empty(page.FindAll("#rate-electric")); // a rate without spaces of that type isn't shown
    }

    [Fact]
    public async Task A_wrong_rate_shows_its_message_next_to_the_field_and_nothing_is_saved()
    {
        var (parking, page) = await ArrangeAsync((SpaceType.Standard, 2500));

        page.Find("#rate-standard").Change("0");
        page.Find("#rate-pmr").Change("1.2345");
        await page.Find("form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Contains(T("Payments_RateOutOfRange"), page.Find("form").TextContent), Wait);
        Assert.Contains(T("Payments_RateTooManyDecimals"), page.Find("form").TextContent);
        Assert.Empty(page.FindAll("#rates-saved"));
        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rate = await db.Rates.SingleAsync(r => r.ParkingId == parking.Id);
        Assert.Equal((SpaceType.Standard, 2500), (rate.SpaceType, rate.HourlyMillimes));
    }

    [Fact]
    public async Task Saving_confirms_stores_the_typed_rate_and_clears_an_emptied_one()
    {
        var (parking, page) = await ArrangeAsync((SpaceType.Standard, 2500));

        page.Find("#rate-standard").Change("");
        page.Find("#rate-pmr").Change("3.75");
        await page.Find("form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Equal(T("Payments_RatesSaved"), page.Find("#rates-saved").TextContent.Trim()), Wait);
        Assert.Equal(RateRules.ToInput(3750, CultureInfo.CurrentCulture), page.Find("#rate-pmr").GetAttribute("value"));
        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rate = await db.Rates.SingleAsync(r => r.ParkingId == parking.Id);
        Assert.Equal((SpaceType.Pmr, 3750), (rate.SpaceType, rate.HourlyMillimes));
    }
}
