extern alias client;

using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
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
/// The builder page's level tabs, rendered with bUnit against the real API (002 US5, FR-006, FR-007;
/// research.md B16): after "+", rename, move and delete the tabs show the change at once, without a
/// reload, and "+" can't add twice while its request runs (P-0070 bug: the new tab only showed after a
/// reload, so extra levels were created).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BuilderLevelTabsTests(SqlServerFixture sql) : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api = new(sql);
    private readonly BunitContext _ui = new();
    private readonly HoldingHandler _holder = new();

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    /// <summary>Holds the "add a level" request while <see cref="Hold"/> is set, and counts them.</summary>
    private sealed class HoldingHandler : DelegatingHandler
    {
        public TaskCompletionSource? Hold { get; set; }

        public int Adds;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("/levels", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref Adds);
                if (Hold is { } hold)
                {
                    await hold.Task;
                }
            }

            return await base.SendAsync(request, ct);
        }
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private async Task<(IRenderedComponent<Builder> Page, IRenderedComponent<MudPopoverProvider> Popovers, IRenderedComponent<MudDialogProvider> Dialogs)> OpenBuilderAsync()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: ["Niveau 0"]);

        var http = _api.CreateDefaultClient(_holder);
        http.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, owner.ToString());
        http.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        var canvas = _ui.JSInterop.SetupModule("./js/builder-canvas.js");
        canvas.Setup<double[]>("size", _ => true).SetResult([980, 580]);
        canvas.Setup<double[]>("view", _ => true).SetResult([0, 0, 980, 580]);
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(http);
        _ui.Services.AddScoped<BuilderApi>();

        var popovers = _ui.Render<MudPopoverProvider>();
        var dialogs = _ui.Render<MudDialogProvider>();
        var page = _ui.Render<Builder>(p => p.Add(b => b.Id, parking.Id));
        page.WaitForAssertion(() => Assert.Equal(["Niveau 0"], Tabs(page)), Wait);
        return (page, popovers, dialogs);
    }

    private static List<string> Tabs(IRenderedComponent<Builder> page) =>
        [.. page.FindAll("button.level-tab").Select(b => b.TextContent.Trim())];

    private static string? CurrentTab(IRenderedComponent<Builder> page) =>
        page.FindAll("button.level-tab.current").SingleOrDefault()?.TextContent.Trim();

    private void ChooseInMenu(IRenderedComponent<Builder> page, IRenderedComponent<MudPopoverProvider> popovers, string key)
    {
        page.Find(".level-menu button").Click();
        popovers.WaitForAssertion(
            () => Assert.Contains(popovers.FindAll(".mud-menu-item"), i => i.TextContent.Contains(T(key), StringComparison.Ordinal)),
            Wait);
        popovers.FindAll(".mud-menu-item").First(i => i.TextContent.Contains(T(key), StringComparison.Ordinal)).Click();
    }

    [Fact]
    public async Task Add_rename_move_and_delete_show_in_the_tabs_without_a_reload()
    {
        var (page, popovers, dialogs) = await OpenBuilderAsync();

        // "+": disabled while its request runs, then the new tab is there, selected and being renamed.
        _holder.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Find("button.level-add").Click();
        page.WaitForAssertion(() => Assert.True(page.Find("button.level-add").HasAttribute("disabled")), Wait);
        _holder.Hold.SetResult();
        var defaultName = string.Format(T("Builder_LevelDefaultName"), 1); // "Niveau 1" / "Level 1"
        page.WaitForAssertion(() => Assert.Equal(defaultName, page.Find("input.level-rename-input").GetAttribute("value")), Wait);
        Assert.Equal(1, _holder.Adds);
        Assert.False(page.Find("button.level-add").HasAttribute("disabled"));

        // Rename in place: the tab shows the new name and is the current one.
        var input = page.Find("input.level-rename-input");
        input.Input("Sous-sol");
        input.KeyDown(new KeyboardEventArgs { Key = "Enter" });
        page.WaitForAssertion(() => Assert.Equal(["Niveau 0", "Sous-sol"], Tabs(page)), Wait);
        Assert.Equal("Sous-sol", CurrentTab(page));

        // Move left.
        ChooseInMenu(page, popovers, "Builder_LevelMoveLeft");
        page.WaitForAssertion(() => Assert.Equal(["Sous-sol", "Niveau 0"], Tabs(page)), Wait);

        // Delete the current level after the confirmation: the other one opens.
        ChooseInMenu(page, popovers, "Builder_LevelDelete");
        dialogs.WaitForAssertion(
            () => Assert.Contains(dialogs.FindAll("button"), b => b.TextContent.Trim() == T("Builder_LevelDeleteConfirm")),
            Wait);
        dialogs.FindAll("button").First(b => b.TextContent.Trim() == T("Builder_LevelDeleteConfirm")).Click();
        page.WaitForAssertion(() => Assert.Equal(["Niveau 0"], Tabs(page)), Wait);
        page.WaitForAssertion(() => Assert.Equal("Niveau 0", CurrentTab(page)), Wait);
    }
}
