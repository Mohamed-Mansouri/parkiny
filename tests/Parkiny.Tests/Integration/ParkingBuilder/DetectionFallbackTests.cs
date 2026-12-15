using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Parkiny.Api.Bff;
using Parkiny.Api.Modules.ParkingBuilder.Detection;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// When the AI can't help (003 T054, US4; FR-015–FR-017; contracts/api.md "Detection"): nothing configured,
/// a failing detector, a detector slower than the server limit, a client that gives up, and none found.
/// Each ends with a clear answer and the Owner's detection slot is free again.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DetectionFallbackTests(SqlServerFixture sql) : IDisposable
{
    private const string InfoUrl = "/api/builder/detection";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static string DetectOf(SeededParking parking) =>
        $"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[0]}/image/detect";

    private static MultipartFormDataContent Copy()
    {
        var file = new ByteArrayContent(TestImages.Jpeg(800, 450));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return new MultipartFormDataContent
        {
            { file, "copy", "copy.jpg" },
            { new StringContent("800"), "width" },
            { new StringContent("450"), "height" },
        };
    }

    private async Task<(SeededParking Parking, Guid Owner)> OwnerWithImageAsync()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        return (parking, owner);
    }

    private static HttpClient ClientOf(WebApplicationFactory<Program> factory, Guid owner)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, owner.ToString());
        client.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);
        return client;
    }

    [Fact]
    public async Task With_no_detector_configured_detection_is_unavailable()
    {
        var (parking, owner) = await OwnerWithImageAsync();
        using var none = _api.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISpaceDetector>();
            services.AddSingleton<ISpaceDetector, UnavailableSpaceDetector>(); // Detection:Provider = None
        }));
        using var client = ClientOf(none, owner);

        Assert.Equal(new DetectionInfo(false, false), await client.GetFromJsonAsync<DetectionInfo>(InfoUrl));
        await AssertProblemAsync(await client.PostAsync(DetectOf(parking), Copy()), HttpStatusCode.ServiceUnavailable, BuilderProblemTypes.DetectionUnavailable);
    }

    [Fact]
    public async Task A_detector_that_throws_is_unavailable_and_the_owner_can_try_again()
    {
        var (parking, owner) = await OwnerWithImageAsync();
        using var client = _api.CreateUserClient(owner);
        _api.Detector.Fails = true;

        await AssertProblemAsync(await client.PostAsync(DetectOf(parking), Copy()), HttpStatusCode.ServiceUnavailable, BuilderProblemTypes.DetectionUnavailable);

        _api.Detector.Fails = false; // "Réessayer"
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(DetectOf(parking), Copy())).StatusCode);
    }

    [Fact]
    public async Task A_detector_slower_than_the_limit_is_a_timeout_and_is_stopped()
    {
        var (parking, owner) = await OwnerWithImageAsync();
        using var limited = _api.WithWebHostBuilder(b => b.UseSetting("Detection:TimeoutSeconds", "2"));
        using var client = ClientOf(limited, owner);
        _api.Detector.Delay = TimeSpan.FromSeconds(30);

        var started = DateTime.UtcNow;
        var response = await client.PostAsync(DetectOf(parking), Copy());

        await AssertProblemAsync(response, HttpStatusCode.GatewayTimeout, BuilderProblemTypes.DetectionTimeout);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(20)); // stopped at the limit, not after the 30 s
        Assert.True(_api.Detector.WasCancelled);

        _api.Detector.Delay = TimeSpan.Zero; // the slot is free again
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(DetectOf(parking), Copy())).StatusCode);
    }

    [Fact]
    public async Task A_client_that_gives_up_cancels_the_detector_and_frees_the_slot()
    {
        var (parking, owner) = await OwnerWithImageAsync();
        using var client = _api.CreateUserClient(owner);
        _api.Detector.Delay = TimeSpan.FromSeconds(30);

        using var abort = new CancellationTokenSource();
        var first = client.PostAsync(DetectOf(parking), Copy(), abort.Token);
        await WaitUntilAsync(() => _api.Detector.Calls == 1);
        await abort.CancelAsync(); // "Annuler", or the client's 60 s stop

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await WaitUntilAsync(() => _api.Detector.WasCancelled);

        _api.Detector.Delay = TimeSpan.Zero;
        HttpResponseMessage again = null!;
        await WaitUntilAsync(async () => (again = await client.PostAsync(DetectOf(parking), Copy())).StatusCode == HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode); // not 409 detection_running
    }

    [Fact]
    public async Task None_found_is_ok_with_no_spaces()
    {
        var (parking, owner) = await OwnerWithImageAsync();
        using var client = _api.CreateUserClient(owner);

        var response = await client.PostAsync(DetectOf(parking), Copy());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<DetectionResult>())!.Spaces);
    }

    private static async Task WaitUntilAsync(Func<bool> condition) => await WaitUntilAsync(() => Task.FromResult(condition()));

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.True(await condition());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        Assert.Equal(status, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
    }
}
