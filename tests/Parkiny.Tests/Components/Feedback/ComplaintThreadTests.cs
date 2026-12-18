extern alias client;

using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using ComplaintThread = client::Parkiny.Client.Modules.Reviews.Components.ComplaintThread;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The conversation of a complaint (006 T037, FR-013–FR-016): the messages oldest first with each author's role and name, the closed
/// state without a message box, the payment line, the status buttons only for the Administrator and only for the moves the rule
/// allows, and the live calls (a message carries the role of the area, a status move changes the status).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ComplaintThreadTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public ComplaintThreadTests(SqlServerFixture sql)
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

    private static ComplaintDto Dto(ComplaintStatus status = ComplaintStatus.Open, ComplaintPaymentDto? payment = null, ComplaintCategory category = ComplaintCategory.Other)
    {
        var at = BookingTestData.Now;
        return new ComplaintDto(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Parking Lac 1", "Sami Ben Ali", category, "La place était occupée.", status, at,
            at.UtcDateTime.AddHours(-3), at.UtcDateTime.AddHours(-1),
            [
                new ComplaintMessageDto(Guid.NewGuid(), AuthorRole.Driver, "Sami Ben Ali", "La place était occupée.", at),
                new ComplaintMessageDto(Guid.NewGuid(), AuthorRole.Owner, "Nadia Owner", "Nous vérifions.", at.AddMinutes(5)),
                new ComplaintMessageDto(Guid.NewGuid(), AuthorRole.Administrator, "Admin Parkiny", "Dossier suivi.", at.AddMinutes(10)),
            ],
            payment);
    }

    [Fact]
    public void The_messages_are_listed_in_order_with_role_and_name()
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var page = _ui.Render<ComplaintThread>(p => p.Add(x => x.Complaint, Dto()).Add(x => x.Role, AuthorRole.Driver));

        var messages = page.FindAll("#claim-messages li");
        Assert.Equal(3, messages.Count);
        Assert.Equal(["La place était occupée.", "Nous vérifions.", "Dossier suivi."], messages.Select(m => m.QuerySelector(".review-comment")!.TextContent.Trim()));
        Assert.Equal(["Sami Ben Ali", "Nadia Owner", "Admin Parkiny"], messages.Select(m => m.QuerySelector("strong")!.TextContent.Trim()));
        Assert.Equal(
            [T(_ui, "Claims_Role_Driver"), T(_ui, "Claims_Role_Owner"), T(_ui, "Claims_Role_Administrator")],
            messages.Select(m => m.QuerySelector(".thread-role")!.TextContent.Trim()));
        Assert.Equal(T(_ui, "Claims_Status_Open"), page.Find("#claim-status").TextContent.Trim());
    }

    [Theory]
    [InlineData(ComplaintStatus.Open, false)]
    [InlineData(ComplaintStatus.InProgress, false)]
    [InlineData(ComplaintStatus.Resolved, true)]
    [InlineData(ComplaintStatus.Rejected, true)]
    public void A_final_complaint_says_it_is_closed_and_has_no_message_box(ComplaintStatus status, bool closed)
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var page = _ui.Render<ComplaintThread>(p => p.Add(x => x.Complaint, Dto(status)).Add(x => x.Role, AuthorRole.Administrator));

        Assert.Equal(closed ? 1 : 0, page.FindAll("#claim-closed").Count);
        Assert.Equal(closed ? 0 : 1, page.FindAll("#claim-message-form").Count);
        Assert.Equal(closed ? 0 : 1, page.FindAll("#claim-status-actions").Count);
    }

    [Theory]
    [InlineData(AuthorRole.Driver)]
    [InlineData(AuthorRole.Owner)]
    public void The_status_buttons_are_for_the_administrator_only(AuthorRole role)
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var page = _ui.Render<ComplaintThread>(p => p.Add(x => x.Complaint, Dto()).Add(x => x.Role, role));

        Assert.Empty(page.FindAll(".claim-move"));
        Assert.Empty(page.FindAll("#claim-status-actions"));
    }

    [Theory]
    [InlineData(ComplaintStatus.Open, new[] { "inprogress", "rejected" })]
    [InlineData(ComplaintStatus.InProgress, new[] { "resolved", "rejected" })]
    public void The_administrator_gets_one_button_per_allowed_move(ComplaintStatus status, string[] moves)
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var page = _ui.Render<ComplaintThread>(p => p.Add(x => x.Complaint, Dto(status)).Add(x => x.Role, AuthorRole.Administrator));

        Assert.Equal(moves.Length, page.FindAll(".claim-move").Count);
        foreach (var move in moves)
        {
            Assert.Single(page.FindAll($".claim-move-{move}"));
        }
    }

    [Theory]
    [InlineData(ComplaintPaymentState.Paid)]
    [InlineData(ComplaintPaymentState.RefundInProgress)]
    [InlineData(ComplaintPaymentState.Refunded)]
    [InlineData(ComplaintPaymentState.Unpaid)]
    [InlineData(ComplaintPaymentState.Unavailable)]
    public void A_payment_complaint_shows_the_payment_line(ComplaintPaymentState state)
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var page = _ui.Render<ComplaintThread>(p => p
            .Add(x => x.Complaint, Dto(payment: new ComplaintPaymentDto(state, 5000), category: ComplaintCategory.Payment))
            .Add(x => x.Role, AuthorRole.Driver));

        Assert.Contains(T(_ui, "Claims_Payment_" + state), page.Find("#claim-payment").TextContent);
    }

    [Fact]
    public void Another_category_has_no_payment_line()
    {
        SetUp(_ui, _api, Guid.NewGuid());

        var page = _ui.Render<ComplaintThread>(p => p.Add(x => x.Complaint, Dto()).Add(x => x.Role, AuthorRole.Driver));

        Assert.Empty(page.FindAll("#claim-payment"));
    }

    [Fact]
    public void An_empty_message_is_refused_before_any_call()
    {
        SetUp(_ui, _api, Guid.NewGuid(), Failing());
        var page = _ui.Render<ComplaintThread>(p => p.Add(x => x.Complaint, Dto()).Add(x => x.Role, AuthorRole.Driver));

        page.Find("#claim-message").Input("   ");
        page.Find("#claim-message-form").Submit();

        Assert.Equal(T(_ui, "Feedback_Error_message_length"), page.Find("#claim-message-error").TextContent.Trim());
    }

    [Fact]
    public void An_unreachable_server_shows_the_unreachable_message()
    {
        SetUp(_ui, _api, Guid.NewGuid(), Failing());
        var page = _ui.Render<ComplaintThread>(p => p.Add(x => x.Complaint, Dto()).Add(x => x.Role, AuthorRole.Driver));

        page.Find("#claim-message").Input("Bonjour");
        page.Find("#claim-message-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Common_Unreachable"), page.Find("#claim-message-error").TextContent.Trim()), Wait);
    }

    private async Task<(FeedbackActors Actors, Guid ComplaintId)> SeedAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        return (actors, complaint.Id);
    }

    [Theory]
    [InlineData(AuthorRole.Driver)]
    [InlineData(AuthorRole.Owner)]
    [InlineData(AuthorRole.Administrator)]
    public async Task A_message_is_stored_with_the_role_of_the_area_and_added_to_the_thread(AuthorRole role)
    {
        var (actors, complaintId) = await SeedAsync();
        var caller = role switch { AuthorRole.Driver => actors.Driver.Id, AuthorRole.Owner => actors.Owner, _ => actors.Admin };
        SetUp(_ui, _api, caller);
        var api = _ui.Services.GetRequiredService<client::Parkiny.Client.Modules.Reviews.ReviewsApi>();
        var complaint = (await api.GetComplaintAsync(role, complaintId)).Value!;
        ComplaintDto? changed = null;
        var page = _ui.Render<ComplaintThread>(p => p
            .Add(x => x.Complaint, complaint).Add(x => x.Role, role).Add(x => x.OnChanged, (ComplaintDto c) => changed = c));

        page.Find("#claim-message").Input("  Un message  ");
        await page.Find("#claim-message-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.NotNull(changed), Wait);
        Assert.Equal(["La place était occupée.", "Un message"], changed!.Messages.Select(m => m.Text));
        Assert.Equal(role, changed.Messages[^1].AuthorRole);
        await using var db = _sql.CreateFeedbackDbContext();
        var stored = await db.ComplaintMessages.AsNoTracking().SingleAsync();
        Assert.Equal((role, "Un message"), (stored.AuthorRole, stored.Text));
    }

    [Fact]
    public async Task The_administrator_moves_the_status_with_a_button()
    {
        var (actors, complaintId) = await SeedAsync();
        SetUp(_ui, _api, actors.Admin);
        var api = _ui.Services.GetRequiredService<client::Parkiny.Client.Modules.Reviews.ReviewsApi>();
        var complaint = (await api.GetComplaintAsync(AuthorRole.Administrator, complaintId)).Value!;
        ComplaintDto? changed = null;
        var page = _ui.Render<ComplaintThread>(p => p
            .Add(x => x.Complaint, complaint).Add(x => x.Role, AuthorRole.Administrator).Add(x => x.OnChanged, (ComplaintDto c) => changed = c));

        page.Find(".claim-move-inprogress").Click();

        page.WaitForAssertion(() => Assert.Equal(ComplaintStatus.InProgress, changed?.Status), Wait);
        await using var db = _sql.CreateFeedbackDbContext();
        var stored = await db.Complaints.AsNoTracking().SingleAsync();
        Assert.Equal((ComplaintStatus.InProgress, actors.Admin), (stored.Status, stored.StatusChangedBy));
    }
}
