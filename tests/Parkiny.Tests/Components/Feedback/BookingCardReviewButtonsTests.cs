extern alias client;

using Bunit;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using BookingCard = client::Parkiny.Client.Modules.Bookings.Components.BookingCard;
using MyBookingsPage = client::Parkiny.Client.Modules.Bookings.Pages.MyBookingsPage;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The review buttons of « Mes réservations » (006 T021, FR-001, FR-010; [M2] page): « Laisser un avis » only on an ended booking
/// without review, « Modifier mon avis » with one, none for the seven other states, none while the states are unknown.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookingCardReviewButtonsTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public BookingCardReviewButtonsTests(SqlServerFixture sql)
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
    public void Only_an_ended_booking_without_review_offers_to_leave_one(BookingStatus status)
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var card = _ui.Render<BookingCard>(p => p.Add(x => x.Booking, Dto(status)).Add(x => x.FeedbackLoaded, true));

        Assert.Equal(status == BookingStatus.Ended ? 1 : 0, card.FindAll(".leave-review").Count);
        Assert.Empty(card.FindAll(".edit-review"));
        if (status == BookingStatus.Ended)
        {
            Assert.Equal(T(_ui, "Reviews_Leave"), card.Find(".leave-review").TextContent.Trim());
        }
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public void Only_an_ended_booking_with_a_review_offers_to_edit_it(BookingStatus status)
    {
        SetUp(_ui, _api, Guid.NewGuid());
        var reviewId = Guid.NewGuid();

        var card = _ui.Render<BookingCard>(p => p.Add(x => x.Booking, Dto(status)).Add(x => x.FeedbackLoaded, true).Add(x => x.ReviewId, reviewId));

        Assert.Empty(card.FindAll(".leave-review"));
        Assert.Equal(status == BookingStatus.Ended ? 1 : 0, card.FindAll(".edit-review").Count);
        if (status == BookingStatus.Ended)
        {
            Assert.Equal($"/mes-avis?edit={reviewId}", card.Find(".edit-review").GetAttribute("href"));
            Assert.Equal(T(_ui, "Reviews_EditMine"), card.Find(".edit-review").TextContent.Trim());
        }
    }

    [Fact]
    public void While_the_states_are_unknown_there_is_no_button()
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var card = _ui.Render<BookingCard>(p => p.Add(x => x.Booking, Dto(BookingStatus.Ended)));

        Assert.Empty(card.FindAll(".leave-review"));
        Assert.Empty(card.FindAll(".edit-review"));
    }

    [Fact]
    public async Task The_page_shows_the_right_button_on_each_booking_and_the_form_turns_it_into_edit()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        SetUp(_ui, _api, actors.Driver.Id);

        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".leave-review")), Wait);
        Assert.Empty(page.FindAll(".edit-review"));

        page.Find(".leave-review").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#review-form")), Wait);
        page.Find("[data-star='5']").Click();
        await page.Find("#review-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".edit-review")), Wait);
        Assert.Empty(page.FindAll(".leave-review"));
        Assert.Empty(page.FindAll("#review-form"));
        Assert.Equal(T(_ui, "Reviews_Saved"), page.Find("#my-bookings-review-saved").TextContent.Trim());
        Assert.StartsWith("/mes-avis?edit=", page.Find(".edit-review").GetAttribute("href"));
    }

    [Fact]
    public async Task When_the_states_cannot_be_read_the_page_lists_the_bookings_without_buttons()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        SetUp(_ui, _api, actors.Driver.Id, Failing());

        var page = _ui.Render<MyBookingsPage>();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".booking-item")), Wait);
        Assert.Empty(page.FindAll(".leave-review"));
        Assert.Empty(page.FindAll("#my-bookings-error"));
    }
}
