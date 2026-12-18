using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// The 10 MB limit of the level image upload (003 US1, contracts/api.md "Level image"). Two uploads of
/// about 10 MB go through the test server and into SQL Server; under the load of the whole parallel run
/// they once took longer than the HTTP client's timeout (P-0099). The load can't be taken out of the
/// test itself, so it runs in its own collection with parallelization off: xUnit runs it after the
/// parallel collections, alone (P-0100). A third time (P-0157) the second upload came back as a 500 after
/// 1 m 23 s in a full run: writing 10 MB in one statement went past SqlClient's 30 s command timeout on a loaded
/// machine (the app's default, which stays). The test app now gets a 180 s command timeout, so only a real
/// failure fails it. That full run had also started the DLL directly, which ignores the project's default
/// <c>Category!=Slow</c> filter: use <c>dotnet test</c> on the project, or pass a filter (README, Slow tests).
/// </summary>
[Collection(LargeUploadCollection.Name)]
[Trait("Category", "Slow")] // left out of the default run (P-0102): dotnet test --filter Category=Slow
public sealed class LevelImageSizeLimitTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql) { SqlCommandTimeoutSeconds = 180 };

    public void Dispose() => _api.Dispose();

    private static MultipartFormDataContent FileContent(byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { file, "file", "plan.png" } };
    }

    [Fact]
    public async Task Ten_megabytes_plus_one_byte_is_too_large_and_the_level_is_unchanged()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        var client = _api.CreateUserClient(owner);
        var url = $"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[0]}/image";

        var tooLarge = await client.PutAsync(url, FileContent(TestImages.PngOfLength(10_485_761)));
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);
        using (var doc = JsonDocument.Parse(await tooLarge.Content.ReadAsStringAsync()))
        {
            Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
            Assert.Equal(
                [ImageErrors.ImageTooLarge],
                doc.RootElement.GetProperty("errors").GetProperty(ImageErrors.FileField).EnumerateArray().Select(e => e.GetString()));
        }

        Assert.Equal(0, await _api.CountLevelImagesAsync(parking.LevelIds[0]));

        var exact = await client.PutAsync(url, FileContent(TestImages.PngOfLength(10_485_760)));
        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
    }
}

/// <summary>Tests that move large bodies: same database fixture, never run in parallel with anything.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LargeUploadCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server, large uploads (alone)";
}
