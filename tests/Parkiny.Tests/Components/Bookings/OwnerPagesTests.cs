extern alias client;

using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using BookingsApi = client::Parkiny.Client.Modules.Bookings.BookingsApi;
using OwnerDay = client::Parkiny.Client.Modules.Bookings.Pages.OwnerDay;
using Scanner = client::Parkiny.Client.Modules.Bookings.Pages.Scanner;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Bookings;

/// <summary>
/// M2's Owner pages rendered with bUnit against the real API at Monday 12:00 in Tunis: the Scanner
/// (typed code, check-in, too early, bad or unknown code, no camera; 004 T049) and the day view (bookings
/// by parking, check-in, the cancel dialog with its required reason, an empty day; 004 T054).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OwnerPagesTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public OwnerPagesTests(SqlServerFixture sql)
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

    private string T(string key, params object[] args) => string.Format(T(key), args);

    private IRenderedComponent<MudDialogProvider> SetUp(Guid userId)
    {
        _ui.JSInterop.Mode = JSRuntimeMode.Loose; // qr-scan.js gives nothing: no camera here
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(_api.CreateUserClient(userId));
        _ui.Services.AddScoped<BookingsApi>();
        _ui.Services.AddSingleton<TimeProvider>(_api.Clock);
        _ui.Render<MudPopoverProvider>();
        return _ui.Render<MudDialogProvider>();
    }

    private async Task<(TestParking Parking, SeededDriver Driver)> ArrangeAsync(Guid owner, string name = "Parking Lac 1")
    {
        var parking = await _api.SeedBookingParkingAsync(owner, name: name);
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1"]);
        return (parking, driver);
    }

    // ---- US4: Scanner ----

    [Fact]
    public async Task A_typed_code_shows_the_booking_and_checks_it_in()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(owner);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(0, 12, 10), Utc(0, 14), plate: "111TU1");
        SetUp(owner);
        var page = _ui.Render<Scanner>();

        page.Find("#typed-code").Change(CheckInCode.Display(booking.Code).ToLowerInvariant());
        await page.Find("form").SubmitAsync();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#checkin-confirm")), Wait);
        Assert.Contains("111TU1", page.Find("#checkin-card").TextContent);
        Assert.Contains("Salma Ben Ali", page.Find("#checkin-card").TextContent);
        Assert.Empty(page.FindAll("#checkin-state"));

        page.Find("#checkin-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal(T("Scanner_Done"), page.Find("#checkin-done").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("#checkin-confirm"));
        Assert.Contains(T("Owner_CheckedInAt", "12:00"), page.Find("#checkin-card").TextContent);
        await using var db = _api.Sql.CreateBookingsDbContext();
        Assert.Equal(BookingState.CheckedIn, (await db.Bookings.SingleAsync(b => b.Id == booking.Id)).Status);
    }

    [Fact]
    public async Task A_booking_too_early_shows_why_and_no_check_in_button()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(owner);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 12));
        SetUp(owner);
        var page = _ui.Render<Scanner>();

        page.Find("#typed-code").Change(booking.Code);
        await page.Find("form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Equal(T("CheckInState_TooEarly"), page.Find("#checkin-state").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("#checkin-confirm"));
    }

    [Fact]
    public async Task A_bad_or_unknown_code_says_so_and_another_owners_code_is_unknown()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(await _api.SeedOwnerAsync());
        var foreign = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 12), Utc(0, 14));
        SetUp(owner);
        var page = _ui.Render<Scanner>();

        page.Find("#typed-code").Change("ABC");
        await page.Find("form").SubmitAsync();
        Assert.Equal(T("Scanner_BadCode"), page.Find("#scanner-error").TextContent.Trim());

        page.Find("#typed-code").Change(foreign.Code);
        await page.Find("form").SubmitAsync();
        page.WaitForAssertion(() => Assert.Equal(T("Scanner_NotFound"), page.Find("#scanner-error").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("#checkin-card"));
    }

    [Fact]
    public async Task When_the_camera_is_refused_the_page_says_so_and_the_typed_code_still_works()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(owner);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 12), Utc(0, 14));
        SetUp(owner);
        var page = _ui.Render<Scanner>();
        await page.Find("#camera-start").ClickAsync(new());

        // qr-scan.js reports the browser's refusal through this callback.
        await page.InvokeAsync(() => page.Instance.OnCameraFailedJs("refused"));

        Assert.Equal(T("Scanner_CameraRefused"), page.Find("#camera-message").TextContent.Trim());
        Assert.NotEmpty(page.FindAll("#camera-start"));
        page.Find("#typed-code").Change(booking.Code);
        await page.Find("form").SubmitAsync();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#checkin-confirm")), Wait);
    }

    [Theory]
    [InlineData("fr-FR", "Marquer l'arrivée")]
    [InlineData("en-US", "Mark arrival")]
    public async Task The_owner_pages_are_in_French_and_English(string culture, string checkIn)
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        try
        {
            var owner = await _api.SeedOwnerAsync();
            var (parking, driver) = await ArrangeAsync(owner);
            await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 16), Utc(0, 18));
            SetUp(owner);

            var page = _ui.Render<OwnerDay>();

            page.WaitForAssertion(() => Assert.Equal(checkIn, page.Find(".owner-checkin").TextContent.Trim()), Wait);
            Assert.Equal(T("OwnerDay_Heading"), page.Find("h1").TextContent.Trim());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    // ---- US5: day view ----

    [Fact]
    public async Task The_day_view_can_be_a_grid_with_the_actions_in_the_last_column()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(owner);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 16), Utc(0, 18), plate: "111TU1");
        SetUp(owner);
        _ui.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        _ui.JSInterop.Setup<string?>("localStorage.getItem", "parkiny.view.owner-day").SetResult("grid");

        var page = _ui.Render<OwnerDay>();

        page.WaitForAssertion(() => Assert.NotNull(page.Find(".owner-day-grid")), Wait);
        Assert.Empty(page.FindAll(".result-card"));
        Assert.Equal(
            [T("Grid_When"), T("Grid_Space"), T("Grid_Driver"), T("Grid_Status"), T("Grid_Actions")],
            page.FindAll(".owner-day-grid thead th").Select(h => h.TextContent.Trim()));
        Assert.Contains("111TU1", page.Find(".owner-day-grid .owner-plate").TextContent);
        Assert.NotNull(page.Find(".owner-day-grid td.grid-actions .owner-cancel"));
    }

    [Fact]
    public async Task The_day_view_lists_bookings_and_checks_one_in()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(owner);
        var current = await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(0, 11), Utc(0, 13), plate: "111TU1");
        await _api.SeedBookingAsync(parking, parking.Space("A05"), driver, Utc(0, 8), Utc(0, 9)); // past: no action
        SetUp(owner);

        var page = _ui.Render<OwnerDay>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".owner-booking").Count), Wait);
        Assert.Equal("2026-12-14", page.Find("#owner-day").GetAttribute("value"));
        Assert.Contains("Parking Lac 1", page.Find(".booking-group h2").TextContent);
        Assert.Single(page.FindAll(".owner-checkin"));
        Assert.Empty(page.FindAll(".owner-cancel")); // started: no cancel

        page.Find($"[data-booking='{current.Id}'] .owner-checkin").Click();

        page.WaitForAssertion(() => Assert.Equal(T("OwnerDay_CheckedIn", "A02"), page.Find("#owner-day-status").TextContent.Trim()), Wait);
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".owner-checkin")), Wait);
    }

    [Fact]
    public async Task Cancelling_needs_a_reason_in_the_named_dialog()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(owner);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 16), Utc(0, 18));
        var dialogs = SetUp(owner);
        var page = _ui.Render<OwnerDay>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".owner-cancel")), Wait);

        page.Find(".owner-cancel").Click();

        dialogs.WaitForAssertion(() => Assert.NotEmpty(dialogs.FindAll(".owner-cancel-dialog")), Wait);
        Assert.Equal(T("BookingDetail_CancelTitle", "A01"), dialogs.Find(".confirm-dialog-title").TextContent.Trim());
        Assert.Equal("A01", dialogs.Find(".mud-dialog strong").TextContent.Trim());
        Assert.Contains("Salma Ben Ali", dialogs.Find("#owner-cancel-message").TextContent);

        dialogs.Find("#owner-cancel-confirm").Click(); // no reason yet
        Assert.Equal(T("OwnerDay_ReasonRequired"), dialogs.Find("#owner-cancel-error").TextContent.Trim());

        dialogs.Find("#owner-cancel-reason").Input("Barrière en panne");
        dialogs.Find("#owner-cancel-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal(T("OwnerDay_Cancelled", "A01"), page.Find("#owner-day-status").TextContent.Trim()), Wait);
        page.WaitForAssertion(() => Assert.Contains(T("BookingStatus_CancelledByOwner"), page.Find($"[data-booking='{booking.Id}']").TextContent), Wait);
        await using var db = _api.Sql.CreateBookingsDbContext();
        var stored = await db.Bookings.SingleAsync(b => b.Id == booking.Id);
        Assert.Equal((BookingState.Cancelled, CancelledBy.Owner, "Barrière en panne"), (stored.Status, stored.CancelledBy, stored.CancelReason));
    }

    [Fact]
    public async Task The_next_day_button_and_an_empty_day()
    {
        var owner = await _api.SeedOwnerAsync();
        var (parking, driver) = await ArrangeAsync(owner);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 16), Utc(0, 18));
        SetUp(owner);
        var page = _ui.Render<OwnerDay>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".owner-booking")), Wait);

        page.Find("#day-next").Click();

        page.WaitForAssertion(() => Assert.Equal(T("OwnerDay_Empty"), page.Find("#owner-day-empty").TextContent.Trim()), Wait);
        Assert.Equal("2026-12-15", page.Find("#owner-day").GetAttribute("value"));
    }
}
