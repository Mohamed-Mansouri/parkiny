using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Core.Vehicles;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// <c>/api/core/me/vehicles</c> (tasks.md T055, contracts/api.md "My vehicles", FR-020–FR-024).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class VehicleEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private const string Path = "/api/core/me/vehicles";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Driver_with_no_vehicles_gets_an_empty_list()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);

        var vehicles = await _api.CreateUserClient(driver).GetFromJsonAsync<List<VehicleDto>>(Path);

        Assert.Empty(vehicles!);
    }

    [Fact]
    public async Task Create_stores_the_normalised_plate_and_returns_201()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);

        var response = await client.PostAsJsonAsync(Path, new { plate = "ab-123 cd", type = "Car" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<VehicleDto>())!;
        Assert.Equal("AB123CD", created.Plate);
        Assert.Equal(VehicleType.Car, created.Type);
        Assert.Equal($"{Path}/{created.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal([created], (await client.GetFromJsonAsync<List<VehicleDto>>(Path))!);

        await using var db = sql.CreateDbContext();
        var row = await db.Vehicles.SingleAsync(v => v.Id == created.Id);
        Assert.Equal(driver, row.UserId);
        Assert.Equal("AB123CD", row.Plate);
    }

    [Fact]
    public async Task Vehicle_json_has_the_contract_shape()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var response = await _api.CreateUserClient(driver).PostAsJsonAsync(Path, new { plate = "AB123", type = "Van" });

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(["id", "plate", "type"], doc.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Van", doc.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Same_plate_typed_differently_is_a_duplicate_409()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);
        await client.PostAsJsonAsync(Path, new { plate = "ab-123 cd", type = "Car" });

        var response = await client.PostAsJsonAsync(Path, new { plate = "AB123CD", type = "Van" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.DuplicatePlate, await ProblemTypeAsync(response));
        await using var db = sql.CreateDbContext();
        Assert.Equal(1, await db.Vehicles.CountAsync(v => v.UserId == driver));
    }

    [Fact]
    public async Task Tunisian_plate_is_stored_as_123TU4567_and_typed_again_is_a_duplicate()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);

        var created = await CreateAsync(client, "123 TU 4567", "Car");
        var again = await client.PostAsJsonAsync(Path, new { plate = "123tu4567", type = "Car" });

        Assert.Equal("123TU4567", created.Plate);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Arabic_tunisia_plate_is_stored_as_123TU4567_and_is_a_duplicate_of_the_latin_one()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);

        var created = await CreateAsync(client, "123 تونس 4567", "Car");
        var latin = await client.PostAsJsonAsync(Path, new { plate = "123 TU 4567", type = "Van" });

        Assert.Equal("123TU4567", created.Plate);
        Assert.Equal(HttpStatusCode.Conflict, latin.StatusCode);
        Assert.Equal(ProblemTypes.DuplicatePlate, await ProblemTypeAsync(latin));
        await using var db = sql.CreateDbContext();
        Assert.Equal(["123TU4567"], await db.Vehicles.Where(v => v.UserId == driver).Select(v => v.Plate).ToListAsync());
    }

    [Fact]
    public async Task Latin_tunisia_plate_then_arabic_one_is_also_a_duplicate()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);
        await CreateAsync(client, "123 TU 4567", "Car");

        var arabic = await client.PostAsJsonAsync(Path, new { plate = "123 تونس 4567", type = "Car" });

        Assert.Equal(HttpStatusCode.Conflict, arabic.StatusCode);
    }

    [Fact]
    public async Task Two_drivers_may_have_the_same_plate()
    {
        var first = await _api.SeedUserAsync([Role.Driver]);
        var second = await _api.SeedUserAsync([Role.Driver]);

        var a = await _api.CreateUserClient(first).PostAsJsonAsync(Path, new { plate = "FAMILY1", type = "Car" });
        var b = await _api.CreateUserClient(second).PostAsJsonAsync(Path, new { plate = "family-1", type = "Car" });

        Assert.Equal(HttpStatusCode.Created, a.StatusCode);
        Assert.Equal(HttpStatusCode.Created, b.StatusCode);
    }

    [Theory]
    [InlineData("A", "Car", "plate")]
    [InlineData("AB 123 !", "Car", "plate")]
    [InlineData("تونس", "Car", "plate")]
    [InlineData("123 تونس", "Car", "plate")]
    [InlineData("1234 تونس 4567", "Car", "plate")]
    [InlineData("AB123", "Truck", "type")]
    public async Task Invalid_values_return_400_and_create_nothing(string plate, string type, string field)
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(driver).PostAsJsonAsync(Path, new { plate, type });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal([field], doc.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        await using var db = sql.CreateDbContext();
        Assert.False(await db.Vehicles.AnyAsync(v => v.UserId == driver));
    }

    [Fact]
    public async Task Update_changes_plate_and_type()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);
        var created = await CreateAsync(client, "AB123", "Car");

        var response = await client.PutAsJsonAsync($"{Path}/{created.Id}", new { plate = "zz-999", type = "Motorcycle" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new VehicleDto(created.Id, "ZZ999", VehicleType.Motorcycle), await response.Content.ReadFromJsonAsync<VehicleDto>());
        Assert.Equal([new VehicleDto(created.Id, "ZZ999", VehicleType.Motorcycle)], (await client.GetFromJsonAsync<List<VehicleDto>>(Path))!);
    }

    [Fact]
    public async Task Update_keeping_the_same_plate_is_allowed_and_to_another_own_plate_is_409()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);
        var first = await CreateAsync(client, "AB123", "Car");
        await CreateAsync(client, "CD456", "Car");

        var same = await client.PutAsJsonAsync($"{Path}/{first.Id}", new { plate = "ab-123", type = "Van" });
        var clash = await client.PutAsJsonAsync($"{Path}/{first.Id}", new { plate = "cd 456", type = "Van" });

        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Equal(ProblemTypes.DuplicatePlate, await ProblemTypeAsync(clash));
        await using var db = sql.CreateDbContext();
        Assert.Equal("AB123", await db.Vehicles.Where(v => v.Id == first.Id).Select(v => v.Plate).SingleAsync());
    }

    [Fact]
    public async Task Delete_removes_the_vehicle_and_returns_204()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(driver);
        var created = await CreateAsync(client, "AB123", "Car");

        var response = await client.DeleteAsync($"{Path}/{created.Id}");
        var again = await client.DeleteAsync($"{Path}/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<List<VehicleDto>>(Path))!);
    }

    [Fact]
    public async Task Another_users_vehicle_is_not_found_and_unchanged()
    {
        var owner = await _api.SeedUserAsync([Role.Driver]);
        var other = await _api.SeedUserAsync([Role.Driver]);
        var vehicle = await CreateAsync(_api.CreateUserClient(owner), "AB123", "Car");
        var client = _api.CreateUserClient(other);

        var put = await client.PutAsJsonAsync($"{Path}/{vehicle.Id}", new { plate = "HACKED", type = "Van" });
        var delete = await client.DeleteAsync($"{Path}/{vehicle.Id}");
        var list = await client.GetFromJsonAsync<List<VehicleDto>>(Path);

        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(ProblemTypes.NotFound, await ProblemTypeAsync(put));
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Empty(list!);
        await using var db = sql.CreateDbContext();
        Assert.Equal("AB123", await db.Vehicles.Where(v => v.Id == vehicle.Id).Select(v => v.Plate).SingleAsync());
    }

    [Theory]
    [InlineData(Role.ParkingOwner)]
    [InlineData(Role.Administrator)]
    public async Task User_without_the_driver_role_gets_403(Role role)
    {
        var user = await _api.SeedUserAsync([role]);
        var client = _api.CreateUserClient(user);

        var get = await client.GetAsync(Path);
        var post = await client.PostAsJsonAsync(Path, new { plate = "AB123", type = "Car" });

        Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        await using var db = sql.CreateDbContext();
        Assert.False(await db.Vehicles.AnyAsync(v => v.UserId == user));
    }

    [Fact]
    public async Task Anonymous_gets_401_and_suspended_driver_gets_403()
    {
        var suspended = await _api.SeedUserAsync([Role.Driver], UserStatus.Suspended);

        var anonymous = await _api.CreateAnonymousClient().GetAsync(Path);
        var blocked = await _api.CreateUserClient(suspended).GetAsync(Path);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal(ProblemTypes.AccountSuspended, await ProblemTypeAsync(blocked));
    }

    [Fact]
    public async Task Vehicles_are_kept_when_the_driver_role_is_removed_and_come_back_unchanged()
    {
        var driver = await _api.SeedUserAsync([Role.Driver, Role.ParkingOwner]);
        var client = _api.CreateUserClient(driver);
        var a = await CreateAsync(client, "AB123", "Car");
        var b = await CreateAsync(client, "CD456", "Van");

        await _api.SetRolesAsync(driver, [Role.ParkingOwner]);
        var hidden = await client.GetAsync(Path);
        await _api.SetRolesAsync(driver, [Role.ParkingOwner, Role.Driver]);
        var back = await client.GetFromJsonAsync<List<VehicleDto>>(Path);

        Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
        Assert.Equal([a, b], back!);
    }

    [Fact]
    public async Task Service_gives_other_modules_a_drivers_vehicles()
    {
        var driver = await _api.SeedUserAsync([Role.Driver]);
        var created = await CreateAsync(_api.CreateUserClient(driver), "AB123", "Car");

        await using var scope = _api.Services.CreateAsyncScope();
        var vehicles = await scope.ServiceProvider.GetRequiredService<IVehicleService>().GetForDriverAsync(driver);

        Assert.Equal([created], vehicles);
    }

    private static async Task<VehicleDto> CreateAsync(HttpClient client, string plate, string type)
    {
        var response = await client.PostAsJsonAsync(Path, new { plate, type });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<VehicleDto>())!;
    }

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }
}
