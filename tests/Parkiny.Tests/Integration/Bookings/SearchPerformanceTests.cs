using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using Parkiny.Shared.Bookings;
using Xunit.Abstractions;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// Search speed (004 T063, SC-002): with 50 published parkings around the search point, each with 10
/// spaces and some bookings, a search answers in under 2 s. A first search warms the API up. Timing
/// depends on the machine's load, so it runs with the other slow tests.
/// </summary>
[Collection(SqlServerCollection.Name)]
[Trait("Category", "Slow")] // dotnet test --filter Category=Slow
public sealed class SearchPerformanceTests(SqlServerFixture sql, ITestOutputHelper output) : IDisposable
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    private readonly ParkinyApiFactory _api = CreateApi(sql);

    private static ParkinyApiFactory CreateApi(SqlServerFixture sql)
    {
        var api = new ParkinyApiFactory(sql);
        api.Clock.Set(Now);
        return api;
    }

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task A_search_among_50_parkings_answers_in_under_2_seconds()
    {
        var owner = await _api.SeedOwnerAsync();
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        var (lat, lng) = (LacLatitude - 1.3, LacLongitude - 1.3); // a place of its own, away from other tests' parkings
        for (var i = 0; i < 50; i++)
        {
            var parking = await _api.SeedBookingParkingAsync(
                owner, name: $"Parking {i:00}", latitude: lat + (i % 10 * 0.004), longitude: lng + (i / 10 * 0.004));
            await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 12));
        }

        var client = _api.CreateUserClient(driver.Id);
        var url = $"/api/bookings/search?{SlotQuery(Tomorrow)}&lat={lat.ToString(CultureInfo.InvariantCulture)}&lng={lng.ToString(CultureInfo.InvariantCulture)}&radiusKm=10";
        await client.GetFromJsonAsync<SearchResponse>(url); // warm-up

        var watch = Stopwatch.StartNew();
        var reply = (await client.GetFromJsonAsync<SearchResponse>(url))!;
        watch.Stop();

        output.WriteLine($"Search among 50 parkings: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(20, reply.Results.Count); // the nearest 20
        Assert.True(watch.Elapsed < Budget, $"The search took {watch.ElapsedMilliseconds} ms (budget {Budget.TotalMilliseconds} ms).");
    }
}
