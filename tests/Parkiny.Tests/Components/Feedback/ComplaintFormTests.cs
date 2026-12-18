extern alias client;

using Bunit;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using ComplaintForm = client::Parkiny.Client.Modules.Reviews.Components.ComplaintForm;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The complaint form (006 T037, FR-010–FR-012): a description of 10 to 1000 characters with its counter, the category, send and
/// cancel, the server's refusal (a complaint still open) shown with its own text, French and English.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ComplaintFormTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public ComplaintFormTests(SqlServerFixture sql)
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

    private async Task<(FeedbackActors Actors, IReadOnlyDictionary<BookingStatus, Parkiny.Api.Modules.Bookings.Data.Booking> Bookings)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        SetUp(_ui, _api, actors.Driver.Id);
        return (actors, bookings);
    }

    private async Task<List<Parkiny.Api.Modules.Reviews.Data.Complaint>> StoredAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.Complaints.AsNoTracking().ToListAsync();
    }

    [Theory]
    [InlineData("")]
    [InlineData("         ")]
    [InlineData("trop peu")]
    public async Task A_description_under_ten_characters_is_refused_and_sends_nothing(string description)
    {
        var (_, bookings) = await ArrangeAsync();
        var page = _ui.Render<ComplaintForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));

        page.Find("#claim-description").Input(description);
        await page.Find("#claim-form").SubmitAsync();

        Assert.Equal(T(_ui, "Feedback_Error_description_length"), page.Find("#claim-description-error").TextContent.Trim());
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task The_counter_follows_the_description_and_stops_at_1000()
    {
        var (_, bookings) = await ArrangeAsync();
        var page = _ui.Render<ComplaintForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));

        page.Find("#claim-description").Input("Place occupée");

        Assert.Equal("1000", page.Find("#claim-description").GetAttribute("maxlength"));
        Assert.Equal(string.Format(T(_ui, "Reviews_CommentHint"), 13, 1000), page.Find("#claim-count").TextContent.Trim());
    }

    [Fact]
    public async Task The_form_offers_the_five_categories()
    {
        var (_, bookings) = await ArrangeAsync();
        var page = _ui.Render<ComplaintForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));

        var options = page.FindAll("#claim-category option");

        Assert.Equal(
            ["PlaceOccupied", "WrongInfo", "Safety", "Payment", "Other"],
            options.Select(o => o.GetAttribute("value")));
        Assert.Equal(
            new[] { "PlaceOccupied", "WrongInfo", "Safety", "Payment", "Other" }.Select(c => T(_ui, "Claims_Cat_" + c)),
            options.Select(o => o.TextContent.Trim()));
    }

    [Fact]
    public async Task Sending_stores_the_complaint_with_its_category_and_reports_it()
    {
        var (actors, bookings) = await ArrangeAsync();
        ComplaintDto? saved = null;
        var page = _ui.Render<ComplaintForm>(p => p
            .Add(x => x.BookingId, bookings[BookingStatus.Upcoming].Id)
            .Add(x => x.OnSaved, (ComplaintDto c) => saved = c));

        page.Find("#claim-category").Change("Safety");
        page.Find("#claim-description").Input("  Éclairage en panne au niveau 0  ");
        await page.Find("#claim-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.NotNull(saved), Wait);
        var stored = Assert.Single(await StoredAsync());
        Assert.Equal((ComplaintCategory.Safety, "Éclairage en panne au niveau 0", actors.Driver.Id), (stored.Category, stored.Description, stored.DriverId));
        Assert.Equal(stored.Id, saved!.Id);
    }

    [Fact]
    public async Task A_complaint_still_open_on_the_booking_is_refused_with_its_own_text()
    {
        var (_, bookings) = await ArrangeAsync();
        await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        var page = _ui.Render<ComplaintForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));

        page.Find("#claim-description").Input("Une autre description valable");
        await page.Find("#claim-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Feedback_Error_complaint_open"), page.Find("#claim-error").TextContent.Trim()), Wait);
        Assert.Single(await StoredAsync());
    }

    [Fact]
    public async Task Cancel_reports_without_sending()
    {
        var (_, bookings) = await ArrangeAsync();
        var cancelled = false;
        var page = _ui.Render<ComplaintForm>(p => p
            .Add(x => x.BookingId, bookings[BookingStatus.Ended].Id)
            .Add(x => x.OnCancel, () => cancelled = true));

        page.Find("#claim-cancel").Click();

        Assert.True(cancelled);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task The_form_speaks_french_and_english()
    {
        var (_, bookings) = await ArrangeAsync();

        await InCultureAsync("fr", () =>
        {
            var page = _ui.Render<ComplaintForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));
            Assert.Equal("Envoyer la réclamation", page.Find("#claim-submit").TextContent.Trim());
            return Task.CompletedTask;
        });
        await InCultureAsync("en", () =>
        {
            var page = _ui.Render<ComplaintForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));
            Assert.Equal("Send the complaint", page.Find("#claim-submit").TextContent.Trim());
            return Task.CompletedTask;
        });
    }
}
