using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Parkiny.Api.Modules.ParkingBuilder.Detection;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// The detection endpoints (003 T034, US2; contracts/api.md "Detection") with the test fake detector: the
/// detector info, a detection on the browser's JPEG copy (nothing stored), the copy checks, one running
/// detection per Owner (D4), and access.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DetectionEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private const string InfoUrl = "/api/builder/detection";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static string DetectOf(SeededParking parking, Guid levelId) => $"/api/builder/parkings/{parking.Id}/levels/{levelId}/image/detect";

    private static MultipartFormDataContent Copy(byte[]? bytes = null, string width = "800", string height = "450", string type = "image/jpeg")
    {
        var file = new ByteArrayContent(bytes ?? TestImages.Jpeg(800, 450));
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return new MultipartFormDataContent
        {
            { file, "copy", "copy.jpg" },
            { new StringContent(width), "width" },
            { new StringContent(height), "height" },
        };
    }

    private async Task<(SeededParking Parking, HttpClient Client)> OwnerWithImageAsync(bool withImage = true)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        if (withImage)
        {
            await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        }

        return (parking, _api.CreateUserClient(owner));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task The_info_reflects_the_detector(bool available, bool sendsOutside)
    {
        var (_, client) = await OwnerWithImageAsync(withImage: false);
        (_api.Detector.IsAvailable, _api.Detector.SendsImageOutside) = (available, sendsOutside);

        var info = await client.GetFromJsonAsync<DetectionInfo>(InfoUrl);

        Assert.Equal(new DetectionInfo(available, sendsOutside), info);
    }

    [Fact]
    public async Task A_detection_returns_the_rectangles_in_copy_pixels_and_stores_nothing()
    {
        var (parking, client) = await OwnerWithImageAsync();
        _api.Detector.Result =
        [
            new PixelRect(100, 200, 40, 80, 90),
            new PixelRect(-500, 200, 40, 80, 0), // wholly outside the copy: dropped
            new PixelRect(300, 200, 0, 80, 0), // no width: dropped
        ];

        var response = await client.PostAsync(DetectOf(parking, parking.LevelIds[0]), Copy());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<DetectionResult>())!;
        Assert.Equal([new PixelRectDto(100, 200, 40, 80, 90)], result.Spaces);
        Assert.Equal((800, 450), (_api.Detector.LastImage!.PixelWidth, _api.Detector.LastImage.PixelHeight));
        Assert.Equal(1, await _api.CountLevelImagesAsync(parking.LevelIds[0])); // the stored image only
        var layout = await client.GetFromJsonAsync<LevelLayout>($"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[0]}/layout");
        Assert.Empty(layout!.Spaces);
    }

    [Fact]
    public async Task None_found_is_an_empty_list()
    {
        var (parking, client) = await OwnerWithImageAsync();

        var result = await (await client.PostAsync(DetectOf(parking, parking.LevelIds[0]), Copy())).Content.ReadFromJsonAsync<DetectionResult>();

        Assert.Empty(result!.Spaces);
    }

    [Fact]
    public async Task A_copy_that_isnt_a_JPEG_of_at_most_2_MB_is_refused_without_calling_the_detector()
    {
        var (parking, client) = await OwnerWithImageAsync();
        var url = DetectOf(parking, parking.LevelIds[0]);
        var big = new byte[LevelImageRules.MaxCopyBytes + 1];
        TestImages.Jpeg().CopyTo(big, 0);

        await AssertFieldErrorAsync(await client.PostAsync(url, Copy(TestImages.Png(), type: "image/png")), "copy", ImageErrors.ImageType);
        await AssertFieldErrorAsync(await client.PostAsync(url, Copy(big)), "copy", ImageErrors.ImageTooLarge);
        await AssertFieldErrorAsync(await client.PostAsync(url, Copy(width: "0")), "width", ImageErrors.ImageType);
        await AssertFieldErrorAsync(await client.PostAsync(url, Copy(height: "1601")), "height", ImageErrors.ImageType);
        Assert.Equal(0, _api.Detector.Calls);
    }

    [Fact]
    public async Task A_level_without_an_image_is_not_found()
    {
        var (parking, client) = await OwnerWithImageAsync(withImage: false);

        var response = await client.PostAsync(DetectOf(parking, parking.LevelIds[0]), Copy());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, _api.Detector.Calls);
    }

    [Fact]
    public async Task An_unavailable_or_failing_detector_is_detection_unavailable()
    {
        var (parking, client) = await OwnerWithImageAsync();
        var url = DetectOf(parking, parking.LevelIds[0]);

        _api.Detector.IsAvailable = false;
        await AssertProblemAsync(await client.PostAsync(url, Copy()), HttpStatusCode.ServiceUnavailable, BuilderProblemTypes.DetectionUnavailable);
        Assert.Equal(0, _api.Detector.Calls);

        (_api.Detector.IsAvailable, _api.Detector.Fails) = (true, true);
        await AssertProblemAsync(await client.PostAsync(url, Copy()), HttpStatusCode.ServiceUnavailable, BuilderProblemTypes.DetectionUnavailable);
    }

    [Fact]
    public async Task A_second_detection_by_the_same_owner_while_one_runs_is_refused_but_another_owner_is_not()
    {
        var (parking, client) = await OwnerWithImageAsync();
        var (otherParking, otherClient) = await OwnerWithImageAsync();
        _api.Detector.Delay = TimeSpan.FromSeconds(3);

        var first = client.PostAsync(DetectOf(parking, parking.LevelIds[0]), Copy());
        await WaitUntilAsync(() => _api.Detector.Calls == 1);

        await AssertProblemAsync(
            await client.PostAsync(DetectOf(parking, parking.LevelIds[0]), Copy()), HttpStatusCode.Conflict, BuilderProblemTypes.DetectionRunning);
        Assert.Equal(HttpStatusCode.OK, (await otherClient.PostAsync(DetectOf(otherParking, otherParking.LevelIds[0]), Copy())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first).StatusCode);

        // Once it ended, the Owner can detect again.
        _api.Detector.Delay = TimeSpan.Zero;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(DetectOf(parking, parking.LevelIds[0]), Copy())).StatusCode);
    }

    public static TheoryData<BuilderCaller> Callers => new(BuilderTestData.AllCallers);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Only_the_owner_runs_detection(BuilderCaller caller)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        using var client = await _api.ClientAsync(caller, owner);

        var detect = await client.PostAsync(DetectOf(parking, parking.LevelIds[0]), Copy());
        var info = await client.GetAsync(InfoUrl);

        if (BuilderTestData.Refusal(caller) is not { } refusal)
        {
            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (detect.StatusCode, info.StatusCode));
            return;
        }

        Assert.Equal(refusal.Status, detect.StatusCode);
        Assert.Equal(0, _api.Detector.Calls);
        if (refusal.Status != HttpStatusCode.NotFound)
        {
            Assert.Equal(refusal.Status, info.StatusCode); // another Owner may read the detector info, like any Owner
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        Assert.Equal(status, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
    }

    private static async Task AssertFieldErrorAsync(HttpResponseMessage response, string field, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal([code], doc.RootElement.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()));
    }
}
