using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Xunit.Abstractions;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// Layout save speed (002 tasks.md T081; plan.md "Performance Goals": a level of 300 elements saves in
/// under 500 ms of server time). The API runs in process, so the request time is the server's time plus
/// a little serialization. A first, small save warms the API up; then a level of 300 elements (270
/// spaces, 10 zones, 15 aisles, 5 entrances) is saved new, then saved again with every element moved.
/// </summary>
[Collection(SqlServerCollection.Name)]
[Trait("Category", "Slow")] // left out of the default run (P-0102): dotnet test --filter Category=Slow
public sealed class LayoutPerformanceTests(SqlServerFixture sql, ITestOutputHelper output) : IDisposable
{
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(500);

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    /// <summary>300 elements inside the board, shifted by <paramref name="shift"/> board units.</summary>
    private static LevelLayout Layout(IReadOnlyList<Guid> ids, double shift)
    {
        var next = 0;
        Guid Id() => ids[next++];

        var spaces = Enumerable.Range(0, 270)
            .Select(i => new SpaceDto(Id(), null, $"P{i + 1:000}", (SpaceType)(i % 3), false, 60 + (i % 30 * 70) + shift, 100 + (i / 30 * 140), 40, 80, 0))
            .ToList();
        var zones = Enumerable.Range(0, 10)
            .Select(i => new ZoneDto(Id(), ((char)('A' + i)).ToString(), 200 + (i * 200) + shift, 1200, 100, 60, 0, null, null))
            .ToList();
        var aisles = Enumerable.Range(0, 15)
            .Select(i => new AisleDto(Id(), 1200 + shift, 170 + (i * 70), 2000, 20, 0, i % 2 == 0 ? AisleDirection.TwoWay : AisleDirection.OneWay))
            .ToList();
        var entrances = Enumerable.Range(0, 5)
            .Select(i => new EntranceDto(Id(), 50 + (i * 100) + shift, 50, (EntranceKind)(i % 3)))
            .ToList();

        return new LevelLayout(zones, spaces, aisles, entrances);
    }

    private static async Task<TimeSpan> TimedSaveAsync(HttpClient client, string url, LevelLayout layout)
    {
        var watch = Stopwatch.StartNew();
        var response = await client.PutAsJsonAsync(url, layout);
        watch.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return watch.Elapsed;
    }

    [Fact]
    public async Task A_level_of_300_elements_saves_in_under_500_ms()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Draft, everPublished: null, "Niveau 0", "Niveau 1");
        var client = _api.CreateUserClient(owner);
        string LayoutUrl(int level) => $"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[level]}/layout";

        // Warm-up on the other level (first request: JIT, EF model, connection pool).
        var warmUp = new LevelLayout([], [new SpaceDto(Guid.NewGuid(), null, "W01", SpaceType.Standard, false, 100, 100, 40, 80, 0)], [], []);
        await TimedSaveAsync(client, LayoutUrl(1), warmUp);

        var ids = Enumerable.Range(0, 300).Select(_ => Guid.NewGuid()).ToList();
        var created = await TimedSaveAsync(client, LayoutUrl(0), Layout(ids, 0));
        var moved = await TimedSaveAsync(client, LayoutUrl(0), Layout(ids, 10));

        var stored = (await client.GetFromJsonAsync<LevelLayout>(LayoutUrl(0)))!;
        Assert.Equal(300, stored.Spaces.Count + stored.Zones.Count + stored.Aisles.Count + stored.Entrances.Count);
        output.WriteLine($"300 elements: new {created.TotalMilliseconds:0} ms, moved {moved.TotalMilliseconds:0} ms");
        Assert.True(created < Budget, $"new level of 300 elements: {created.TotalMilliseconds:0} ms");
        Assert.True(moved < Budget, $"300 elements moved: {moved.TotalMilliseconds:0} ms");
    }
}
