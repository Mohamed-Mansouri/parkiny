extern alias client;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor.Services;
using UiText = client::Parkiny.Client.Resources.UiText;
using ViewMode = client::Parkiny.Client.Layout.ViewMode;
using ViewToggle = client::Parkiny.Client.Layout.ViewToggle;

namespace Parkiny.Tests.Components.Layout;

/// <summary>The shared Cards / Grid switch (P-0201): two pressed-state buttons, the choice kept in localStorage per list.</summary>
public sealed class ViewToggleTests : IAsyncDisposable
{
    private readonly BunitContext _ui = new();

    public ValueTask DisposeAsync() => _ui.DisposeAsync();

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private IRenderedComponent<ViewToggle> Render(string key, ViewMode initial, Action<ViewMode>? changed = null)
    {
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        return _ui.Render<ViewToggle>(p => p
            .Add(c => c.StorageKey, key)
            .Add(c => c.Mode, initial)
            .Add(c => c.ModeChanged, m => changed?.Invoke(m)));
    }

    [Fact]
    public void Cards_is_the_default_and_both_buttons_have_labels_and_pressed_states()
    {
        var toggle = Render("t-default", ViewMode.Cards);

        Assert.Equal("true", toggle.Find(".view-cards").GetAttribute("aria-pressed"));
        Assert.Equal("false", toggle.Find(".view-grid").GetAttribute("aria-pressed"));
        Assert.Equal(T("View_Cards"), toggle.Find(".view-cards").TextContent.Trim());
        Assert.Equal(T("View_Grid"), toggle.Find(".view-grid").TextContent.Trim());
        Assert.Equal(T("View_Label"), toggle.Find("[role=group]").GetAttribute("aria-label"));
    }

    [Fact]
    public void Choosing_Grid_switches_the_mode_and_remembers_it_under_the_list_key()
    {
        var seen = new List<ViewMode>();
        var toggle = Render("t-remember", ViewMode.Cards, seen.Add);

        toggle.Find(".view-grid").Click();

        Assert.Equal([ViewMode.Grid], seen);
        Assert.Equal("true", toggle.Find(".view-grid").GetAttribute("aria-pressed"));
        var call = _ui.JSInterop.VerifyInvoke("localStorage.setItem");
        Assert.Equal(["parkiny.view.t-remember", "grid"], call.Arguments.Select(a => a?.ToString()));
    }

    [Fact]
    public void A_remembered_grid_choice_is_applied_after_the_first_render()
    {
        var seen = new List<ViewMode>();
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.JSInterop.Setup<string?>("localStorage.getItem", "parkiny.view.t-stored").SetResult("grid");

        var toggle = Render("t-stored", ViewMode.Cards, seen.Add);

        toggle.WaitForAssertion(() => Assert.Equal("true", toggle.Find(".view-grid").GetAttribute("aria-pressed")));
        Assert.Equal([ViewMode.Grid], seen);
    }
}
