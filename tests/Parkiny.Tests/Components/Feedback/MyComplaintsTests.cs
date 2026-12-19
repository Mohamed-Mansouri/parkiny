extern alias client;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using AdminComplaints = client::Parkiny.Client.Modules.Reviews.Pages.AdminComplaints;
using MyComplaints = client::Parkiny.Client.Modules.Reviews.Pages.MyComplaints;
using OwnerFeedback = client::Parkiny.Client.Modules.Reviews.Pages.OwnerFeedback;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The complaint pages (006 T037, FR-013–FR-016): « Mes réclamations » (list, empty, loading, error, the conversation of one
/// complaint, an unknown one), the Owner's « Réclamations » tab and the Administrator's list with their status filter and their
/// conversation.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MyComplaintsTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public MyComplaintsTests(SqlServerFixture sql)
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

    private async Task<(FeedbackActors Actors, TestParking Parking, IReadOnlyDictionary<BookingStatus, Parkiny.Api.Modules.Bookings.Data.Booking> Bookings)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        return (actors, parking, await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver));
    }

    [Fact]
    public async Task Without_complaint_the_page_says_how_to_file_one()
    {
        var (actors, _, _) = await ArrangeAsync();
        SetUp(_ui, _api, actors.Driver.Id);

        var page = _ui.Render<MyComplaints>();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Claims_MineEmpty"), page.Find("#my-complaints-empty p").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task The_complaints_can_be_shown_as_a_grid_with_category_status_and_last_activity()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming], ComplaintCategory.Payment, createdAt: BookingTestData.Now.AddDays(-1));
        SetUp(_ui, _api, actors.Driver.Id);
        _ui.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        _ui.JSInterop.Setup<string?>("localStorage.getItem", "parkiny.view.complaints-mine").SetResult("grid");

        var page = _ui.Render<MyComplaints>();

        page.WaitForAssertion(() => Assert.NotNull(page.Find(".complaints-grid")), Wait);
        Assert.Empty(page.FindAll(".complaint-card"));
        Assert.Equal(
            [T(_ui, "Grid_Parking"), T(_ui, "Grid_Category"), T(_ui, "Grid_Status"), T(_ui, "Grid_LastActivity"), T(_ui, "Grid_Actions")],
            page.FindAll(".complaints-grid thead th").Select(h => h.TextContent.Trim()));
        var row = page.Find($"[data-complaint='{complaint.Id}']");
        Assert.Contains(T(_ui, "Claims_Cat_Payment"), row.TextContent);
        Assert.Equal($"/mes-reclamations/{complaint.Id}", row.QuerySelector(".open-complaint")!.GetAttribute("href"));
    }

    [Fact]
    public async Task The_list_shows_each_complaint_newest_first_with_category_and_status()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var older = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], ComplaintCategory.Safety, ComplaintStatus.Resolved, createdAt: BookingTestData.Now.AddDays(-2));
        var newer = await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming], ComplaintCategory.Payment, createdAt: BookingTestData.Now.AddDays(-1));
        SetUp(_ui, _api, actors.Driver.Id);

        var page = _ui.Render<MyComplaints>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".complaint-card").Count), Wait);
        var cards = page.FindAll(".complaint-card");
        Assert.Equal([newer.Id.ToString(), older.Id.ToString()], cards.Select(c => c.GetAttribute("data-complaint")));
        Assert.Contains(T(_ui, "Claims_Cat_Payment"), cards[0].TextContent);
        Assert.Contains(T(_ui, "Claims_Status_Open"), cards[0].TextContent);
        Assert.Contains(T(_ui, "Claims_Status_Resolved"), cards[1].TextContent);
        Assert.Equal($"/mes-reclamations/{newer.Id}", cards[0].QuerySelector(".open-complaint")!.GetAttribute("href"));
    }

    [Fact]
    public async Task The_page_shows_loading_then_an_error_when_the_server_cannot_be_reached()
    {
        var (actors, _, _) = await ArrangeAsync();
        SetUp(_ui, _api, actors.Driver.Id, Hanging());
        var loading = _ui.Render<MyComplaints>();
        Assert.Equal(T(_ui, "Common_Loading"), loading.Find("#my-complaints-loading").TextContent.Trim());

        await using var other = new BunitContext();
        SetUp(other, _api, actors.Driver.Id, Failing());
        var failed = other.Render<MyComplaints>();

        failed.WaitForAssertion(() => Assert.Equal(T(other, "Common_Unreachable"), failed.Find("#my-complaints-error").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task One_complaint_opens_its_conversation_and_a_message_is_added()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], description: "Quelqu'un occupait ma place.");
        SetUp(_ui, _api, actors.Driver.Id);

        var page = _ui.Render<MyComplaints>(p => p.Add(x => x.Id, complaint.Id));

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#claim-messages li")), Wait);
        Assert.Equal("Quelqu'un occupait ma place.", page.Find("#claim-messages li .review-comment").TextContent.Trim());
        page.Find("#claim-message").Input("Merci de votre retour");
        await page.Find("#claim-message-form").SubmitAsync();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("#claim-messages li").Count), Wait);
        Assert.Equal("Merci de votre retour", page.FindAll("#claim-messages li")[1].QuerySelector(".review-comment")!.TextContent.Trim());
    }

    [Fact]
    public async Task Another_drivers_complaint_or_an_unknown_one_shows_an_error()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        SetUp(_ui, _api, actors.OtherDriver.Id);

        var theirs = _ui.Render<MyComplaints>(p => p.Add(x => x.Id, complaint.Id));
        var unknown = _ui.Render<MyComplaints>(p => p.Add(x => x.Id, Guid.NewGuid()));

        theirs.WaitForAssertion(() => Assert.NotEmpty(theirs.Find("#complaint-error").TextContent), Wait);
        unknown.WaitForAssertion(() => Assert.NotEmpty(unknown.Find("#complaint-error").TextContent), Wait);
        Assert.Empty(theirs.FindAll("#complaint-thread"));
    }

    [Fact]
    public async Task The_owner_tab_lists_the_parkings_complaints_filters_them_and_opens_the_conversation()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var open = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming], status: ComplaintStatus.Rejected);
        SetUp(_ui, _api, actors.Owner);
        var page = _ui.Render<OwnerFeedback>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#tab-complaints")), Wait);

        page.Find("#tab-complaints").Click();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".complaint-card").Count), Wait);
        Assert.Equal(string.Format(T(_ui, "Claims_OpenCount"), 1), page.Find("#owner-open-complaints").TextContent.Trim());
        page.Find("#owner-complaint-filter").Change("Open");
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".complaint-card")), Wait);
        page.Find(".open-complaint").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#claim-messages li")), Wait);
        Assert.Equal(open.Id.ToString(), page.Find("#complaint-thread").GetAttribute("data-complaint"));
        Assert.Empty(page.FindAll(".claim-move"));
    }

    [Fact]
    public async Task The_owner_tab_without_complaint_says_so()
    {
        var (actors, _, _) = await ArrangeAsync();
        SetUp(_ui, _api, actors.Owner);
        var page = _ui.Render<OwnerFeedback>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#tab-complaints")), Wait);

        page.Find("#tab-complaints").Click();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Owner_NoComplaints"), page.Find("#owner-no-complaints").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task The_administrator_filters_opens_and_moves_a_complaint()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming], status: ComplaintStatus.Resolved);
        SetUp(_ui, _api, actors.Admin);

        var page = _ui.Render<AdminComplaints>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".complaint-card").Count), Wait);
        page.Find("#complaint-filter").Change("Open");
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".complaint-card")), Wait);
        page.Find(".open-complaint").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".claim-move-inprogress")), Wait);
        page.Find(".claim-move-inprogress").Click();
        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Claims_Status_InProgress"), page.Find("#claim-status").TextContent.Trim()), Wait);
        Assert.NotEmpty(page.FindAll(".claim-move-resolved"));
    }

    [Fact]
    public async Task The_administrator_list_says_when_there_is_no_complaint()
    {
        var (actors, _, _) = await ArrangeAsync();
        SetUp(_ui, _api, actors.Admin);

        var page = _ui.Render<AdminComplaints>();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Moderation_NoComplaints"), page.Find("#admin-complaints-empty").TextContent.Trim()), Wait);
    }
}
