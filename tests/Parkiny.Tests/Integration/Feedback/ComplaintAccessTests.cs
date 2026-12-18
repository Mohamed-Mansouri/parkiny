using System.Net;
using Parkiny.Api.Modules.Bookings.Data;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// Who sees which complaint and who may write in it (006 T030, FR-013–FR-016, calls #7, #9–#10, #13–#15, #20–#22): the Driver sees
/// only their own, the Owner only those of their parkings (by id even when the parking is archived), another Owner gets 404, the
/// Administrator all; the conversation carries the right role and name, oldest first; a final complaint takes no message.
/// Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ComplaintAccessTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ComplaintAccessTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private const string Driver = "/api/feedback/driver";
    private const string Owner = "/api/feedback/owner";
    private const string Admin = "/api/feedback/admin";

    private async Task<(FeedbackActors Actors, TestParking Parking, IReadOnlyDictionary<BookingStatus, Booking> Bookings)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        return (actors, parking, await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver));
    }

    [Fact]
    public async Task The_driver_lists_only_their_own_complaints_newest_first_without_the_drivers_name()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var older = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], createdAt: BookingTestData.Now.AddDays(-2));
        var newer = await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming], createdAt: BookingTestData.Now.AddDays(-1));
        var others = await _api.SeedBookingsInEveryStatusAsync(parking, actors.OtherDriver);
        await _api.SeedComplaintAsync(others[BookingStatus.Ended]);

        var mine = (await _api.CreateUserClient(actors.Driver.Id).GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Driver}/complaints"))!;

        Assert.Equal([newer.Id, older.Id], mine.Select(c => c.Id));
        Assert.All(mine, c => Assert.Null(c.DriverName));
        Assert.Equal("Parking Lac 1", mine[0].ParkingName);
    }

    [Fact]
    public async Task The_driver_reads_their_complaint_and_another_driver_gets_404()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);

        var own = await _api.CreateUserClient(actors.Driver.Id).GetAsync($"{Driver}/complaints/{complaint.Id}");
        var other = await _api.CreateUserClient(actors.OtherDriver.Id).GetAsync($"{Driver}/complaints/{complaint.Id}");
        var unknown = await _api.CreateUserClient(actors.Driver.Id).GetAsync($"{Driver}/complaints/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task The_owner_lists_the_complaints_of_their_parking_with_the_drivers_name_and_filters_by_status()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var open = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], createdAt: BookingTestData.Now.AddDays(-1));
        var closed = await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming], status: ComplaintStatus.Rejected);
        var owner = _api.CreateUserClient(actors.Owner);

        var all = (await owner.GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Owner}/parkings/{parking.Id}/complaints"))!;
        var onlyOpen = (await owner.GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Owner}/parkings/{parking.Id}/complaints?status=Open"))!;

        Assert.Equal([closed.Id, open.Id], all.Select(c => c.Id));
        Assert.All(all, c => Assert.Equal("Sami Ben Ali", c.DriverName));
        Assert.Equal([open.Id], onlyOpen.Select(c => c.Id));
    }

    [Fact]
    public async Task The_owner_list_pages_by_twenty()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        for (var i = 0; i < 21; i++)
        {
            await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], status: ComplaintStatus.Resolved, createdAt: BookingTestData.Now.AddMinutes(-i));
        }

        var owner = _api.CreateUserClient(actors.Owner);
        var first = (await owner.GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Owner}/parkings/{parking.Id}/complaints"))!;
        var second = (await owner.GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Owner}/parkings/{parking.Id}/complaints?page=2"))!;

        Assert.Equal((20, 1), (first.Count, second.Count));
    }

    [Fact]
    public async Task Another_owner_gets_404_for_the_list_and_the_detail_and_the_message()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        var other = _api.CreateUserClient(actors.OtherOwner);

        var list = await other.GetAsync($"{Owner}/parkings/{parking.Id}/complaints");
        var detail = await other.GetAsync($"{Owner}/complaints/{complaint.Id}");
        var message = await other.PostAsJsonAsync($"{Owner}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest("Bonjour"));

        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, message.StatusCode);
    }

    [Fact]
    public async Task The_owner_still_reads_a_complaint_of_an_archived_parking_by_id()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var archived = await _api.SeedBookingParkingAsync(actors.Owner, ParkingStatus.Archived, name: "Archivé");
        var bookings = await _api.SeedBookingsInEveryStatusAsync(archived, actors.Driver);
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        var owner = _api.CreateUserClient(actors.Owner);

        var detail = await owner.GetAsync($"{Owner}/complaints/{complaint.Id}");
        var list = await owner.GetAsync($"{Owner}/parkings/{archived.Id}/complaints");
        var message = await owner.PostAsJsonAsync($"{Owner}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest("Nous regardons cela."));

        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.Created, message.StatusCode);
    }

    [Fact]
    public async Task The_administrator_lists_all_filtered_by_status_and_parking()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var secondParking = await _api.SeedBookingParkingAsync(actors.OtherOwner, name: "Autre parking");
        var secondBookings = await _api.SeedBookingsInEveryStatusAsync(secondParking, actors.OtherDriver);
        var a = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        var b = await _api.SeedComplaintAsync(secondBookings[BookingStatus.Ended], status: ComplaintStatus.InProgress);
        var admin = _api.CreateUserClient(actors.Admin);

        var all = (await admin.GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Admin}/complaints"))!;
        var byStatus = (await admin.GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Admin}/complaints?status=InProgress"))!;
        var byParking = (await admin.GetFromJsonAsync<List<ComplaintSummaryDto>>($"{Admin}/complaints?parkingId={parking.Id}"))!;

        Assert.Equal(new[] { a.Id, b.Id }.Order(), all.Select(c => c.Id).Order());
        Assert.Equal([b.Id], byStatus.Select(c => c.Id));
        Assert.Equal([a.Id], byParking.Select(c => c.Id));
        Assert.All(all, c => Assert.NotNull(c.DriverName));
    }

    [Fact]
    public async Task The_conversation_carries_each_role_and_name_oldest_first()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], description: "La place était occupée.");
        var driver = _api.CreateUserClient(actors.Driver.Id);

        _api.Clock.Set(BookingTestData.Now.AddMinutes(5));
        var fromOwner = await _api.CreateUserClient(actors.Owner).PostAsJsonAsync($"{Owner}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest("  Nous vérifions.  "));
        _api.Clock.Set(BookingTestData.Now.AddMinutes(10));
        var fromAdmin = await _api.CreateUserClient(actors.Admin).PostAsJsonAsync($"{Admin}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest("Dossier suivi."));
        _api.Clock.Set(BookingTestData.Now.AddMinutes(15));
        var fromDriver = await driver.PostAsJsonAsync($"{Driver}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest("Merci."));

        Assert.All([fromOwner, fromAdmin, fromDriver], r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var posted = (await fromOwner.Content.ReadFromJsonAsync<ComplaintMessageDto>())!;
        Assert.Equal((AuthorRole.Owner, "Nous vérifions."), (posted.AuthorRole, posted.Text));

        var dto = (await driver.GetFromJsonAsync<ComplaintDto>($"{Driver}/complaints/{complaint.Id}"))!;
        Assert.Equal(
            [AuthorRole.Driver, AuthorRole.Owner, AuthorRole.Administrator, AuthorRole.Driver],
            dto.Messages.Select(m => m.AuthorRole));
        Assert.Equal(["La place était occupée.", "Nous vérifions.", "Dossier suivi.", "Merci."], dto.Messages.Select(m => m.Text));
        Assert.Equal("Sami Ben Ali", dto.Messages[0].AuthorName);
        Assert.All(dto.Messages.Skip(1).Take(2), m => Assert.False(string.IsNullOrEmpty(m.AuthorName)));
        Assert.Equal(dto.Messages.Select(m => m.At).Order(), dto.Messages.Select(m => m.At));
    }

    [Theory]
    [InlineData(ComplaintStatus.Resolved)]
    [InlineData(ComplaintStatus.Rejected)]
    public async Task A_final_complaint_refuses_messages_from_the_three_roles(ComplaintStatus status)
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended], status: status);
        var body = new ComplaintMessageRequest("Encore un mot");

        var responses = new[]
        {
            await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync($"{Driver}/complaints/{complaint.Id}/messages", body),
            await _api.CreateUserClient(actors.Owner).PostAsJsonAsync($"{Owner}/complaints/{complaint.Id}/messages", body),
            await _api.CreateUserClient(actors.Admin).PostAsJsonAsync($"{Admin}/complaints/{complaint.Id}/messages", body),
        };

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(FeedbackProblemTypes.ComplaintClosed, await ComplaintTests.TypeAsync(response));
        }

        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Empty(await db.ComplaintMessages.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    public async Task An_empty_message_is_400_and_so_is_one_over_1000_characters(string text)
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        var driver = _api.CreateUserClient(actors.Driver.Id);

        var empty = await driver.PostAsJsonAsync($"{Driver}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest(text));
        var tooLong = await driver.PostAsJsonAsync($"{Driver}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest(new string('a', 1001)));
        var exact = await driver.PostAsJsonAsync($"{Driver}/complaints/{complaint.Id}/messages", new ComplaintMessageRequest(new string('a', 1000)));

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(FeedbackProblemTypes.MessageLength, (await ComplaintTests.FieldErrorsAsync(empty))["text"]);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Fact]
    public async Task A_suspended_driver_gets_403_and_an_anonymous_caller_401()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        var suspended = _api.CreateUserClient(actors.SuspendedDriver.Id);

        var list = await suspended.GetAsync($"{Driver}/complaints");
        var file = await suspended.PostAsJsonAsync($"{Driver}/bookings/{bookings[BookingStatus.Ended].Id}/complaints", new ComplaintRequest(ComplaintCategory.Other, "Une description valable."));
        var anonymous = await _api.CreateAnonymousClient().GetAsync($"{Driver}/complaints/{complaint.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, file.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Each_role_group_refuses_the_other_roles()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);

        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(actors.Owner).GetAsync($"{Driver}/complaints")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(actors.Driver.Id).GetAsync($"{Owner}/parkings/{parking.Id}/complaints")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(actors.Driver.Id).GetAsync($"{Admin}/complaints")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(actors.Owner).GetAsync($"{Admin}/complaints/{complaint.Id}")).StatusCode);
    }
}
