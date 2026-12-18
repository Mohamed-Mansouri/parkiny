extern alias client;

using Bunit;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using BookingCard = client::Parkiny.Client.Modules.Bookings.Components.BookingCard;
using MyBookingsPage = client::Parkiny.Client.Modules.Bookings.Pages.MyBookingsPage;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The complaint buttons of « Mes réservations » (006 T036–T037, FR-010; [M2] page): « Signaler un problème » on a booking in every
/// one of the eight states, « Voir ma réclamation » in its place while a complaint of it is not final, none while the states are
/// unknown, and the form on the card.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookingCardComplaintButtonsTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public BookingCardComplaintButtonsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static BookingDto Dto(BookingStatus status) => new(
        Guid.NewGuid(), "CODE", new BookingParking(Guid.NewGuid(), "Parking Lac 1", "Lac"), "Niveau 0", "A01", SpaceType.Standard, "111TU1",
        "2026-12-14T08:00", "2026-12-14T10:00", DateTime.UtcNow, DateTime.UtcNow, status, null, null, null, "");

    public static TheoryData<BookingStatus> Statuses => FeedbackTestData.EveryStatusData();

    [Theory]
    [MemberData(nameof(Statuses))]
    public void Every_state_offers_to_report_a_problem(BookingStatus status)
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var card = _ui.Render<BookingCard>(p => p.Add(x => x.Booking, Dto(status)).Add(x => x.FeedbackLoaded, true));

        Assert.Single(card.FindAll(".report-problem"));
        Assert.Empty(card.FindAll(".view-complaint"));
        Assert.Equal(T(_ui, "Claims_Report"), card.Find(".report-problem").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public void Every_state_with_an_open_complaint_offers_to_view_it_instead(BookingStatus status)
    {
        SetUp(_ui, _api, Guid.NewGuid());
        var complaintId = Guid.NewGuid();

        var card = _ui.Render<BookingCard>(p => p.Add(x => x.Booking, Dto(status)).Add(x => x.FeedbackLoaded, true).Add(x => x.ComplaintId, complaintId));

        Assert.Empty(card.FindAll(".report-problem"));
        Assert.Equal($"/mes-reclamations/{complaintId}", card.Find(".view-complaint").GetAttribute("href"));
        Assert.Equal(T(_ui, "Claims_View"), card.Find(".view-complaint").TextContent.Trim());
    }

    [Fact]
    public void While_the_states_are_unknown_there_is_no_complaint_button()
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var card = _ui.Render<BookingCard>(p => p.Add(x => x.Booking, Dto(BookingStatus.Ended)));

        Assert.Empty(card.FindAll(".report-problem"));
        Assert.Empty(card.FindAll(".view-complaint"));
    }

    [Fact]
    public async Task The_page_shows_a_button_on_every_booking_and_the_view_button_where_a_complaint_is_open()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        var open = await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming]);
        await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], status: ComplaintStatus.Resolved);
        SetUp(_ui, _api, actors.Driver.Id);

        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".view-complaint")), Wait);
        var cards = page.FindAll(".booking-item");
        Assert.Equal(cards.Count - 1, page.FindAll(".report-problem").Count);
        var view = Assert.Single(page.FindAll(".view-complaint"));
        Assert.Equal($"/mes-reclamations/{open.Id}", view.GetAttribute("href"));
        Assert.Equal(bookings[BookingStatus.Upcoming].Id.ToString(), view.Closest(".booking-item")!.GetAttribute("data-booking"));
    }

    [Fact]
    public async Task Filing_from_the_card_replaces_the_button_by_the_view_button()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        SetUp(_ui, _api, actors.Driver.Id);
        var page = _ui.Render<MyBookingsPage>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".report-problem")), Wait);
        var before = page.FindAll(".report-problem").Count;

        page.Find($"[data-booking='{bookings[BookingStatus.Ended].Id}'] .report-problem").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#claim-form")), Wait);
        page.Find("#claim-description").Input("Le portail était bloqué.");
        await page.Find("#claim-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".view-complaint")), Wait);
        Assert.Empty(page.FindAll("#claim-form"));
        Assert.Equal(before - 1, page.FindAll(".report-problem").Count);
        Assert.Equal(T(_ui, "Claims_Sent"), page.Find("#my-bookings-complaint-sent").FirstChild!.TextContent.Trim());
    }

    [Fact]
    public async Task When_the_states_cannot_be_read_the_page_has_no_complaint_button()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        SetUp(_ui, _api, actors.Driver.Id, Failing());

        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".booking-item")), Wait);
        Assert.Empty(page.FindAll(".report-problem"));
        Assert.Empty(page.FindAll(".view-complaint"));
    }
}
