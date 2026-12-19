extern alias client;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor.Services;
using Parkiny.Shared.Bookings;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using BookingsApi = client::Parkiny.Client.Modules.Bookings.BookingsApi;
using MyBookingsPage = client::Parkiny.Client.Modules.Bookings.Pages.MyBookingsPage;
using ReviewsApi = client::Parkiny.Client.Modules.Reviews.ReviewsApi;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Bookings;

/// <summary>
/// P-0203: the filter toolbar of « Mes réservations » (ListFilterBar): text, status, payment, period, parking,
/// combinations, clear, chips, the URL, the count, the empty message, the sort by a column header and « Show more ».
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ListFilterTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public ListFilterTests(SqlServerFixture sql)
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

    private string Count(int shown, int total) => string.Format(T("Filter_Count"), shown, total);

    private NavigationManager Nav => _ui.Services.GetRequiredService<NavigationManager>();

    private void SetUp(Guid userId)
    {
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(_api.CreateUserClient(userId));
        _ui.Services.AddScoped<BookingsApi>();
        _ui.Services.AddScoped<ReviewsApi>();
        _ui.Services.AddSingleton<TimeProvider>(_api.Clock);
        _ui.Render<MudBlazor.MudPopoverProvider>();
        _ui.Render<MudBlazor.MudDialogProvider>();
    }

    /// <summary>Alpha: upcoming (+1 day) and cancelled (-1); Beta: upcoming (+2) and cancelled (-3). Four bookings.</summary>
    private async Task<(TestParking Alpha, TestParking Beta, SeededDriver Driver)> SeedAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var alpha = await _api.SeedBookingParkingAsync(owner, name: "Alpha Lac");
        var beta = await _api.SeedBookingParkingAsync(owner, name: "Béta Centre", latitude: LacLatitude + 0.5);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        await _api.SeedBookingAsync(alpha, alpha.Space("A01"), driver, Utc(1, 10), Utc(1, 11));
        await _api.SeedBookingAsync(beta, beta.Space("A02"), driver, Utc(2, 10), Utc(2, 11));
        await _api.SeedBookingAsync(alpha, alpha.Space("A03"), driver, Utc(-1, 10), Utc(-1, 11), BookingState.Cancelled);
        await _api.SeedBookingAsync(beta, beta.Space("A04"), driver, Utc(-3, 10), Utc(-3, 11), BookingState.Cancelled);
        SetUp(driver.Id);
        return (alpha, beta, driver);
    }

    private IRenderedComponent<MyBookingsPage> Open()
    {
        var page = _ui.Render<MyBookingsPage>();
        page.WaitForAssertion(() => Assert.Equal(Count(4, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        return page;
    }

    private static int Items(IRenderedComponent<MyBookingsPage> page) => page.FindAll(".booking-item").Count;

    [Fact]
    public async Task Text_filters_by_parking_space_and_plate_ignoring_case_and_accents()
    {
        await SeedAsync();
        var page = Open();

        page.Find(".filter-text-input").Input("beta");
        page.WaitForAssertion(() => Assert.Equal(Count(2, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.Equal(2, Items(page));

        page.Find(".filter-text-input").Input("a03");
        page.WaitForAssertion(() => Assert.Equal(Count(1, 4), page.Find(".filter-count").TextContent.Trim()), Wait);

        page.Find(".filter-text-input").Input("123tu45");
        page.WaitForAssertion(() => Assert.Equal(Count(4, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task Status_filter_keeps_the_chosen_statuses_and_no_match_says_so()
    {
        await SeedAsync();
        var page = Open();

        page.Find("[data-filter=status] input[value=Cancelled]").Change(true);

        page.WaitForAssertion(() => Assert.Equal(Count(2, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.Equal(2, page.FindAll("section.booking-list .booking-item").Count);
        Assert.Empty(page.FindAll(".group-no-match"));
        Assert.Single(page.FindAll(".filter-chip[data-chip=status]"));

        page.Find("[data-filter=status] input[value=Cancelled]").Change(false);
        page.Find("[data-filter=status] input[value=Current]").Change(true);

        page.WaitForAssertion(() => Assert.Equal(Count(0, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.Equal(T("Filter_NoMatch"), page.Find("section.booking-list .group-no-match").TextContent.Trim());
        Assert.Empty(page.FindAll(".booking-list h2")); // one list: no group headings
    }

    [Fact]
    public async Task Payment_filter_not_paid_keeps_the_bookings_without_payment()
    {
        await SeedAsync();
        var page = Open();

        page.Find("[data-filter=pay] input[value=Paid]").Change(true);
        page.WaitForAssertion(() => Assert.Equal(Count(0, 4), page.Find(".filter-count").TextContent.Trim()), Wait);

        page.Find("[data-filter=pay] input[value=None]").Change(true);
        page.WaitForAssertion(() => Assert.Equal(Count(4, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task Period_filters_on_the_start_date()
    {
        await SeedAsync();
        var page = Open();
        var day = Utc(1, 12).ToString("yyyy-MM-dd");

        page.Find(".filter-from").Change(day);
        page.WaitForAssertion(() => Assert.Equal(Count(2, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        page.Find(".filter-to").Change(day);

        page.WaitForAssertion(() => Assert.Equal(Count(1, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task Parking_select_and_a_combination_narrow_the_list_and_clear_all_restores_it()
    {
        var (alpha, _, _) = await SeedAsync();
        var page = Open();
        Assert.True(page.Find(".filter-clear").HasAttribute("disabled"));

        page.Find("[data-filter=parking] select").Change(alpha.Id.ToString());
        page.WaitForAssertion(() => Assert.Equal(Count(2, 4), page.Find(".filter-count").TextContent.Trim()), Wait);

        page.Find("[data-filter=status] input[value=Cancelled]").Change(true);
        page.WaitForAssertion(() => Assert.Equal(Count(1, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.False(page.Find(".filter-clear").HasAttribute("disabled"));

        page.Find(".filter-clear").Click();

        page.WaitForAssertion(() => Assert.Equal(Count(4, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll(".filter-chip"));
    }

    [Fact]
    public async Task A_chip_removes_its_filter_only()
    {
        await SeedAsync();
        var page = Open();
        page.Find(".filter-text-input").Input("beta");
        page.Find("[data-filter=status] input[value=Cancelled]").Change(true);
        page.WaitForAssertion(() => Assert.Equal(Count(1, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.Equal(2, page.FindAll(".filter-chip").Count);

        page.Find(".filter-chip[data-chip=status]").Click();

        page.WaitForAssertion(() => Assert.Equal(Count(2, 4), page.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.Single(page.FindAll(".filter-chip"));
    }

    [Fact]
    public async Task Filters_are_written_to_the_url_and_restored_from_it_and_invalid_values_are_ignored()
    {
        await SeedAsync();
        var page = Open();
        page.Find("[data-filter=status] input[value=Cancelled]").Change(true);
        page.WaitForAssertion(() => Assert.Contains("status=Cancelled", Nav.Uri), Wait);

        Nav.NavigateTo("/bookings?q=b%C3%A9ta&status=Cancelled,Nope&from=not-a-date&sort=bogus&parking=" + Guid.Empty);
        var restored = _ui.Render<MyBookingsPage>();

        restored.WaitForAssertion(() => Assert.Equal(Count(1, 4), restored.Find(".filter-count").TextContent.Trim()), Wait);
        Assert.Equal("béta", restored.Find(".filter-text-input").GetAttribute("value"));
        Assert.True(restored.Find("[data-filter=status] input[value=Cancelled]").HasAttribute("checked"));
    }

    [Fact]
    public async Task A_column_header_sorts_the_grid_and_sets_aria_sort()
    {
        await SeedAsync();
        _ui.JSInterop.Setup<string?>("localStorage.getItem", "parkiny.view.bookings-group-past").SetResult("grid");
        var page = Open();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("section.booking-list .bookings-grid")), Wait);
        string First() => page.Find("section.booking-list tbody .result-name").TextContent.Trim();
        Assert.Equal("Béta Centre", First()); // default: date and time, newest first (Béta's upcoming booking is the latest)
        Assert.Equal("date", page.Find("th.sortable[aria-sort=descending] .sort-btn").GetAttribute("data-sort")); // the date header shows the default sort

        page.Find("section.booking-list [data-sort=parking]").Click();
        page.WaitForAssertion(() => Assert.Equal("ascending", page.Find("section.booking-list th.sortable[aria-sort=ascending]").GetAttribute("aria-sort")), Wait);
        Assert.Equal("Alpha Lac", First());

        page.Find("section.booking-list [data-sort=parking]").Click();
        page.WaitForAssertion(() => Assert.Equal("Béta Centre", First()), Wait);
        Assert.NotNull(page.Find("section.booking-list th[aria-sort=descending]"));
    }

    [Fact]
    public async Task The_one_list_with_more_than_25_rows_shows_25_and_a_show_more_button()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Many");
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        for (var i = 2; i < 28; i++)
        {
            await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(-i, 10), Utc(-i, 11), BookingState.Cancelled);
        }

        SetUp(driver.Id);
        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.Equal(25, Items(page)), Wait);
        page.Find(".show-more-btn").Click();
        page.WaitForAssertion(() => Assert.Equal(26, Items(page)), Wait);
        Assert.Empty(page.FindAll(".show-more-btn"));
    }
}
