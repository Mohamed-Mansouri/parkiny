using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.ParkingBuilder;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// Authorization matrix (001 tasks.md T068, SC-004; 002 tasks.md T079, SC-002; 003 tasks.md T059, SC-005):
/// every endpoint of 001's, 002's and 003's contracts/api.md called by each kind of caller: anonymous, onboarding, Driver, Parking
/// Owner, Administrator and a suspended user holding all three roles (so suspension is the only reason to
/// refuse). Allowed callers get the endpoint's success status with a valid request; refused ones get 401
/// (anonymous), 403 <c>account_suspended</c> (suspended) or 403 <c>forbidden</c> (anyone else). For the
/// builder's endpoints every signed-in caller owns the parking in the state the endpoint needs, so a
/// refusal comes only from the rights; another Owner's or an archived parking is <c>404 not_found</c>.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AuthorizationMatrixTests(SqlServerFixture sql) : IDisposable
{
    public enum Caller { Anonymous, Onboarding, Driver, ParkingOwner, Administrator, Suspended }

    private static readonly Caller[] Everyone = Enum.GetValues<Caller>();
    private static readonly Caller[] NotSuspended = [Caller.Anonymous, Caller.Onboarding, Caller.Driver, Caller.ParkingOwner, Caller.Administrator];
    private static readonly Caller[] Onboarded = [Caller.Driver, Caller.ParkingOwner, Caller.Administrator];

    /// <summary>
    /// The caller's ids for one row: the caller itself, one of its vehicles, another user to administer,
    /// and for a builder endpoint a parking (owned by the caller when signed in) with two levels, the first
    /// holding an in-service space and an entrance.
    /// </summary>
    private sealed record Context(Caller Caller, Guid? UserId, IReadOnlyList<Role> Roles, Guid VehicleId, Guid TargetId, SeededParking? Parking = null)
    {
        public string ParkingPath => $"/api/builder/parkings/{Parking!.Id}";

        public Guid Level(int index) => Parking!.LevelIds[index];
    }

    /// <summary>
    /// An endpoint; <paramref name="Parking"/> is the state of the parking a builder endpoint needs, and
    /// <paramref name="Image"/> puts an image on its first level (003). A body that is an
    /// <see cref="HttpContent"/> (a multipart form) is sent as it is, anything else as JSON.
    /// </summary>
    private sealed record Endpoint(
        string Method,
        Func<Context, string> Path,
        Func<Context, object?> Body,
        HttpStatusCode Success,
        Caller[] Allowed,
        ParkingStatus? Parking = null,
        bool Image = false);

    private static readonly Caller[] Owners = [Caller.ParkingOwner];

    private static readonly Caller[] Drivers = [Caller.Driver];
    private static readonly Caller[] Admins = [Caller.Administrator];

    private static readonly Guid UnknownId = Guid.Parse("00000000-0000-0000-0000-00000000f005");

    private static readonly object ParkingBody = new
    {
        name = "Parking Matrix",
        address = "Avenue Habib Bourguiba, Tunis",
        latitude = 36.8, longitude = 10.18,
        alwaysOpen = true,
        periods = Array.Empty<object>(),
    };

    private static readonly object EmptyLayout = new
    {
        zones = Array.Empty<object>(), spaces = Array.Empty<object>(), aisles = Array.Empty<object>(), entrances = Array.Empty<object>(),
    };

    /// <summary>A multipart form with one JPEG part named <paramref name="part"/>, plus the copy's size for a detection.</summary>
    private static MultipartFormDataContent Form(string part, bool withSize = false)
    {
        var file = new ByteArrayContent(TestImages.Jpeg(800, 450));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
        var form = new MultipartFormDataContent { { file, part, "image.jpg" } };
        if (withSize)
        {
            form.Add(new StringContent("800"), "width");
            form.Add(new StringContent("450"), "height");
        }

        return form;
    }

    private static string RatesPath(Context c) => $"/api/payments/owner/parkings/{c.Parking!.Id}/rates";

    private static string PriceSuggestionsPath(Context c) => $"/api/payments/owner/parkings/{c.Parking!.Id}/price-suggestions";

    private static string AnalysisPath(Context c) => $"/api/feedback/owner/parkings/{c.Parking!.Id}/analysis";

    private static string ImagePath(Context c) => $"{c.ParkingPath}/levels/{c.Level(0)}/image";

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

        // 002 Parking Builder: policy ParkingOwner on every endpoint (contracts/api.md "Access").
        ["GET /api/builder/parkings"] = new("GET", _ => "/api/builder/parkings", _ => null, HttpStatusCode.OK, Owners),
        ["POST /api/builder/parkings"] = new("POST", _ => "/api/builder/parkings",
            _ => new { name = "Parking Matrix", address = "Avenue Habib Bourguiba, Tunis", latitude = (decimal?)null, longitude = (decimal?)null,
                       alwaysOpen = true, periods = Array.Empty<object>(), firstLevelName = "Niveau 0" },
            HttpStatusCode.Created, Owners),
        ["GET /api/builder/parkings/{id}"] = new("GET", c => c.ParkingPath, _ => null, HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["PUT /api/builder/parkings/{id}"] = new("PUT", c => c.ParkingPath, _ => ParkingBody, HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["POST /api/builder/parkings/{id}/publish"] = new("POST", c => c.ParkingPath + "/publish", _ => null, HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["POST /api/builder/parkings/{id}/unpublish"] = new("POST", c => c.ParkingPath + "/unpublish", _ => null, HttpStatusCode.OK, Owners, ParkingStatus.Published),
        ["DELETE /api/builder/parkings/{id}"] = new("DELETE", c => c.ParkingPath, _ => null, HttpStatusCode.NoContent, Owners, ParkingStatus.Draft),
        ["POST /api/builder/parkings/{id}/levels"] = new("POST", c => c.ParkingPath + "/levels", _ => new { name = "Niveau 2" },
            HttpStatusCode.Created, Owners, ParkingStatus.Draft),
        ["PUT /api/builder/parkings/{id}/levels/{levelId}"] = new("PUT", c => $"{c.ParkingPath}/levels/{c.Level(1)}", _ => new { name = "Sous-sol" },
            HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["PUT /api/builder/parkings/{id}/levels/order"] = new("PUT", c => c.ParkingPath + "/levels/order",
            c => new { levelIds = new[] { c.Level(1), c.Level(0) } }, HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["DELETE /api/builder/parkings/{id}/levels/{levelId}"] = new("DELETE", c => $"{c.ParkingPath}/levels/{c.Level(1)}", _ => null,
            HttpStatusCode.NoContent, Owners, ParkingStatus.Draft),
        ["GET /api/builder/parkings/{id}/levels/{levelId}/layout"] = new("GET", c => $"{c.ParkingPath}/levels/{c.Level(0)}/layout", _ => null,
            HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["PUT /api/builder/parkings/{id}/levels/{levelId}/layout"] = new("PUT", c => $"{c.ParkingPath}/levels/{c.Level(1)}/layout", _ => EmptyLayout,
            HttpStatusCode.OK, Owners, ParkingStatus.Draft),

        // 003 AI space detection: policy ParkingOwner on every endpoint (contracts/api.md "Access").
        ["PUT /api/builder/parkings/{id}/levels/{levelId}/image"] = new("PUT", ImagePath, _ => Form("file"),
            HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["GET /api/builder/parkings/{id}/levels/{levelId}/image"] = new("GET", ImagePath, _ => null,
            HttpStatusCode.OK, Owners, ParkingStatus.Draft, Image: true),
        ["GET /api/builder/parkings/{id}/levels/{levelId}/image/info"] = new("GET", c => ImagePath(c) + "/info", _ => null,
            HttpStatusCode.OK, Owners, ParkingStatus.Draft, Image: true),
        ["PUT /api/builder/parkings/{id}/levels/{levelId}/image/placement"] = new("PUT", c => ImagePath(c) + "/placement",
            _ => new ImagePlacementDto(1200, 700, 2, 87.1, false), HttpStatusCode.OK, Owners, ParkingStatus.Draft, Image: true),
        ["DELETE /api/builder/parkings/{id}/levels/{levelId}/image"] = new("DELETE", ImagePath, _ => null,
            HttpStatusCode.NoContent, Owners, ParkingStatus.Draft, Image: true),
        ["GET /api/builder/detection"] = new("GET", _ => "/api/builder/detection", _ => null, HttpStatusCode.OK, Owners),
        ["POST /api/builder/parkings/{id}/levels/{levelId}/image/detect"] = new("POST", c => ImagePath(c) + "/detect", _ => Form("copy", withSize: true),
            HttpStatusCode.OK, Owners, ParkingStatus.Draft, Image: true),

        // 005 M3 « Tarifs » (US1): policy ParkingOwner, the caller's parking only (contracts/api.md "Access").
        ["GET /api/payments/owner/parkings/{id}/rates"] = new("GET", RatesPath, _ => null, HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["PUT /api/payments/owner/parkings/{id}/rates"] = new("PUT", RatesPath,
            _ => new { rates = new[] { new { type = "Standard", hourlyMillimes = (int?)2500 } } }, HttpStatusCode.OK, Owners, ParkingStatus.Draft),

        // 008 M3 AI price suggestion (US1): policy ParkingOwner, the caller's parking only. The matrix parking has no rate, so a run
        // reaches 422 no_rate; apply and ignore use an unknown suggestion id (404); the real successes are in PriceSuggestionEndpointsTests.
        ["GET /api/payments/owner/parkings/{id}/price-suggestions"] = new("GET", PriceSuggestionsPath, _ => null, HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["POST /api/payments/owner/parkings/{id}/price-suggestions"] = new("POST", PriceSuggestionsPath, _ => null,
            HttpStatusCode.UnprocessableEntity, Owners, ParkingStatus.Draft),
        ["POST /api/payments/owner/price-suggestions/{id}/apply"] = new("POST", _ => $"/api/payments/owner/price-suggestions/{UnknownId}/apply",
            _ => null, HttpStatusCode.NotFound, Owners),
        ["POST /api/payments/owner/price-suggestions/{id}/ignore"] = new("POST", _ => $"/api/payments/owner/price-suggestions/{UnknownId}/ignore",
            _ => null, HttpStatusCode.NotFound, Owners),

        // 005 M3 payment (US3): policy Driver, the caller's own booking or payment only. The ids are unknown, so a Driver
        // reaches the endpoint and gets 404 not_found (the success of a valid call is in PaymentFlowTests); every other
        // caller is refused by the policy before that.
        ["POST /api/payments/bookings/{id}/start"] = new("POST", _ => $"/api/payments/bookings/{UnknownId}/start",
            _ => new { language = "fr" }, HttpStatusCode.NotFound, Drivers),
        ["GET /api/payments/bookings/{id}/pay"] = new("GET", _ => $"/api/payments/bookings/{UnknownId}/pay", _ => null, HttpStatusCode.NotFound, Drivers),
        ["GET /api/payments/return"] = new("GET", _ => $"/api/payments/return?paymentId={UnknownId}", _ => null, HttpStatusCode.NotFound, Drivers),
        ["GET /api/payments/simulator/{orderId}"] = new("GET", _ => "/api/payments/simulator/SIM-unknown", _ => null, HttpStatusCode.NotFound, Drivers),
        ["GET /api/payments/mine"] = new("GET", _ => "/api/payments/mine", _ => null, HttpStatusCode.OK, Drivers),
        ["GET /api/payments/{id}/receipt"] = new("GET", _ => $"/api/payments/{UnknownId}/receipt", _ => null, HttpStatusCode.NotFound, Drivers),
        ["POST /api/payments/simulator/{orderId}"] = new("POST", _ => "/api/payments/simulator/SIM-unknown",
            _ => new { decline = false }, HttpStatusCode.NotFound, Drivers),

        // 005 M3 earnings (US6): policy ParkingOwner, the caller's own parkings only.
        ["GET /api/payments/owner/earnings"] = new("GET", _ => "/api/payments/owner/earnings?year=2026", _ => null, HttpStatusCode.OK, Owners),

        // 005 M3 refunds (US5): policy Administrator.
        ["GET /api/payments/admin/failed-refunds"] = new("GET", _ => "/api/payments/admin/failed-refunds", _ => null, HttpStatusCode.OK, Admins),

        // 006 M4 reviews (Story A). #1 is for any signed-in, active, onboarded user (the fallback policy); the ids are unknown, so
        // it reaches 404 (the success is in ReviewEndpointsTests). #2–#6 are policy Driver: the unknown booking or review is 404.
        ["GET /api/feedback/parkings/{id}/reviews"] = new("GET", _ => $"/api/feedback/parkings/{UnknownId}/reviews", _ => null,
            HttpStatusCode.NotFound, Onboarded),
        ["GET /api/feedback/driver/reviews"] = new("GET", _ => "/api/feedback/driver/reviews", _ => null, HttpStatusCode.OK, Drivers),
        ["POST /api/feedback/driver/bookings/{id}/review"] = new("POST", _ => $"/api/feedback/driver/bookings/{UnknownId}/review",
            _ => new { stars = 5, comment = "Parfait" }, HttpStatusCode.NotFound, Drivers),
        ["PUT /api/feedback/driver/reviews/{id}"] = new("PUT", _ => $"/api/feedback/driver/reviews/{UnknownId}",
            _ => new { stars = 4, comment = "Bien" }, HttpStatusCode.NotFound, Drivers),
        ["DELETE /api/feedback/driver/reviews/{id}"] = new("DELETE", _ => $"/api/feedback/driver/reviews/{UnknownId}", _ => null,
            HttpStatusCode.NotFound, Drivers),
        ["GET /api/feedback/driver/booking-states"] = new("GET", _ => $"/api/feedback/driver/booking-states?ids={UnknownId}", _ => null,
            HttpStatusCode.OK, Drivers),

        // 006 M4 Owner reply (Story B): policy ParkingOwner; the review is unknown, so an Owner gets 404 (the success is in ReplyTests).
        ["GET /api/feedback/owner/parkings"] = new("GET", _ => "/api/feedback/owner/parkings", _ => null, HttpStatusCode.OK, Owners),
        ["PUT /api/feedback/owner/reviews/{id}/reply"] = new("PUT", _ => $"/api/feedback/owner/reviews/{UnknownId}/reply",
            _ => new { text = "Merci" }, HttpStatusCode.NotFound, Owners),

        // 009 M4 AI analysis of reviews: policy ParkingOwner, the caller's parking only. The matrix parking has no commented review, so the
        // POST reaches 422 not_enough_reviews; the successes are in ReviewAnalysisEndpointsTests and ReviewAnalysisAccessTests.
        ["GET /api/feedback/owner/parkings/{id}/analysis"] = new("GET", AnalysisPath, _ => null, HttpStatusCode.OK, Owners, ParkingStatus.Draft),
        ["POST /api/feedback/owner/parkings/{id}/analysis"] = new("POST", AnalysisPath, _ => null,
            HttpStatusCode.UnprocessableEntity, Owners, ParkingStatus.Draft),

        // 006 M4 complaints (Story C): the booking, parking or complaint is unknown, so each role gets 404 (the successes are in
        // ComplaintTests, ComplaintAccessTests and ComplaintStatusTests). #7–#10 policy Driver, #13–#15 ParkingOwner, #20–#23 Administrator.
        ["GET /api/feedback/driver/complaints"] = new("GET", _ => "/api/feedback/driver/complaints", _ => null, HttpStatusCode.OK, Drivers),
        ["POST /api/feedback/driver/bookings/{id}/complaints"] = new("POST", _ => $"/api/feedback/driver/bookings/{UnknownId}/complaints",
            _ => new { category = "Other", description = "Une description valable." }, HttpStatusCode.NotFound, Drivers),
        ["GET /api/feedback/driver/complaints/{id}"] = new("GET", _ => $"/api/feedback/driver/complaints/{UnknownId}", _ => null,
            HttpStatusCode.NotFound, Drivers),
        ["POST /api/feedback/driver/complaints/{id}/messages"] = new("POST", _ => $"/api/feedback/driver/complaints/{UnknownId}/messages",
            _ => new { text = "Bonjour" }, HttpStatusCode.NotFound, Drivers),
        ["GET /api/feedback/owner/parkings/{id}/complaints"] = new("GET", _ => $"/api/feedback/owner/parkings/{UnknownId}/complaints", _ => null,
            HttpStatusCode.NotFound, Owners),
        ["GET /api/feedback/owner/complaints/{id}"] = new("GET", _ => $"/api/feedback/owner/complaints/{UnknownId}", _ => null,
            HttpStatusCode.NotFound, Owners),
        ["POST /api/feedback/owner/complaints/{id}/messages"] = new("POST", _ => $"/api/feedback/owner/complaints/{UnknownId}/messages",
            _ => new { text = "Bonjour" }, HttpStatusCode.NotFound, Owners),
        // 006 M4 moderation (Story D): policy Administrator; the review is unknown, so an Administrator gets 404 (the successes are in ModerationTests).
        ["GET /api/feedback/admin/reviews"] = new("GET", _ => "/api/feedback/admin/reviews", _ => null, HttpStatusCode.OK, Admins),
        ["POST /api/feedback/admin/reviews/{id}/hide"] = new("POST", _ => $"/api/feedback/admin/reviews/{UnknownId}/hide",
            _ => new { reason = "Propos injurieux" }, HttpStatusCode.NotFound, Admins),
        ["POST /api/feedback/admin/reviews/{id}/restore"] = new("POST", _ => $"/api/feedback/admin/reviews/{UnknownId}/restore", _ => null,
            HttpStatusCode.NotFound, Admins),
        ["GET /api/feedback/admin/reviews/{id}/history"] = new("GET", _ => $"/api/feedback/admin/reviews/{UnknownId}/history", _ => null,
            HttpStatusCode.NotFound, Admins),
        ["GET /api/feedback/admin/complaints"] = new("GET", _ => "/api/feedback/admin/complaints", _ => null, HttpStatusCode.OK, Admins),
        ["GET /api/feedback/admin/complaints/{id}"] = new("GET", _ => $"/api/feedback/admin/complaints/{UnknownId}", _ => null,
            HttpStatusCode.NotFound, Admins),
        ["POST /api/feedback/admin/complaints/{id}/messages"] = new("POST", _ => $"/api/feedback/admin/complaints/{UnknownId}/messages",
            _ => new { text = "Bonjour" }, HttpStatusCode.NotFound, Admins),
        ["POST /api/feedback/admin/complaints/{id}/status"] = new("POST", _ => $"/api/feedback/admin/complaints/{UnknownId}/status",
            _ => new { status = "InProgress" }, HttpStatusCode.NotFound, Admins),
    };

    /// <summary>The builder endpoints that work on one parking.</summary>
    public static TheoryData<string> ParkingEndpointNames => new(Endpoints.Where(e => e.Value.Parking is not null).Select(e => e.Key));

    public static TheoryData<string> EndpointNames => new(Endpoints.Keys);

    /// <summary>The CSRF rule applies to every <c>/api</c> endpoint and to the logout.</summary>
    public static TheoryData<string> CsrfEndpointNames => new(Endpoints.Keys.Where(k => (k.Contains(" /api/") && k != GatewayReturn) || k == "POST /bff/logout"));

    /// <summary>The one /api call that needs no CSRF header (P-0136): the gateway's return is a navigation; see GatewayReturnCsrfTests.</summary>
    private const string GatewayReturn = "GET /api/payments/return";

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
            var (client, context) = await ArrangeAsync(caller, endpoint);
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
        var (_, context) = await ArrangeAsync(Caller.Administrator, endpoint, roles: [Role.Driver, Role.ParkingOwner, Role.Administrator]);
        var client = _api.CreateUserClient(context.UserId!.Value, csrf: false);

        var response = await SendAsync(client, endpoint, context);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// A Parking Owner calling a builder endpoint on another Owner's parking, or on their own archived
    /// parking, gets <c>404 not_found</c> and nothing changes (002 FR-004, FR-023; research.md B15).
    /// </summary>
    [Theory]
    [MemberData(nameof(ParkingEndpointNames))]
    public async Task Another_owners_or_an_archived_parking_is_not_found(string name)
    {
        var endpoint = Endpoints[name];
        var (client, own) = await ArrangeAsync(Caller.ParkingOwner, endpoint);
        var other = await _api.SeedUserAsync([Role.ParkingOwner]);
        var mismatches = new List<string>();

        foreach (var (label, parking) in new[]
                 {
                     ("another Owner's", await SeedBuilderParkingAsync(other, endpoint.Parking!.Value, endpoint.Image)),
                     ("archived", await SeedBuilderParkingAsync(own.UserId!.Value, ParkingStatus.Archived, endpoint.Image)),
                 })
        {
            var response = await SendAsync(client, endpoint, own with { Parking = parking });
            var type = await ProblemTypeAsync(response);
            if (response.StatusCode != HttpStatusCode.NotFound || type != ProblemTypes.NotFound)
            {
                mismatches.Add($"{label}: expected 404 not_found, got {(int)response.StatusCode} {type}");
            }
        }

        Assert.True(mismatches.Count == 0, $"{name}:\n" + string.Join("\n", mismatches));
    }

    [Fact]
    public void The_matrix_covers_every_endpoint_of_the_contract()
    {
        // 001 contracts/api.md: 3 BFF + 1 onboarding + 3 profile + 4 vehicles + 4 administration.
        // 002 contracts/api.md: 7 parkings + 4 levels + 2 layout.
        // 003 contracts/api.md: 5 level image + 2 detection.
        // 005 contracts/api.md: 2 rates + 5 payment (start, pay page, return, simulator page and choice) + 2 (receipt,
        // « Mes paiements ») + 1 (failed refunds) + 1 (earnings); the other
        // M3 endpoints come with their user stories.
        // 008 contracts/api.md: 4 price-suggestion calls (state, run, apply, ignore).
        // 009 contracts/api.md: 2 analysis calls (state, run).
        // 006 contracts/api.md: 6 review calls (the public list and the Driver's five); the rest come with Stories C and D; Story B adds 2 (the Owner's parkings and the reply).
        Assert.Equal(15 + 13 + 7 + 2 + 5 + 2 + 1 + 1 + 4 + 6 + 2 + 11 + 4 + 2, Endpoints.Count);
        Assert.Equal(13 + 7, Endpoints.Keys.Count(k => k.Contains(" /api/builder/", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A parking with two levels; the first holds an in-service space and an entrance, so it can be
    /// published, and with <paramref name="image"/> a level image (003).
    /// </summary>
    private async Task<SeededParking> SeedBuilderParkingAsync(Guid ownerId, ParkingStatus status, bool image = false)
    {
        var parking = await _api.SeedParkingAsync(ownerId, status, everPublished: null, "Niveau 0", "Niveau 1");
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");
        await _api.SeedEntranceAsync(parking.LevelIds[0]);
        if (image)
        {
            await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        }

        return parking;
    }

    private static (HttpStatusCode Status, string? Type) Expected(Endpoint endpoint, Caller caller) =>
        endpoint.Allowed.Contains(caller) ? (endpoint.Success, null)
        : caller == Caller.Anonymous ? (HttpStatusCode.Unauthorized, null)
        : caller == Caller.Suspended ? (HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended)
        : (HttpStatusCode.Forbidden, ProblemTypes.Forbidden);

    private async Task<(HttpClient Client, Context Context)> ArrangeAsync(Caller caller, Endpoint endpoint, IReadOnlyList<Role>? roles = null)
    {
        var (client, context) = await ArrangeCallerAsync(caller, roles);
        if (endpoint.Parking is not { } status)
        {
            return (client, context);
        }

        // Signed-in callers own the parking; anonymous and onboarding callers get someone else's.
        var owner = context.UserId ?? await _api.SeedUserAsync([Role.ParkingOwner]);
        return (client, context with { Parking = await SeedBuilderParkingAsync(owner, status, endpoint.Image) });
    }

    private async Task<(HttpClient Client, Context Context)> ArrangeCallerAsync(Caller caller, IReadOnlyList<Role>? roles)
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
        request.Content = endpoint.Body(context) switch
        {
            null => null,
            HttpContent content => content,
            var body => JsonContent.Create(body),
        };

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
