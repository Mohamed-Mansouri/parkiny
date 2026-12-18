using System.Net;
using Parkiny.Api.Modules.Bookings.Data;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// The Administrator's status moves (006 T031, SC-005, call #23): every move of <see cref="ComplaintRules"/> is accepted and every
/// other is refused <c>invalid_transition</c>; only the Administrator moves; who and when are recorded. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ComplaintStatusTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ComplaintStatusTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private static readonly ComplaintStatus[] All = Enum.GetValues<ComplaintStatus>();

    /// <summary>The sixteen (from, to) pairs, each with whether the rule accepts it.</summary>
    public static TheoryData<ComplaintStatus, ComplaintStatus, bool> Pairs()
    {
        var data = new TheoryData<ComplaintStatus, ComplaintStatus, bool>();
        foreach (var from in All)
        {
            foreach (var to in All)
            {
                data.Add(from, to, ComplaintRules.CanMove(from, to));
            }
        }

        return data;
    }

    private static string StatusUrl(Guid id) => $"/api/feedback/admin/complaints/{id}/status";

    private async Task<(FeedbackActors Actors, Booking Booking)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        return (actors, bookings[BookingStatus.Ended]);
    }

    [Fact]
    public void The_rule_table_is_the_contract()
    {
        // Open -> InProgress | Rejected, InProgress -> Resolved | Rejected, nothing leaves a final status.
        var accepted = All.SelectMany(f => All.Where(t => ComplaintRules.CanMove(f, t)).Select(t => (f, t))).ToList();

        Assert.Equal(
            [
                (ComplaintStatus.Open, ComplaintStatus.InProgress),
                (ComplaintStatus.Open, ComplaintStatus.Rejected),
                (ComplaintStatus.InProgress, ComplaintStatus.Resolved),
                (ComplaintStatus.InProgress, ComplaintStatus.Rejected),
            ],
            accepted);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task Each_move_is_accepted_or_refused_as_the_rule_says(ComplaintStatus from, ComplaintStatus to, bool accepted)
    {
        var (actors, booking) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(booking, status: from);

        var response = await _api.CreateUserClient(actors.Admin).PostAsJsonAsync(StatusUrl(complaint.Id), new SetComplaintStatusRequest(to));

        await using var db = _sql.CreateFeedbackDbContext();
        var stored = await db.Complaints.AsNoTracking().SingleAsync();
        if (accepted)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(to, (await response.Content.ReadFromJsonAsync<ComplaintDto>())!.Status);
            Assert.Equal(to, stored.Status);
        }
        else
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(FeedbackProblemTypes.InvalidTransition, await ComplaintTests.TypeAsync(response));
            Assert.Equal(from, stored.Status);
            Assert.Null(stored.StatusChangedBy);
        }
    }

    [Fact]
    public async Task Who_and_when_are_recorded_on_every_move()
    {
        var (actors, booking) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(booking);
        var admin = _api.CreateUserClient(actors.Admin);

        _api.Clock.Set(BookingTestData.Now.AddHours(1));
        await admin.PostAsJsonAsync(StatusUrl(complaint.Id), new SetComplaintStatusRequest(ComplaintStatus.InProgress));
        var afterFirst = await StoredAsync();
        _api.Clock.Set(BookingTestData.Now.AddHours(2));
        await admin.PostAsJsonAsync(StatusUrl(complaint.Id), new SetComplaintStatusRequest(ComplaintStatus.Resolved));
        var afterSecond = await StoredAsync();

        Assert.Equal((actors.Admin, BookingTestData.Now.AddHours(1)), (afterFirst.StatusChangedBy, afterFirst.StatusChangedAt));
        Assert.Equal((actors.Admin, BookingTestData.Now.AddHours(2)), (afterSecond.StatusChangedBy, afterSecond.StatusChangedAt));
    }

    private async Task<Parkiny.Api.Modules.Reviews.Data.Complaint> StoredAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.Complaints.AsNoTracking().SingleAsync();
    }

    [Fact]
    public async Task Only_the_administrator_moves_the_status()
    {
        var (actors, booking) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(booking);
        var body = new SetComplaintStatusRequest(ComplaintStatus.InProgress);

        var owner = await _api.CreateUserClient(actors.Owner).PostAsJsonAsync(StatusUrl(complaint.Id), body);
        var driver = await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(StatusUrl(complaint.Id), body);
        var anonymous = await _api.CreateAnonymousClient().PostAsJsonAsync(StatusUrl(complaint.Id), body);

        Assert.Equal(HttpStatusCode.Forbidden, owner.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, driver.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(ComplaintStatus.Open, (await StoredAsync()).Status);
    }

    [Fact]
    public async Task An_unknown_complaint_is_404_and_an_unknown_status_value_is_refused()
    {
        var (actors, booking) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(booking);
        var admin = _api.CreateUserClient(actors.Admin);

        var unknown = await admin.PostAsJsonAsync(StatusUrl(Guid.NewGuid()), new SetComplaintStatusRequest(ComplaintStatus.InProgress));
        var invalid = await admin.PostAsJsonAsync(StatusUrl(complaint.Id), new SetComplaintStatusRequest((ComplaintStatus)99));

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        Assert.Equal(FeedbackProblemTypes.InvalidTransition, await ComplaintTests.TypeAsync(invalid));
    }

    [Fact]
    public async Task A_moved_complaint_shows_its_new_status_to_the_driver_and_the_owner()
    {
        var (actors, booking) = await ArrangeAsync();
        var complaint = await _api.SeedComplaintAsync(booking);
        await _api.CreateUserClient(actors.Admin).PostAsJsonAsync(StatusUrl(complaint.Id), new SetComplaintStatusRequest(ComplaintStatus.InProgress));

        var driver = (await _api.CreateUserClient(actors.Driver.Id).GetFromJsonAsync<ComplaintDto>($"/api/feedback/driver/complaints/{complaint.Id}"))!;
        var owner = (await _api.CreateUserClient(actors.Owner).GetFromJsonAsync<ComplaintDto>($"/api/feedback/owner/complaints/{complaint.Id}"))!;

        Assert.Equal((ComplaintStatus.InProgress, ComplaintStatus.InProgress), (driver.Status, owner.Status));
    }
}
