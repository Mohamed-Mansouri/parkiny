extern alias client;

using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Api.Bff;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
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
/// reload, so extra levels were created). Also "Publier" (US6: the refusal lists every missing item, then
/// "Publié") and the read-only view (US7: "Aperçu conducteur", tabs only).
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

    /// <summary>builder-canvas.js stand-in: a 980 x 580 panel scrolled to the top left; everything else does nothing.</summary>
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

    private SeededParking? _parking;

    private async Task<(IRenderedComponent<Builder> Page, IRenderedComponent<MudPopoverProvider> Popovers, IRenderedComponent<MudDialogProvider> Dialogs)> OpenBuilderAsync(
        bool preview = false, Func<SeededParking, Task>? seed = null, ParkingStatus status = ParkingStatus.Draft)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = _parking = await _api.SeedParkingAsync(owner, status, levelNames: ["Niveau 0"]);
        if (seed is not null)
        {
            await seed(parking);
        }

        var http = _api.CreateDefaultClient(_holder);
        http.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, owner.ToString());
        http.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        // The canvas imports its script as an in-process module, which bUnit's SetupModule doesn't return.
        _ui.JSInterop.Setup<IJSInProcessObjectReference>("import", "./js/builder-canvas.js").SetResult(new CanvasModule());
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(http);
        _ui.Services.AddScoped<BuilderApi>();

        var popovers = _ui.Render<MudPopoverProvider>();
        var dialogs = _ui.Render<MudDialogProvider>();
        var page = _ui.Render<Builder>(p => p.Add(b => b.Id, parking.Id).Add(b => b.Preview, preview));
        page.WaitForAssertion(() => Assert.Equal(["Niveau 0"], Tabs(page)), Wait);
        return (page, popovers, dialogs);
    }

    /// <summary>Clicks <paramref name="selector"/>, finding it again if a render replaced its handler in between.</summary>
    private static void ClickWhenSettled<TComponent>(
        IRenderedComponent<TComponent> page, string selector, Func<AngleSharp.Dom.IElement, bool>? which = null)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        page.WaitForAssertion(
            () =>
            {
                try
                {
                    page.FindAll(selector).First(e => which?.Invoke(e) ?? true).Click();
                }
                catch (Bunit.Rendering.UnknownEventHandlerIdException e)
                {
                    Assert.Fail(e.Message);
                }
            },
            Wait);

    private static List<string> Tabs(IRenderedComponent<Builder> page) =>
        [.. page.FindAll("button.level-tab").Select(b => b.TextContent.Trim())];

    private static string? CurrentTab(IRenderedComponent<Builder> page) =>
        page.FindAll("button.level-tab.current").SingleOrDefault()?.TextContent.Trim();

    private void ChooseInMenu(IRenderedComponent<Builder> page, IRenderedComponent<MudPopoverProvider> popovers, string key)
    {
        ClickWhenSettled(page, ".level-menu button");
        popovers.WaitForAssertion(
            () => Assert.Contains(popovers.FindAll(".mud-menu-item"), i => i.TextContent.Contains(T(key), StringComparison.Ordinal)),
            Wait);
        ClickWhenSettled(popovers, ".mud-menu-item", i => i.TextContent.Contains(T(key), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Add_rename_move_and_delete_show_in_the_tabs_without_a_reload()
    {
        var (page, popovers, dialogs) = await OpenBuilderAsync();

        // "+": disabled while its request runs, then the new tab is there, selected and being renamed.
        _holder.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ClickWhenSettled(page, "button.level-add");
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
        ClickWhenSettled(dialogs, "button", b => b.TextContent.Trim() == T("Builder_LevelDeleteConfirm"));
        page.WaitForAssertion(() => Assert.Equal(["Niveau 0"], Tabs(page)), Wait);
        page.WaitForAssertion(() => Assert.Equal("Niveau 0", CurrentTab(page)), Wait);
    }

    [Fact]
    public async Task Publish_lists_every_missing_item_then_shows_published()
    {
        var (page, _, _) = await OpenBuilderAsync(seed: p => _api.SeedSpaceAsync(p, p.LevelIds[0], "A01"));

        ClickWhenSettled(page, "button.builder-publish");
        page.WaitForAssertion(() => Assert.Contains(T("PublishMissing_entrance"), page.Find(".builder-level-problem").TextContent), Wait);
        Assert.DoesNotContain(T("PublishMissing_in_service_space"), page.Find(".builder-level-problem").TextContent);
        Assert.Empty(page.FindAll(".builder-published"));

        await _api.SeedEntranceAsync(_parking!.LevelIds[0]);
        ClickWhenSettled(page, "button.builder-publish");
        page.WaitForAssertion(() => Assert.Equal(T("Builder_Published"), page.Find(".builder-published").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("button.builder-publish"));
        Assert.Contains(T("ParkingStatus_Published"), page.Find(".builder-status").TextContent);
    }

    [Fact]
    public async Task Unpublish_asks_first_then_the_parking_is_a_draft_again()
    {
        var (page, _, dialogs) = await OpenBuilderAsync(status: ParkingStatus.Published);
        Assert.Equal(T("Builder_Published"), page.Find(".builder-published").TextContent.Trim());

        // Cancel: nothing changes (US8 scenario 6).
        ClickWhenSettled(page, "button.builder-unpublish");
        dialogs.WaitForAssertion(() => Assert.Contains(dialogs.FindAll("button"), b => b.TextContent.Trim() == T("Parkings_UnpublishConfirm")), Wait);
        // The dialog names the parking in bold, in the title and the sentence, without quotes (P-0073).
        Assert.Equal(["Parking Lac 2", "Parking Lac 2"], dialogs.FindAll(".mud-dialog strong").Select(s => s.TextContent));
        Assert.Equal(
            string.Format(T("Parkings_UnpublishTitle"), "Parking Lac 2"),
            dialogs.Find(".confirm-dialog-title.named").TextContent.Trim());
        Assert.DoesNotContain("«", dialogs.Find(".mud-dialog").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("“", dialogs.Find(".mud-dialog").TextContent, StringComparison.Ordinal);
        ClickWhenSettled(dialogs, "button", b => b.TextContent.Trim() == T("Common_Cancel"));
        dialogs.WaitForAssertion(() => Assert.Empty(dialogs.FindAll(".confirm-dialog")), Wait);
        Assert.NotEmpty(page.FindAll(".builder-published"));

        // Confirm: a draft again, "Publier le parking" is back.
        ClickWhenSettled(page, "button.builder-unpublish");
        dialogs.WaitForAssertion(() => Assert.Contains(dialogs.FindAll("button"), b => b.TextContent.Trim() == T("Parkings_UnpublishConfirm")), Wait);
        ClickWhenSettled(dialogs, "button", b => b.TextContent.Trim() == T("Parkings_UnpublishConfirm"));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("button.builder-publish")), Wait);
        Assert.Empty(page.FindAll(".builder-published"));
        Assert.Contains(T("ParkingStatus_Draft"), page.Find(".builder-status").TextContent);
    }

    [Fact]
    public async Task The_preview_is_read_only_with_level_tabs_to_switch()
    {
        var (page, _, _) = await OpenBuilderAsync(preview: true, seed: p => _api.SeedSpaceAsync(p, p.LevelIds[0], "A01"));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("svg.level-canvas.read-only")), Wait);

        Assert.Empty(page.FindAll(".builder-tools"));
        Assert.Empty(page.FindAll(".builder-properties"));
        Assert.Empty(page.FindAll(".builder-history"));
        Assert.Empty(page.FindAll("button.level-add"));
        Assert.Empty(page.FindAll(".level-menu"));
        Assert.Empty(page.FindAll("button.builder-publish"));
        Assert.Contains(T("Builder_ViewReadOnly"), page.Find(".builder-status").TextContent);
        Assert.Equal(T("Builder_ViewBack"), page.Find(".builder-back").GetAttribute("aria-label"));
        Assert.Single(page.FindAll(".level-canvas .space")); // the layout is shown
    }
}
