using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// Authorization matrix (tasks.md T068, SC-004): every endpoint of contracts/api.md called by each kind
/// of caller: anonymous, onboarding, Driver, Parking Owner, Administrator and a suspended user holding
/// all three roles (so suspension is the only reason to refuse). Allowed callers get the endpoint's
/// success status with a valid request; refused ones get 401 (anonymous), 403 <c>account_suspended</c>
/// (suspended) or 403 <c>forbidden</c> (anyone else).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AuthorizationMatrixTests(SqlServerFixture sql) : IDisposable
{
    public enum Caller { Anonymous, Onboarding, Driver, ParkingOwner, Administrator, Suspended }

    private static readonly Caller[] Everyone = Enum.GetValues<Caller>();
    private static readonly Caller[] NotSuspended = [Caller.Anonymous, Caller.Onboarding, Caller.Driver, Caller.ParkingOwner, Caller.Administrator];
    private static readonly Caller[] Onboarded = [Caller.Driver, Caller.ParkingOwner, Caller.Administrator];

    /// <summary>The caller's ids for one row: the caller itself, one of its vehicles, and another user to administer.</summary>
    private sealed record Context(Caller Caller, Guid? UserId, IReadOnlyList<Role> Roles, Guid VehicleId, Guid TargetId);

    private sealed record Endpoint(
        string Method,
        Func<Context, string> Path,
        Func<Context, object?> Body,
        HttpStatusCode Success,
        Caller[] Allowed);

    private static readonly Dictionary<string, Endpoint> Endpoints = new()
    {
        ["GET /bff/login"] = new("GET", _ => "/bff/login?returnUrl=%2F", _ => null, HttpStatusCode.Redirect, NotSuspended),
        ["POST /bff/logout"] = new("POST", _ => "/bff/logout", _ => null, HttpStatusCode.NoContent, Everyone),
        ["GET /bff/user"] = new("GET", _ => "/bff/user", _ => null, HttpStatusCode.OK, Everyone),
        ["POST /api/core/onboarding"] = new("POST", _ => "/api/core/onboarding", _ => new { roles = new[] { "Driver" } }, HttpStatusCode.Created, [Caller.Onboarding]),
        ["GET /api/core/me"] = new("GET", _ => "/api/core/me", _ => null, HttpStatusCode.OK, Onboarded),
        ["PUT /api/core/me"] = new("PUT", _ => "/api/core/me", _ => new { displayName = "Matrix User", phone = (string?)null }, HttpStatusCode.OK, Onboarded),
        ["POST /api/core/me/roles"] = new("POST", _ => "/api/core/me/roles",
            c => new { role = c.Roles.Contains(Role.Driver) ? "ParkingOwner" : "Driver" }, HttpStatusCode.OK, Onboarded),
        ["GET /api/core/me/vehicles"] = new("GET", _ => "/api/core/me/vehicles", _ => null, HttpStatusCode.OK, [Caller.Driver]),
        ["POST /api/core/me/vehicles"] = new("POST", _ => "/api/core/me/vehicles", _ => new { plate = "MATRIX1", type = "Car" }, HttpStatusCode.Created, [Caller.Driver]),
        ["PUT /api/core/me/vehicles/{id}"] = new("PUT", c => $"/api/core/me/vehicles/{c.VehicleId}", _ => new { plate = "MATRIX2", type = "Van" }, HttpStatusCode.OK, [Caller.Driver]),
        ["DELETE /api/core/me/vehicles/{id}"] = new("DELETE", c => $"/api/core/me/vehicles/{c.VehicleId}", _ => null, HttpStatusCode.NoContent, [Caller.Driver]),
        ["GET /api/core/admin/users"] = new("GET", _ => "/api/core/admin/users?search=&page=1&pageSize=25", _ => null, HttpStatusCode.OK, [Caller.Administrator]),
        ["PUT /api/core/admin/users/{id}/roles"] = new("PUT", c => $"/api/core/admin/users/{c.TargetId}/roles",
            _ => new { roles = new[] { "Driver", "ParkingOwner" } }, HttpStatusCode.OK, [Caller.Administrator]),
        ["POST /api/core/admin/users/{id}/suspend"] = new("POST", c => $"/api/core/admin/users/{c.TargetId}/suspend", _ => null, HttpStatusCode.OK, [Caller.Administrator]),
        ["POST /api/core/admin/users/{id}/reactivate"] = new("POST", c => $"/api/core/admin/users/{c.TargetId}/reactivate", _ => null, HttpStatusCode.OK, [Caller.Administrator]),
    };

    public static TheoryData<string> EndpointNames => new(Endpoints.Keys);

    /// <summary>The CSRF rule applies to every <c>/api</c> endpoint and to the logout.</summary>
    public static TheoryData<string> CsrfEndpointNames => new(Endpoints.Keys.Where(k => k.Contains(" /api/") || k == "POST /bff/logout"));

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Theory]
    [MemberData(nameof(EndpointNames))]
    public async Task Each_caller_gets_exactly_the_access_the_contract_gives(string name)
    {
        var endpoint = Endpoints[name];
        var mismatches = new List<string>();

        foreach (var caller in Everyone)
        {
            var (client, context) = await ArrangeAsync(caller);
            var response = await SendAsync(client, endpoint, context);
            var (status, type) = Expected(endpoint, caller);

            var actualType = type is null ? null : await ProblemTypeAsync(response);
            if (response.StatusCode != status || actualType != type)
            {
                mismatches.Add($"{caller}: expected {(int)status} {type}, got {(int)response.StatusCode} {actualType} {await response.Content.ReadAsStringAsync()}");
            }
        }

        Assert.True(mismatches.Count == 0, $"{name}:\n" + string.Join("\n", mismatches));
    }

    [Theory]
    [MemberData(nameof(CsrfEndpointNames))]
    public async Task Without_the_csrf_header_even_an_administrator_driver_owner_gets_403(string name)
    {
        var endpoint = Endpoints[name];
        var (_, context) = await ArrangeAsync(Caller.Administrator, roles: [Role.Driver, Role.ParkingOwner, Role.Administrator]);
        var client = _api.CreateUserClient(context.UserId!.Value, csrf: false);

        var response = await SendAsync(client, endpoint, context);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public void The_matrix_covers_every_endpoint_of_the_contract()
    {
        // contracts/api.md: 3 BFF + 1 onboarding + 3 profile + 4 vehicles + 4 administration.
        Assert.Equal(15, Endpoints.Count);
    }

    private static (HttpStatusCode Status, string? Type) Expected(Endpoint endpoint, Caller caller) =>
        endpoint.Allowed.Contains(caller) ? (endpoint.Success, null)
        : caller == Caller.Anonymous ? (HttpStatusCode.Unauthorized, null)
        : caller == Caller.Suspended ? (HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended)
        : (HttpStatusCode.Forbidden, ProblemTypes.Forbidden);

    private async Task<(HttpClient Client, Context Context)> ArrangeAsync(Caller caller, IReadOnlyList<Role>? roles = null)
    {
        var target = await _api.SeedUserAsync([Role.Driver]);
        roles ??= caller switch
        {
            Caller.Driver => [Role.Driver],
            Caller.ParkingOwner => [Role.ParkingOwner],
            Caller.Administrator => [Role.Administrator],
            Caller.Suspended => [Role.Driver, Role.ParkingOwner, Role.Administrator],
            _ => [],
        };

        if (caller is Caller.Anonymous)
        {
            return (_api.CreateAnonymousClient(), new Context(caller, null, roles, Guid.NewGuid(), target));
        }

        if (caller is Caller.Onboarding)
        {
            var subject = "google-matrix-" + Guid.NewGuid().ToString("N");
            return (_api.CreateOnboardingClient(subject), new Context(caller, null, roles, Guid.NewGuid(), target));
        }

        var status = caller == Caller.Suspended ? UserStatus.Suspended : UserStatus.Active;
        var userId = await _api.SeedUserAsync(roles, status);
        var vehicleId = await SeedVehicleAsync(userId);
        return (_api.CreateUserClient(userId), new Context(caller, userId, roles, vehicleId, target));
    }

    /// <summary>Every signed-in caller owns a vehicle, so a vehicle call fails only for lack of rights.</summary>
    private async Task<Guid> SeedVehicleAsync(Guid userId)
    {
        var id = Guid.NewGuid();
        await using var db = sql.CreateDbContext();
        db.Vehicles.Add(new Vehicle { Id = id, UserId = userId, Plate = "SEEDED1", Type = VehicleType.Car, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return id;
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

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }
}
