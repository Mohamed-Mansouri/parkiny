using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// The level image endpoints (003 T017, US1; contracts/api.md "Level image"): upload and replace,
/// type and size checks, bytes with no caching, info, placement, delete, and access.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LevelImageEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static string ImageOf(SeededParking parking, Guid levelId) => $"/api/builder/parkings/{parking.Id}/levels/{levelId}/image";

    private async Task<(SeededParking Parking, HttpClient Client)> OwnerWithParkingAsync(params string[] levels)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: levels);
        return (parking, _api.CreateUserClient(owner));
    }

    private static MultipartFormDataContent FileContent(byte[] bytes, string fileName = "plan.png", string contentType = "image/png")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    [Fact]
    public async Task An_upload_is_stored_fitted_to_the_board_with_version_1()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var png = TestImages.Png(4000, 1000);

        var response = await client.PutAsync(ImageOf(parking, parking.LevelIds[0]), FileContent(png));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var info = (await response.Content.ReadFromJsonAsync<LevelImageInfo>())!;
        var fit = ImagePlacement.Fit(4000, 1000);
        Assert.Equal(
            new LevelImageInfo(LevelImageRules.Png, 4000, 1000, png.Length, 1, fit.X, fit.Y, fit.Scale, 0, false),
            info);
    }

    [Fact]
    public async Task A_second_upload_replaces_the_bytes_resets_the_placement_and_gives_version_2()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var url = ImageOf(parking, parking.LevelIds[0]);
        await client.PutAsync(url, FileContent(TestImages.Png()));
        await client.PutAsJsonAsync(url + "/placement", new ImagePlacementDto(300, 200, 2, 45, true));
        var jpeg = TestImages.Jpeg(1600, 900, orientation: 6);

        var response = await client.PutAsync(url, FileContent(jpeg, "photo.jpg", "image/jpeg"));

        var info = (await response.Content.ReadFromJsonAsync<LevelImageInfo>())!;
        var fit = ImagePlacement.Fit(900, 1600); // orientation 6: stored upright
        Assert.Equal(new LevelImageInfo(LevelImageRules.Jpeg, 900, 1600, jpeg.Length, 2, fit.X, fit.Y, fit.Scale, 0, false), info);
        Assert.Equal(jpeg, await client.GetByteArrayAsync(url));
        Assert.Equal(1, await _api.CountLevelImagesAsync(parking.LevelIds[0]));
    }

    [Fact]
    public async Task The_type_comes_from_the_bytes_and_other_files_are_refused()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var url = ImageOf(parking, parking.LevelIds[0]);

        // A text file renamed .png, sent as image/png.
        await AssertFileErrorAsync(await client.PutAsync(url, FileContent(TestImages.Text())), ImageErrors.ImageType);
        // A JPEG named .png is accepted as what it is.
        var jpeg = await client.PutAsync(url, FileContent(TestImages.Jpeg()));
        Assert.Equal(LevelImageRules.Jpeg, (await jpeg.Content.ReadFromJsonAsync<LevelImageInfo>())!.ContentType);
    }

    [Fact]
    public async Task Ten_megabytes_plus_one_byte_is_too_large_and_the_level_is_unchanged()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var url = ImageOf(parking, parking.LevelIds[0]);

        await AssertFileErrorAsync(await client.PutAsync(url, FileContent(TestImages.PngOfLength(10_485_761))), ImageErrors.ImageTooLarge);
        Assert.Equal(0, await _api.CountLevelImagesAsync(parking.LevelIds[0]));

        var exact = await client.PutAsync(url, FileContent(TestImages.PngOfLength(10_485_760)));
        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
    }

    [Fact]
    public async Task An_upload_without_a_file_part_is_refused()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var form = new MultipartFormDataContent { { new StringContent("x"), "other" } };

        await AssertFileErrorAsync(await client.PutAsync(ImageOf(parking, parking.LevelIds[0]), form), ImageErrors.ImageType);
    }

    [Fact]
    public async Task The_image_is_returned_with_its_type_and_no_caching()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var bytes = await _api.SeedLevelImageAsync(parking.LevelIds[0]);

        var response = await client.GetAsync(ImageOf(parking, parking.LevelIds[0]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(LevelImageRules.Png, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal((true, true), (response.Headers.CacheControl?.Private, response.Headers.CacheControl?.NoStore));
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Info_placement_and_delete_work_on_the_stored_image()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var url = ImageOf(parking, parking.LevelIds[0]);
        var bytes = await _api.SeedLevelImageAsync(parking.LevelIds[0], TestImages.Png(400, 200));

        var info = await client.GetFromJsonAsync<LevelImageInfo>(url + "/info");
        Assert.Equal((400, 200, (long)bytes.Length, 1), (info!.PixelWidth, info.PixelHeight, info.SizeBytes, info.Version));

        var placed = await client.PutAsJsonAsync(url + "/placement", new ImagePlacementDto(300, 250, 1.5, 360, true));
        Assert.Equal(HttpStatusCode.OK, placed.StatusCode);
        Assert.Equal(new ImagePlacementDto(300, 250, 1.5, 0, true), (await placed.Content.ReadFromJsonAsync<LevelImageInfo>())!.Placement);
        Assert.Equal(new ImagePlacementDto(300, 250, 1.5, 0, true), (await client.GetFromJsonAsync<LevelImageInfo>(url + "/info"))!.Placement);

        var bad = await client.PutAsJsonAsync(url + "/placement", new ImagePlacementDto(300, 250, 0, 10, false));
        await AssertValidationAsync(bad, ImagePlacement.ScaleField);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url + "/info")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task A_level_without_an_image_is_not_found()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var url = ImageOf(parking, parking.LevelIds[0]);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url + "/info")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(url + "/placement", new ImagePlacementDto(1, 1, 1, 0, false))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync(ImageOf(parking, Guid.NewGuid()), FileContent(TestImages.Png()))).StatusCode);
    }

    [Fact]
    public async Task Each_level_keeps_its_own_image()
    {
        var (parking, client) = await OwnerWithParkingAsync("Niveau -1", "Niveau 0");

        await client.PutAsync(ImageOf(parking, parking.LevelIds[1]), FileContent(TestImages.Png()));

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ImageOf(parking, parking.LevelIds[0]) + "/info")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ImageOf(parking, parking.LevelIds[1]) + "/info")).StatusCode);
    }

    public static TheoryData<BuilderCaller> Callers => new(BuilderTestData.AllCallers);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Only_the_owner_reaches_the_image(BuilderCaller caller)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        using var client = await _api.ClientAsync(caller, owner);
        var url = ImageOf(parking, parking.LevelIds[0]);

        var responses = new[]
        {
            await client.GetAsync(url),
            await client.GetAsync(url + "/info"),
            await client.PutAsJsonAsync(url + "/placement", new ImagePlacementDto(10, 10, 1, 0, false)),
            await client.PutAsync(url, FileContent(TestImages.Png())),
        };

        if (BuilderTestData.Refusal(caller) is not { } refusal)
        {
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url)).StatusCode);
            return;
        }

        Assert.All(responses, r => Assert.Equal(refusal.Status, r.StatusCode));
        Assert.Equal(refusal.Status, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(1, await _api.CountLevelImagesAsync(parking.LevelIds[0]));
    }

    [Fact]
    public async Task An_archived_parking_s_image_is_not_found()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Archived, everPublished: true);
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        using var client = _api.CreateUserClient(owner);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ImageOf(parking, parking.LevelIds[0]))).StatusCode);
    }

    private static async Task AssertFileErrorAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal([code], doc.RootElement.GetProperty("errors").GetProperty(ImageErrors.FileField).EnumerateArray().Select(e => e.GetString()));
    }

    private static async Task AssertValidationAsync(HttpResponseMessage response, string key)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Contains(key, doc.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }
}
