extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using BookingDetail = client::Parkiny.Client.Modules.Bookings.Pages.BookingDetail;
using BookingsApi = client::Parkiny.Client.Modules.Bookings.BookingsApi;
using MyBookingsPage = client::Parkiny.Client.Modules.Bookings.Pages.MyBookingsPage;
using ParkingBooking = client::Parkiny.Client.Modules.Bookings.Pages.ParkingBooking;
using ReviewsApi = client::Parkiny.Client.Modules.Reviews.ReviewsApi;
using Search = client::Parkiny.Client.Modules.Bookings.Pages.Search;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Bookings;

/// <summary>
/// M2's Driver pages rendered with bUnit against the real API at a fixed "now" (Monday 14 December
/// 2026, 12:00 in Tunis): the search form (end date on the next day, end = start refused, « Complet »
/// last, FR / EN), the booking page (PMR permit box, « Choisir pour moi » and « Place PMR », a space just
/// taken, no vehicle) and « Mes réservations » (groups, the cancel dialog, no cancel once started).
/// 004 T031–T043.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookingPagesTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public BookingPagesTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    /// <summary>builder-canvas.js stand-in (the booking page shows the M1 read-only canvas).</summary>
    private sealed class CanvasModule : IJSInProcessObjectReference
    {
        public TValue Invoke<TValue>(string identifier, params object?[]? args) =>
            identifier is "size" or "view" or "toCanvas" && typeof(TValue) == typeof(double[])
                ? (TValue)(object)(identifier == "size" ? new double[] { 980, 580 } : new double[] { 0, 0, 980, 580 })
                : default!;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(Invoke<TValue>(identifier, args));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(Invoke<TValue>(identifier, args));

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private string T(string key, params object[] args) => string.Format(T(key), args);

    private NavigationManager Nav => _ui.Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<MudDialogProvider> SetUp(Guid userId)
    {
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.JSInterop.Setup<IJSInProcessObjectReference>("import", "./js/builder-canvas.js").SetResult(new CanvasModule());
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(_api.CreateUserClient(userId));
        _ui.Services.AddScoped<BookingsApi>();
        _ui.Services.AddScoped<ReviewsApi>(); // 006: « Mes réservations » reads the booking states, the booking page hosts the reviews
        _ui.Services.AddSingleton<TimeProvider>(_api.Clock);
        _ui.Render<MudPopoverProvider>();
        return _ui.Render<MudDialogProvider>();
    }

    private static string SlotUrl => SlotQuery(Tomorrow);

    // ---- US1: search ----

    [Fact]
    public async Task An_end_time_before_the_start_moves_the_end_date_to_the_next_day_and_an_equal_end_is_refused()
    {
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        SetUp(driver.Id);
        var page = _ui.Render<Search>();

        page.Find("#slot-start-date").Change("2026-12-18");
        page.Find("#slot-start").Change("23:00");
        page.Find("#slot-end").Change("01:30");

        Assert.Equal("2026-12-19", page.Find("#slot-end-date").GetAttribute("value"));
        Assert.Equal(T("Search_EndsNextDay"), page.Find("#slot-next-day").TextContent.Trim());

        page.Find("#slot-end").Change("23:00"); // the same time as the start: same day, so refused
        Assert.Equal("2026-12-18", page.Find("#slot-end-date").GetAttribute("value"));
        await page.Find(".search-form form").SubmitAsync();

        Assert.Equal(T("Search_EndAfterStart"), page.Find("#search-error").TextContent.Trim());
        Assert.Empty(page.FindAll(".result-card"));
    }

    [Fact]
    public async Task Results_are_sorted_by_distance_with_full_parkings_last()
    {
        var owner = await _api.SeedOwnerAsync();
        var (lat, lng) = (LacLatitude + 0.9, LacLongitude + 0.9); // a place of its own, away from other tests' parkings
        await _api.SeedBookingParkingAsync(owner, name: "Near but full", latitude: lat, longitude: lng,
            spaces: [new("B01", OutOfService: true)]);
        await _api.SeedBookingParkingAsync(owner, name: "Far", latitude: lat + (3 * OneKmLatitude), longitude: lng);
        await _api.SeedBookingParkingAsync(owner, name: "Near", latitude: lat + (1 * OneKmLatitude), longitude: lng);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        SetUp(driver.Id);
        Nav.NavigateTo($"/search?{SlotUrl}&lat={lat.ToString(CultureInfo.InvariantCulture)}&lng={lng.ToString(CultureInfo.InvariantCulture)}&radiusKm=5");

        var page = _ui.Render<Search>();

        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".result-card").Count), Wait);
        Assert.Equal(["Near", "Far", "Near but full"], page.FindAll(".result-name").Select(n => n.TextContent.Trim()));
        var full = page.FindAll(".result-card")[2];
        Assert.Equal(T("Search_Full"), full.QuerySelector(".badge-full")!.TextContent.Trim());
        Assert.Null(full.QuerySelector("a")); // can't be booked
        Assert.Equal(T("Search_FreeSpaces", 9), page.FindAll(".result-card")[0].QuerySelector(".badge-free")!.TextContent.Trim());
    }

    [Theory]
    [InlineData("fr-FR", "Trouver une place", "Prix : fixé par M3")]
    [InlineData("en", "Find a space", "Price: set by M3")]
    public void The_search_page_is_in_French_and_English(string culture, string heading, string price)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            SetUp(Guid.NewGuid());
            var page = _ui.Render<Search>();
            Assert.Equal(heading, page.Find("h1").TextContent.Trim());
            Assert.Equal(price, T("Booking_PriceNote"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    // ---- P-0201: search layout, Cards / Grid toggle ----

    [Fact]
    public void The_assistant_is_a_slim_bar_collapsed_by_default_and_opens_on_demand()
    {
        SetUp(Guid.NewGuid());
        var page = _ui.Render<Search>();

        Assert.NotNull(page.Find("#assist-body").GetAttribute("hidden"));
        Assert.Equal("false", page.Find("#assist-toggle").GetAttribute("aria-expanded"));
        Assert.NotNull(page.Find("#assist-sentence")); // the box keeps all its elements in the page

        page.Find("#assist-toggle").Click();

        Assert.Null(page.Find("#assist-body").GetAttribute("hidden"));
        Assert.Equal("true", page.Find("#assist-toggle").GetAttribute("aria-expanded"));
    }

    private async Task<IRenderedComponent<Search>> OpenSearchWithResultsAsync(double latOffset, string? storedView = null)
    {
        var owner = await _api.SeedOwnerAsync();
        var (lat, lng) = (LacLatitude + latOffset, LacLongitude + latOffset);
        await _api.SeedBookingParkingAsync(owner, name: "Lake A", latitude: lat, longitude: lng);
        await _api.SeedBookingParkingAsync(owner, name: "Lake B", latitude: lat + OneKmLatitude, longitude: lng);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        SetUp(driver.Id);
        if (storedView is not null)
        {
            _ui.JSInterop.Setup<string?>("localStorage.getItem", "parkiny.view.search").SetResult(storedView);
        }

        Nav.NavigateTo($"/search?{SlotUrl}&lat={lat.ToString(CultureInfo.InvariantCulture)}&lng={lng.ToString(CultureInfo.InvariantCulture)}&radiusKm=5");
        return _ui.Render<Search>();
    }

    [Fact]
    public async Task The_filter_bar_folds_into_a_summary_after_a_search_and_Edit_opens_it_again()
    {
        var page = await OpenSearchWithResultsAsync(1.3);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".result-card")), Wait);
        Assert.Contains("filter-bar", page.Find(".search-form").ClassList);
        Assert.Contains("folded", page.Find(".search-form").ClassList);
        Assert.NotNull(page.Find(".filter-form").GetAttribute("hidden"));
        var summary = page.Find("#filter-summary .filter-summary-text").TextContent;
        Assert.Contains(T("Search_RadiusOption", 5), summary);
        Assert.Contains(T("Search_VehicleAny"), summary);

        page.Find("#filter-edit").Click();

        page.WaitForAssertion(() => Assert.Null(page.Find(".filter-form").GetAttribute("hidden")), Wait);
        Assert.Empty(page.FindAll("#filter-summary"));
    }

    [Fact]
    public async Task The_filter_bar_is_open_without_search_parameters()
    {
        SetUp((await _api.SeedDriverAsync(plates: ["111TU1"])).Id);
        var page = _ui.Render<Search>();

        Assert.Null(page.Find(".filter-form").GetAttribute("hidden"));
        Assert.Empty(page.FindAll("#filter-summary"));
        Assert.Contains("no-results", page.Find(".search-main").ClassList); // the map alone until there are results
    }

    [Fact]
    public async Task The_map_can_be_collapsed_and_the_list_takes_the_full_width()
    {
        var page = await OpenSearchWithResultsAsync(1.6);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".result-card")), Wait);
        Assert.Null(page.Find("#search-map-col").GetAttribute("hidden"));
        Assert.Equal("true", page.Find("#map-toggle").GetAttribute("aria-pressed"));

        page.Find("#map-toggle").Click();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("#search-map-col").GetAttribute("hidden")), Wait);
        Assert.Contains("map-off", page.Find(".search-main").ClassList);
        Assert.Equal("false", page.Find("#map-toggle").GetAttribute("aria-pressed"));
        Assert.Contains(T("Search_MapShow"), page.Find("#map-toggle").TextContent);
    }

    [Fact]
    public async Task Search_results_show_cards_by_default_and_a_grid_with_the_right_columns_when_chosen()
    {
        var page = await OpenSearchWithResultsAsync(1.9);
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".result-card").Count), Wait);
        Assert.Empty(page.FindAll("#result-grid"));
        Assert.Equal("true", page.Find(".view-cards").GetAttribute("aria-pressed"));

        page.Find(".view-grid").Click();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("#result-grid")), Wait);
        Assert.Empty(page.FindAll(".result-card"));
        Assert.Equal(
            [T("Grid_Parking"), T("Grid_ReasonAddress"), T("Grid_Rating"), T("Grid_Price"), T("Grid_Hours"), T("Grid_Actions")],
            page.FindAll("#result-grid thead th").Select(h => h.TextContent.Trim()));
        Assert.Equal(["Lake A", "Lake B"], page.FindAll("#result-grid tbody .result-name").Select(n => n.TextContent.Trim()));
        Assert.Equal("true", page.Find(".view-grid").GetAttribute("aria-pressed"));
        _ui.JSInterop.VerifyInvoke("localStorage.setItem");
    }

    [Fact]
    public async Task The_remembered_view_is_applied_when_the_page_opens()
    {
        var page = await OpenSearchWithResultsAsync(2.2, storedView: "grid");

        page.WaitForAssertion(() => Assert.NotNull(page.Find("#result-grid")), Wait);
        Assert.Empty(page.FindAll(".result-card"));
        Assert.Equal(2, page.FindAll("#result-grid tbody tr").Count);
        Assert.NotEmpty(page.FindAll("#result-grid tbody a")); // « Voir les places » stays a link
    }

    [Fact]
    public async Task My_bookings_has_one_Cards_Grid_toggle_in_the_filter_bar_and_the_grid_has_the_booking_columns()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1", "222TU2"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 11));
        await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(-1, 10), Utc(-1, 11), BookingState.Cancelled);
        SetUp(driver.Id);
        _ui.JSInterop.Setup<string?>("localStorage.getItem", "parkiny.view.bookings-group-past").SetResult("grid");

        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("section.booking-list .bookings-grid")), Wait);
        Assert.Single(page.FindAll(".view-toggle")); // P-0207: one for the page, in the filter bar (no group headings any more)
        Assert.NotNull(page.Find(".filter-bar .view-toggle"));
        Assert.Empty(page.FindAll(".booking-list h2")); // no group heading
        Assert.Equal(
            [T("Grid_Parking"), T("Grid_When"), T("Grid_Space"), T("Grid_Status"), T("Grid_Payment"), T("Grid_Price"), T("Grid_Actions")],
            page.FindAll("section.booking-list thead th").Select(h => h.TextContent.Trim().TrimEnd('↕', '↑', '↓').Trim())); // P-0203: sortable headers end with an arrow
        Assert.Equal(2, page.FindAll("section.booking-list tbody tr").Count); // upcoming and past in the same table
        var row = page.FindAll("section.booking-list tbody tr").Single(r => r.QuerySelector(".badge")!.TextContent.Trim() == T("BookingStatus_Cancelled"));
        Assert.NotNull(row.QuerySelector("a")); // « Détails »

        page.Find(".filter-bar .view-cards").Click();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("section.booking-list .booking-item").Count), Wait);
        Assert.Empty(page.FindAll(".bookings-grid"));
    }

    // ---- US2: booking page ----

    private async Task<(TestParking Parking, SeededDriver Driver, IRenderedComponent<ParkingBooking> Page)> OpenParkingAsync(params string[] plates)
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: plates);
        SetUp(driver.Id);
        Nav.NavigateTo($"/search/parkings/{parking.Id}?{SlotUrl}");
        var page = _ui.Render<ParkingBooking>(p => p.Add(b => b.Id, parking.Id));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("h1.page-title")), Wait);
        if (plates.Length > 0)
        {
            // The canvas opens fitted (B5): wait for that render, so events go to the settled page.
            page.WaitForAssertion(() => Assert.NotEqual(T("Builder_Zoom", 100), page.Find(".builder-zoom span").TextContent.Trim()), Wait);
        }

        return (parking, driver, page);
    }

    /// <summary>007 clarification 5: « Place PMR » and the vehicle chosen on the search form open the parking page.</summary>
    [Fact]
    public async Task Pmr_and_vehicle_from_the_search_url_are_preselected()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1", "222TU2"]);
        SetUp(driver.Id);
        Nav.NavigateTo($"/search/parkings/{parking.Id}?{SlotUrl}&pmr=1&vehicleId={driver.VehicleIds[1]}");

        var page = _ui.Render<ParkingBooking>(p => p.Add(b => b.Id, parking.Id));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#booking-vehicle")), Wait);
        Assert.Equal(driver.VehicleIds[1].ToString(), page.Find("#booking-vehicle").GetAttribute("value"));
        Assert.True(page.Find("#pmr-toggle").HasAttribute("checked"));
        Assert.Contains("pmr=1", page.Find("a[href^='/search?']").GetAttribute("href"));
    }

    [Fact]
    public async Task A_PMR_space_can_be_confirmed_only_once_the_permit_box_is_ticked()
    {
        var (parking, _, page) = await OpenParkingAsync("111TU1");

        page.Find("#booking-space").Change(parking.Space("A07").Id.ToString());

        Assert.Contains("A07", page.Find("#summary-space").TextContent);
        Assert.True(page.Find("#booking-confirm").HasAttribute("disabled"));
        Assert.Equal(T("Booking_PmrCard"), page.Find(".pmr-card span").TextContent.Trim());

        page.Find("#pmr-card").Change(true);
        Assert.False(page.Find("#booking-confirm").HasAttribute("disabled"));

        page.Find("#booking-confirm").Click();

        page.WaitForAssertion(() => Assert.Matches(@"/reservations/[0-9a-f-]{36}/payer$", Nav.Uri), Wait);
        await using var db = _api.Sql.CreateBookingsDbContext();
        var saved = await db.Bookings.SingleAsync(b => b.ParkingId == parking.Id);
        Assert.Equal(("A07", true), (saved.SpaceCode, saved.PmrCardConfirmed));
    }

    [Fact]
    public async Task Pick_for_me_picks_a_standard_space_and_the_PMR_toggle_a_PMR_space()
    {
        var (_, _, page) = await OpenParkingAsync("111TU1");

        page.Find("#pick-for-me").Click();
        Assert.StartsWith("A01", page.Find("#summary-space").TextContent.Trim());
        Assert.Empty(page.FindAll("#pmr-card"));

        page.Find("#pmr-toggle").Change(true);
        Assert.StartsWith("A07", page.Find("#summary-space").TextContent.Trim());
        Assert.True(page.Find("#booking-confirm").HasAttribute("disabled")); // the permit box first
    }

    [Fact]
    public async Task A_space_taken_meanwhile_is_reported_and_the_page_reloads_the_spaces()
    {
        var (parking, _, page) = await OpenParkingAsync("111TU1");
        page.Find("#booking-space").Change(parking.Space("A01").Id.ToString());

        var other = await _api.SeedDriverAsync(plates: ["999TU9"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), other, Utc(1, 10), Utc(1, 12)); // someone else, just now

        page.Find("#booking-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal(T("Problem_space_taken"), page.Find("#booking-problem").TextContent.Trim()), Wait);
        page.WaitForAssertion(
            () => Assert.DoesNotContain(page.FindAll("#booking-space option"), o => o.GetAttribute("value") == parking.Space("A01").Id.ToString()),
            Wait);
        Assert.Empty(page.FindAll("#booking-summary"));
    }

    [Fact]
    public async Task A_driver_without_a_vehicle_is_sent_to_the_vehicles_page()
    {
        var (_, _, page) = await OpenParkingAsync();

        page.WaitForAssertion(() => Assert.Equal("/vehicles", page.Find("#booking-no-vehicle a").GetAttribute("href")), Wait);
        Assert.Empty(page.FindAll("#pick-for-me"));
    }

    // ---- 005 US2: prices (T023) ----

    private static string Tnd(int millimes) => Parkiny.Shared.Payments.Money.Format(millimes, CultureInfo.CurrentCulture);

    [Fact]
    public async Task A_search_result_shows_the_price_of_the_slot_and_a_parking_without_rates_says_so()
    {
        var owner = await _api.SeedOwnerAsync();
        var (lat, lng) = (LacLatitude + 1.5, LacLongitude + 1.5); // a place of its own, away from other tests' parkings
        await _api.SeedBookingParkingAsync(owner, name: "Rated", latitude: lat, longitude: lng);
        await _api.SeedBookingParkingAsync(owner, name: "Unrated", latitude: lat + OneKmLatitude, longitude: lng, withRates: false);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        SetUp(driver.Id);
        Nav.NavigateTo($"/search?{SlotUrl}&lat={lat.ToString(CultureInfo.InvariantCulture)}&lng={lng.ToString(CultureInfo.InvariantCulture)}&radiusKm=5");

        var page = _ui.Render<Search>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".result-card").Count), Wait);
        var prices = page.FindAll(".result-card").ToDictionary(c => c.QuerySelector(".result-name")!.TextContent.Trim(), c => c.QuerySelector(".result-price")!.TextContent.Trim());
        Assert.Equal(Tnd(4000), prices["Rated"]); // 2 h at 2,000 TND/h
        Assert.Equal(T("Payments_RatesNotSet"), prices["Unrated"]);
    }

    [Fact]
    public async Task The_summary_shows_the_price_of_the_chosen_space_and_each_type_is_priced()
    {
        var (parking, _, page) = await OpenParkingAsync("111TU1");

        Assert.Equal(3, page.FindAll("#type-prices li").Count); // Standard, PMR, Électrique
        Assert.All(page.FindAll("#type-prices .money"), m => Assert.Equal(Tnd(4000), m.TextContent.Trim()));

        page.Find("#booking-space").Change(parking.Space("A01").Id.ToString());

        Assert.Equal(Tnd(4000), page.Find("#summary-price").TextContent.Trim());
    }

    [Fact]
    public async Task Spaces_of_an_unrated_type_say_rates_not_set_and_can_not_be_chosen()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), withRates: false);
        await _api.SeedRatesAsync(parking, (SpaceType.Standard, 3000));
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        SetUp(driver.Id);
        Nav.NavigateTo($"/search/parkings/{parking.Id}?{SlotUrl}");

        var page = _ui.Render<ParkingBooking>(p => p.Add(b => b.Id, parking.Id));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#type-prices li")), Wait);
        var rows = page.FindAll("#type-prices li").Select(li => li.TextContent).ToList();
        Assert.Single(rows, r => r.Contains(Tnd(6000)));
        Assert.Equal(2, rows.Count(r => r.Contains(T("Payments_RatesNotSet"))));
        var options = page.FindAll("#booking-space option").Select(o => o.GetAttribute("value")).ToList();
        Assert.DoesNotContain(parking.Space("A07").Id.ToString(), options); // PMR
        Assert.DoesNotContain(parking.Space("A09").Id.ToString(), options); // electric
        Assert.Contains(parking.Space("A01").Id.ToString(), options);
    }

    [Fact]
    public async Task My_bookings_and_the_detail_show_the_price_fixed_when_the_booking_was_made()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1", "222TU2"]);
        var priced = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 11, 45));
        var amount = await _api.SeedChargeAsync(parking, priced, 3000); // a rate since changed: the booking keeps 5,250
        await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(2, 10), Utc(2, 11), vehicle: 1); // made before prices: none
        SetUp(driver.Id);

        var list = _ui.Render<MyBookingsPage>();
        list.WaitForAssertion(() => Assert.Equal(2, list.FindAll(".booking-item").Count), Wait);
        Assert.Equal(5250, amount);
        Assert.Equal([Tnd(5250)], list.FindAll(".booking-price").Select(p => p.TextContent.Trim()));

        var detail = _ui.Render<BookingDetail>(p => p.Add(b => b.Id, priced.Id));
        detail.WaitForAssertion(() => Assert.NotEmpty(detail.FindAll(".booking-price")), Wait);
        Assert.Equal(Tnd(5250), detail.Find(".booking-price").TextContent.Trim());
    }

    // ---- US3: Mes réservations ----

    [Fact]
    public async Task Bookings_are_shown_in_one_list_newest_first_with_their_status_badge()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1", "222TU2"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 11));
        await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(0, 11), Utc(0, 13), vehicle: 1);
        await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(-1, 10), Utc(-1, 11), BookingState.Cancelled);
        SetUp(driver.Id);

        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".booking-item").Count), Wait);
        Assert.Empty(page.FindAll(".booking-list h2")); // P-0207: no group headings, counts or "None." lines
        Assert.Equal(3, page.FindAll(".booking-list > ul > li.booking-item").Count);
        var items = page.FindAll(".booking-list .booking-item");
        Assert.Equal(1, items.Count(i => i.QuerySelector(".badge")!.TextContent.Trim() == T("BookingStatus_Cancelled")));
        // default sort: date and time, newest first (the upcoming booking, then the current one, then the past one)
        Assert.Equal(T("BookingStatus_Cancelled"), items[^1].QuerySelector(".badge")!.TextContent.Trim());
    }

    [Fact]
    public async Task With_no_booking_the_page_links_to_search()
    {
        var driver = await _api.SeedDriverAsync(plates: ["333TU3"]);
        SetUp(driver.Id);

        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.Equal("/search", page.Find("#my-bookings-empty a").GetAttribute("href")), Wait);
        Assert.Equal(T("MyBookings_Empty"), page.Find("#my-bookings-empty p").TextContent.Trim());
    }

    [Fact]
    public async Task An_upcoming_booking_is_cancelled_after_the_named_dialog_and_a_current_one_has_no_cancel()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1", "222TU2"]);
        var upcoming = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 11));
        var current = await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(0, 11), Utc(0, 13), vehicle: 1);
        var dialogs = SetUp(driver.Id);

        var started = _ui.Render<BookingDetail>(p => p.Add(b => b.Id, current.Id));
        started.WaitForAssertion(() => Assert.NotEmpty(started.FindAll("#booking-qr")), Wait);
        Assert.Empty(started.FindAll("#booking-cancel"));

        var page = _ui.Render<BookingDetail>(p => p.Add(b => b.Id, upcoming.Id));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#booking-cancel")), Wait);
        Assert.NotNull(page.Find("#booking-qr .qr-image svg")); // inline, no <img> request (P-0101)
        Assert.Empty(page.FindAll("#booking-qr img"));

        page.Find("#booking-cancel").Click();

        dialogs.WaitForAssertion(() => Assert.NotEmpty(dialogs.FindAll(".confirm-dialog")), Wait);
        Assert.Equal(T("BookingDetail_CancelTitle", "A01"), dialogs.Find(".confirm-dialog-title").TextContent.Trim());
        Assert.Equal("A01", dialogs.Find(".mud-dialog strong").TextContent.Trim());
        Assert.Contains(dialogs.FindAll("button"), b => b.TextContent.Trim() == T("BookingDetail_CancelBack"));

        dialogs.FindAll("button").First(b => b.TextContent.Trim() == T("BookingDetail_Cancel")).Click();

        page.WaitForAssertion(() => Assert.Equal(T("BookingDetail_Cancelled"), page.Find("#booking-status").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("#booking-cancel"));
        await using var db = _api.Sql.CreateBookingsDbContext();
        Assert.Equal(BookingState.Cancelled, (await db.Bookings.SingleAsync(b => b.Id == upcoming.Id)).Status);
    }
}
