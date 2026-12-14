extern alias client;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Api.Bff;
using Parkiny.Shared.Core;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.ParkingBuilder;
using Builder = client::Parkiny.Client.Modules.ParkingBuilder.Pages.Builder;
using BuilderApi = client::Parkiny.Client.Modules.ParkingBuilder.BuilderApi;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.ParkingBuilder;

/// <summary>
/// The level image in the builder page, rendered with bUnit against the real API (003 T029, US1; FR-001,
/// FR-005): the builder shows the image layer and the "ASSISTANT" image actions for a level with an image;
/// the read-only view ("Aperçu conducteur", also what phones get) never asks the API for it.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BuilderImageTests(SqlServerFixture sql) : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api = new(sql);
    private readonly BunitContext _ui = new();
    private readonly ImageRequests _requests = new();

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    /// <summary>Counts the requests to a level image endpoint.</summary>
    private sealed class ImageRequests : DelegatingHandler
    {
        public int Count;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath.Contains("/image", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref Count);
            }

            return base.SendAsync(request, ct);
        }
    }

    /// <summary>builder-canvas.js stand-in: a 980 x 580 panel; everything else does nothing.</summary>
    private sealed class CanvasModule : IJSInProcessObjectReference
    {
        public TValue Invoke<TValue>(string identifier, params object?[]? args) =>
            identifier is "size" or "view" or "toCanvas" && typeof(TValue) == typeof(double[])
                ? (TValue)(object)(identifier == "size" ? new double[] { 980, 580 } : new double[] { 0, 0, 980, 580 })
                : default!;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(Invoke<TValue>(identifier, args));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(Invoke<TValue>(identifier, args));

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private async Task<IRenderedComponent<Builder>> OpenBuilderAsync(bool preview, bool withImage = true)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: ["Niveau 0"]);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");
        if (withImage)
        {
            await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        }

        var http = _api.CreateDefaultClient(_requests);
        http.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, owner.ToString());
        http.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.JSInterop.Setup<IJSInProcessObjectReference>("import", "./js/builder-canvas.js").SetResult(new CanvasModule());
        var image = _ui.JSInterop.SetupModule("./js/builder-image.js");
        image.Setup<string>("objectUrl", _ => true).SetResult("blob:level-image");
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(http);
        _ui.Services.AddScoped<BuilderApi>();

        _ui.Render<MudPopoverProvider>();
        _ui.Render<MudDialogProvider>();
        var page = _ui.Render<Builder>(p => p.Add(b => b.Id, parking.Id).Add(b => b.Preview, preview));
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".level-canvas .space")), Wait);
        return page;
    }

    [Fact]
    public async Task The_builder_shows_the_level_image_under_the_drawing_with_its_actions()
    {
        var page = await OpenBuilderAsync(preview: false);

        page.WaitForAssertion(() => Assert.Equal("blob:level-image", page.Find("image.level-image").GetAttribute("href")), Wait);
        var svg = page.Find("svg.level-canvas");
        var children = svg.Children.Select(c => c.ClassName ?? c.LocalName).ToList();
        // Under the drawing: the image comes before the spaces in the SVG.
        Assert.True(children.IndexOf("level-image") < children.FindIndex(c => c.Contains("space", StringComparison.Ordinal)));
        Assert.Equal("0.5", page.Find("image.level-image").GetAttribute("opacity"));
        Assert.Equal("none", page.Find("image.level-image").GetAttribute("pointer-events"));
        Assert.Contains(page.FindAll(".assistant-panel button"), b => b.TextContent.Trim() == T("Builder_Ai_Adjust"));
        Assert.Contains(page.FindAll(".assistant-panel button"), b => b.TextContent.Trim() == T("Builder_Ai_Remove"));
    }

    [Fact]
    public async Task Adjust_mode_shows_the_image_handles()
    {
        var page = await OpenBuilderAsync(preview: false);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("image.level-image")), Wait);

        page.FindAll(".assistant-panel button").First(b => b.TextContent.Trim() == T("Builder_Ai_Adjust")).Click();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".image-handles .image-handle").Count), Wait);
        Assert.NotEmpty(page.FindAll("svg.level-canvas.adjusting-image"));
    }

    [Fact]
    public async Task Without_an_image_the_card_offers_the_upload()
    {
        var page = await OpenBuilderAsync(preview: false, withImage: false);

        page.WaitForAssertion(() => Assert.Contains(T("Builder_Ai_Upload"), page.Find(".assistant-panel").TextContent), Wait);
        Assert.Empty(page.FindAll("image.level-image"));
    }

    [Fact]
    public async Task The_read_only_view_never_asks_for_the_image()
    {
        var page = await OpenBuilderAsync(preview: true);

        Assert.Empty(page.FindAll("image.level-image"));
        Assert.Empty(page.FindAll(".assistant-panel"));
        Assert.Equal(0, _requests.Count);
    }
}
