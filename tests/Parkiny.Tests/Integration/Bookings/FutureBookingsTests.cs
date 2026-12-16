using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// M2's real future-bookings check behind M1's builder (004 T055, T056, US6; FR-022, FR-022a, D7): a
/// space with an upcoming or current booking can't be removed (<c>spaces_booked</c>) nor turned « Hors
/// service » (<c>spaces_booked_out_of_service</c>, listing each booking's space and local times); past
/// and cancelled bookings don't count; a booking and a « Hors service » save racing on the same space
/// never both succeed (shared space locks). Now is Monday 12:00 in Tunis.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FutureBookingsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public FutureBookingsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql) { RealFutureBookings = true, BookingPermitsPerMinute = 1000 };
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private sealed record Setup(TestParking Parking, SeededDriver Driver, HttpClient Owner, string LayoutPath, LevelLayout Layout)
    {
        public LevelLayout With(string code, Func<SpaceDto, SpaceDto?> change) => Layout with
        {
            Spaces = Layout.Spaces.Select(s => s.Code == code ? change(s) : s).OfType<SpaceDto>().ToList(),
        };
    }

    private async Task<Setup> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1", "222TU2"]);
        var client = _api.CreateUserClient(owner);
        var path = $"/api/builder/parkings/{parking.Id}/levels/{parking.Spaces[0].LevelId}/layout";
        var layout = (await client.GetFromJsonAsync<LevelLayout>(path))!;
        return new Setup(parking, driver, client, path, layout);
    }

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, string type)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
        return doc.RootElement;
    }

    private async Task<bool> OutOfServiceAsync(Guid spaceId)
    {
        await using var db = _sql.CreateBuilderDbContext();
        return (await db.Spaces.AsNoTracking().SingleAsync(s => s.Id == spaceId)).OutOfService;
    }

    [Fact]
    public async Task Turning_a_booked_space_out_of_service_lists_its_bookings_and_changes_nothing()
    {
        var setup = await ArrangeAsync();
        var a01 = setup.Parking.Space("A01");
        await _api.SeedBookingAsync(setup.Parking, a01, setup.Driver, Utc(2, 9), Utc(2, 11));
        await _api.SeedBookingAsync(setup.Parking, a01, setup.Driver, Utc(0, 11), Utc(0, 13), vehicle: 1); // current
        await _api.SeedBookingAsync(setup.Parking, a01, setup.Driver, Utc(-1, 9), Utc(-1, 11)); // past
        await _api.SeedBookingAsync(setup.Parking, a01, setup.Driver, Utc(3, 9), Utc(3, 11), BookingState.Cancelled);

        var response = await setup.Owner.PutAsJsonAsync(setup.LayoutPath, setup.With("A01", s => s with { OutOfService = true }));

        var problem = await ProblemAsync(response, BookingProblemTypes.SpacesBookedOutOfService);
        var bookings = problem.GetProperty("bookings").Deserialize<List<BookedSlotDto>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(
            [new BookedSlotDto("A01", "2026-12-14T11:00", "2026-12-14T13:00"), new BookedSlotDto("A01", "2026-12-16T09:00", "2026-12-16T11:00")],
            bookings);
        Assert.False(await OutOfServiceAsync(a01.Id));
    }

    [Fact]
    public async Task A_space_with_only_past_or_cancelled_bookings_can_be_turned_out_of_service()
    {
        var setup = await ArrangeAsync();
        var a01 = setup.Parking.Space("A01");
        await _api.SeedBookingAsync(setup.Parking, a01, setup.Driver, Utc(-1, 9), Utc(-1, 11));
        await _api.SeedBookingAsync(setup.Parking, a01, setup.Driver, Utc(3, 9), Utc(3, 11), BookingState.Cancelled);

        var response = await setup.Owner.PutAsJsonAsync(setup.LayoutPath, setup.With("A01", s => s with { OutOfService = true }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await OutOfServiceAsync(a01.Id));
    }

    [Fact]
    public async Task After_the_owner_cancels_the_booking_the_space_can_be_turned_out_of_service()
    {
        var setup = await ArrangeAsync();
        var a01 = setup.Parking.Space("A01");
        var booking = await _api.SeedBookingAsync(setup.Parking, a01, setup.Driver, Utc(2, 9), Utc(2, 11));
        await ProblemAsync(
            await setup.Owner.PutAsJsonAsync(setup.LayoutPath, setup.With("A01", s => s with { OutOfService = true })),
            BookingProblemTypes.SpacesBookedOutOfService);

        Assert.Equal(HttpStatusCode.OK, (await setup.Owner.PostAsJsonAsync($"/api/bookings/owner/{booking.Id}/cancel", new OwnerCancelRequest("Travaux"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await setup.Owner.PutAsJsonAsync(setup.LayoutPath, setup.With("A01", s => s with { OutOfService = true }))).StatusCode);
    }

    [Fact]
    public async Task Other_edits_of_a_booked_space_are_allowed()
    {
        var setup = await ArrangeAsync();
        await _api.SeedBookingAsync(setup.Parking, setup.Parking.Space("A01"), setup.Driver, Utc(2, 9), Utc(2, 11));

        var response = await setup.Owner.PutAsJsonAsync(setup.LayoutPath, setup.With("A01", s => s with { Code = "A11" }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Removing_a_booked_space_or_its_level_is_refused_with_the_real_check()
    {
        var setup = await ArrangeAsync();
        await _api.SeedBookingAsync(setup.Parking, setup.Parking.Space("A02"), setup.Driver, Utc(2, 9), Utc(2, 11));

        var removed = await ProblemAsync(
            await setup.Owner.PutAsJsonAsync(setup.LayoutPath, setup.With("A02", _ => null)), BuilderProblemTypes.SpacesBooked);
        Assert.Equal(["A02"], removed.GetProperty("codes").EnumerateArray().Select(c => c.GetString()));

        var level = await ProblemAsync(
            await setup.Owner.DeleteAsync($"/api/builder/parkings/{setup.Parking.Id}/levels/{setup.Parking.Spaces[0].LevelId}"),
            BuilderProblemTypes.SpacesBooked);
        Assert.Equal(["A02"], level.GetProperty("codes").EnumerateArray().Select(c => c.GetString()));
    }

    [Fact]
    public async Task Unpublishing_is_refused_while_a_booking_is_ahead_and_allowed_once_it_has_ended()
    {
        var setup = await ArrangeAsync();
        await _api.SeedBookingAsync(setup.Parking, setup.Parking.Space("A01"), setup.Driver, Utc(1, 9), Utc(1, 11));
        var unpublish = $"/api/builder/parkings/{setup.Parking.Id}/unpublish";

        await ProblemAsync(await setup.Owner.PostAsync(unpublish, null), BuilderProblemTypes.HasFutureBookings);

        _api.Clock.Set(new DateTimeOffset(Utc(1, 11, 1), TimeSpan.Zero)); // a no-show after its end doesn't count
        Assert.Equal(HttpStatusCode.OK, (await setup.Owner.PostAsync(unpublish, null)).StatusCode);
    }

    [Fact]
    public async Task A_booking_and_an_out_of_service_save_on_the_same_space_never_both_succeed()
    {
        for (var round = 0; round < 5; round++)
        {
            var setup = await ArrangeAsync();
            var a01 = setup.Parking.Space("A01");
            var driverClient = _api.CreateUserClient(setup.Driver.Id);
            var layout = setup.With("A01", s => s with { OutOfService = true });

            var book = driverClient.PostAsJsonAsync("/api/bookings", Request(setup.Parking.Id, a01.Id, setup.Driver.VehicleIds[0]));
            var save = setup.Owner.PutAsJsonAsync(setup.LayoutPath, layout);
            await Task.WhenAll(book, save);

            var booked = (await book).StatusCode == HttpStatusCode.Created;
            var saved = (await save).StatusCode == HttpStatusCode.OK;
            Assert.True(booked ^ saved, $"Round {round}: booked={booked}, out of service saved={saved}.");
            Assert.Equal(saved, await OutOfServiceAsync(a01.Id));
        }
    }
}
