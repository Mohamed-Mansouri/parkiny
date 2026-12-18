using System.Net;
using Parkiny.Api.Modules.Bookings.Data;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// Filing a complaint (006 T029, FR-010–FR-012, calls #7–#8): on a booking in any of the eight states, only the Driver's own
/// booking, one non-final complaint per booking (a new one after Résolue or Rejetée), the field errors, the slot snapshot, and the
/// description as the first message. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ComplaintTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ComplaintTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private static string FileUrl(Guid bookingId) => $"/api/feedback/driver/bookings/{bookingId}/complaints";

    private async Task<(FeedbackActors Actors, IReadOnlyDictionary<BookingStatus, Booking> Bookings)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        return (actors, await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver));
    }

    private async Task<List<Complaint>> StoredAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.Complaints.AsNoTracking().ToListAsync();
    }

    private static ComplaintRequest Valid(ComplaintCategory category = ComplaintCategory.PlaceOccupied) =>
        new(category, "Quelqu'un occupait déjà ma place.");

    [Theory]
    [MemberData(nameof(FeedbackTestData.EveryStatusData), MemberType = typeof(FeedbackTestData))]
    public async Task A_complaint_is_accepted_on_a_booking_in_every_state(BookingStatus status)
    {
        var (actors, bookings) = await ArrangeAsync();
        var booking = bookings[status];

        var response = await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(FileUrl(booking.Id), Valid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<ComplaintDto>())!;
        Assert.Equal((booking.Id, booking.ParkingId, ComplaintStatus.Open, ComplaintCategory.PlaceOccupied), (dto.BookingId, dto.ParkingId, dto.Status, dto.Category));
        Assert.Equal("Sami Ben Ali", dto.DriverName);
        var stored = Assert.Single(await StoredAsync());
        Assert.Equal((booking.StartUtc, booking.EndUtc), (stored.BookingStartUtc, stored.BookingEndUtc));
        Assert.Equal(actors.Driver.Id, stored.DriverId);
    }

    [Fact]
    public async Task The_description_is_trimmed_and_is_the_first_message()
    {
        var (actors, bookings) = await ArrangeAsync();

        var response = await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(
            FileUrl(bookings[BookingStatus.Ended].Id), new ComplaintRequest(ComplaintCategory.Safety, "  Éclairage en panne  "));

        var dto = (await response.Content.ReadFromJsonAsync<ComplaintDto>())!;
        Assert.Equal("Éclairage en panne", dto.Description);
        var first = Assert.Single(dto.Messages);
        Assert.Equal((AuthorRole.Driver, "Sami Ben Ali", "Éclairage en panne"), (first.AuthorRole, first.AuthorName, first.Text));
        Assert.Null(dto.Payment);
    }

    [Fact]
    public async Task Another_drivers_booking_or_an_unknown_one_is_404()
    {
        var (actors, bookings) = await ArrangeAsync();
        var other = _api.CreateUserClient(actors.OtherDriver.Id);

        var theirs = await other.PostAsJsonAsync(FileUrl(bookings[BookingStatus.Ended].Id), Valid());
        var unknown = await other.PostAsJsonAsync(FileUrl(Guid.NewGuid()), Valid());

        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task One_non_final_complaint_per_booking_then_a_new_one_after_it_is_closed()
    {
        var (actors, bookings) = await ArrangeAsync();
        var booking = bookings[BookingStatus.Ended];
        var driver = _api.CreateUserClient(actors.Driver.Id);
        Assert.Equal(HttpStatusCode.Created, (await driver.PostAsJsonAsync(FileUrl(booking.Id), Valid())).StatusCode);

        var again = await driver.PostAsJsonAsync(FileUrl(booking.Id), Valid(ComplaintCategory.Other));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(FeedbackProblemTypes.ComplaintOpen, await TypeAsync(again));

        // Another booking is not blocked, and neither is this one once the first is final.
        Assert.Equal(HttpStatusCode.Created, (await driver.PostAsJsonAsync(FileUrl(bookings[BookingStatus.Upcoming].Id), Valid())).StatusCode);
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Complaints.Where(c => c.BookingId == booking.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, ComplaintStatus.Resolved));
        }

        Assert.Equal(HttpStatusCode.Created, (await driver.PostAsJsonAsync(FileUrl(booking.Id), Valid(ComplaintCategory.Other))).StatusCode);
        Assert.Equal(3, (await StoredAsync()).Count);
    }

    [Fact]
    public async Task Two_complaints_filed_at_once_store_one()
    {
        var (actors, bookings) = await ArrangeAsync();
        var driver = _api.CreateUserClient(actors.Driver.Id);
        var url = FileUrl(bookings[BookingStatus.Ended].Id);

        var responses = await Task.WhenAll(Enumerable.Range(1, 4).Select(_ => driver.PostAsJsonAsync(url, Valid())));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Single(await StoredAsync());
    }

    [Theory]
    [InlineData("", FeedbackProblemTypes.DescriptionLength)]
    [InlineData("         ", FeedbackProblemTypes.DescriptionLength)]
    [InlineData("trop peu",FeedbackProblemTypes.DescriptionLength)]
    public async Task A_description_under_ten_characters_is_400(string description, string code)
    {
        var (actors, bookings) = await ArrangeAsync();

        var response = await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(
            FileUrl(bookings[BookingStatus.Ended].Id), new ComplaintRequest(ComplaintCategory.Other, description));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await FieldErrorsAsync(response))["description"]);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task A_description_over_1000_characters_is_400_and_exactly_1000_is_accepted()
    {
        var (actors, bookings) = await ArrangeAsync();
        var driver = _api.CreateUserClient(actors.Driver.Id);

        var tooLong = await driver.PostAsJsonAsync(FileUrl(bookings[BookingStatus.Ended].Id), new ComplaintRequest(ComplaintCategory.Other, new string('a', 1001)));
        var exact = await driver.PostAsJsonAsync(FileUrl(bookings[BookingStatus.Ended].Id), new ComplaintRequest(ComplaintCategory.Other, new string('a', 1000)));

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(FeedbackProblemTypes.DescriptionLength, (await FieldErrorsAsync(tooLong))["description"]);
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Fact]
    public async Task An_unknown_category_is_400()
    {
        var (actors, bookings) = await ArrangeAsync();

        var response = await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(
            FileUrl(bookings[BookingStatus.Ended].Id), new ComplaintRequest((ComplaintCategory)99, "Une description valable."));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await FieldErrorsAsync(response)).ContainsKey("category"));
    }

    internal static async Task<string?> TypeAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }

    internal static async Task<Dictionary<string, string>> FieldErrorsAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = new Dictionary<string, string>();
        foreach (var field in json.RootElement.GetProperty("errors").EnumerateObject())
        {
            errors[field.Name] = field.Value.ValueKind == JsonValueKind.Array ? field.Value[0].GetString()! : field.Value.GetString()!;
        }

        return errors;
    }
}
