using System.Net;
using System.Net.Http.Json;
using Parkiny.Shared.Core;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// Access to M2's Driver endpoints (004 contracts/api.md "Access"; FR-023, SC-007), as the shared
/// authorization matrix does for 001–003: only an active Driver gets in; anonymous 401, suspended
/// <c>403 account_suspended</c>, any other role <c>403 forbidden</c>; every change needs the CSRF header.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookingsAuthorizationTests : IDisposable
{
    public enum Caller { Anonymous, Onboarding, Driver, ParkingOwner, Administrator, Suspended }

    private sealed record Context(TestParking Parking, Guid VehicleId, Guid BookingId);

    private sealed record Endpoint(string Method, Func<Context, string> Path, Func<Context, object?> Body, HttpStatusCode Success);

    private static readonly Dictionary<string, Endpoint> Endpoints = new()
    {
        ["GET /api/bookings/search"] = new("GET", _ => "/api/bookings/search?" + SlotQuery(Tomorrow) + "&lat=36.8381&lng=10.2386", _ => null, HttpStatusCode.OK),
        ["GET /api/bookings/parkings/{id}"] = new("GET", c => $"/api/bookings/parkings/{c.Parking.Id}?{SlotQuery(Tomorrow)}", _ => null, HttpStatusCode.OK),
        ["POST /api/bookings"] = new("POST", _ => "/api/bookings", c => Request(c.Parking.Id, c.Parking.Space("A02").Id, c.VehicleId), HttpStatusCode.Created),
        ["GET /api/bookings/mine"] = new("GET", _ => "/api/bookings/mine", _ => null, HttpStatusCode.OK),
        ["GET /api/bookings/{id}"] = new("GET", c => $"/api/bookings/{c.BookingId}", _ => null, HttpStatusCode.OK),
        ["GET /api/bookings/{id}/qr.svg"] = new("GET", c => $"/api/bookings/{c.BookingId}/qr.svg", _ => null, HttpStatusCode.OK),
        ["POST /api/bookings/{id}/cancel"] = new("POST", c => $"/api/bookings/{c.BookingId}/cancel", _ => null, HttpStatusCode.OK),
    };

    public static TheoryData<string> EndpointNames => new(Endpoints.Keys);

    public static TheoryData<string> ChangeNames => new(Endpoints.Where(e => e.Value.Method != "GET").Select(e => e.Key));

    private readonly ParkinyApiFactory _api;

    public BookingsAuthorizationTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    [Theory]
    [MemberData(nameof(EndpointNames))]
    public async Task Only_an_active_driver_gets_in(string name)
    {
        var endpoint = Endpoints[name];
        var mismatches = new List<string>();
        foreach (var caller in Enum.GetValues<Caller>())
        {
            var (client, context) = await ArrangeAsync(caller);
            var response = await SendAsync(client, endpoint, context);
            var (status, type) = caller switch
            {
                Caller.Driver => (endpoint.Success, (string?)null),
                Caller.Anonymous => (HttpStatusCode.Unauthorized, null),
                Caller.Suspended => (HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended),
                _ => (HttpStatusCode.Forbidden, ProblemTypes.Forbidden),
            };

            var actual = type is null ? null : await ProblemTypeAsync(response);
            if (response.StatusCode != status || actual != type)
            {
                mismatches.Add($"{caller}: expected {(int)status} {type}, got {(int)response.StatusCode} {actual}");
            }
        }

        Assert.True(mismatches.Count == 0, $"{name}:\n" + string.Join("\n", mismatches));
    }

    [Theory]
    [MemberData(nameof(ChangeNames))]
    public async Task Without_the_csrf_header_a_driver_gets_403(string name)
    {
        var (_, context, driverId) = await ArrangeDriverAsync(Caller.Driver);

        var response = await SendAsync(_api.CreateUserClient(driverId, csrf: false), Endpoints[name], context);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<(HttpClient Client, Context Context)> ArrangeAsync(Caller caller)
    {
        if (caller is Caller.Anonymous or Caller.Onboarding)
        {
            var (_, context, _) = await ArrangeDriverAsync(Caller.Driver);
            return (caller == Caller.Anonymous
                ? _api.CreateAnonymousClient()
                : _api.CreateOnboardingClient("google-m2-" + Guid.NewGuid().ToString("N")), context);
        }

        var (client, own, _) = await ArrangeDriverAsync(caller);
        return (client, own);
    }

    /// <summary>A parking, and a caller with a vehicle and an upcoming booking of their own (on space A01).</summary>
    private async Task<(HttpClient Client, Context Context, Guid UserId)> ArrangeDriverAsync(Caller caller)
    {
        Role[] roles = caller switch
        {
            Caller.ParkingOwner => [Role.ParkingOwner],
            Caller.Administrator => [Role.Administrator],
            Caller.Suspended => [Role.Driver, Role.ParkingOwner, Role.Administrator],
            _ => [Role.Driver],
        };
        var userId = await _api.SeedUserAsync(roles, caller == Caller.Suspended ? UserStatus.Suspended : UserStatus.Active);
        var driver = await _api.AddVehiclesAsync(userId, "123TU4567");
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(2, 10), Utc(2, 11));
        return (_api.CreateUserClient(userId), new Context(parking, driver.VehicleIds[0], booking.Id), userId);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, Endpoint endpoint, Context context)
    {
        var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), endpoint.Path(context));
        if (endpoint.Body(context) is { } body)
        {
            request.Content = JsonContent.Create(body);
        }

        return client.SendAsync(request);
    }
}
