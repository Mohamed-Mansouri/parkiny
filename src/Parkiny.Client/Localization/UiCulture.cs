using System.Globalization;
using Microsoft.JSInterop;

namespace Parkiny.Client.Localization;

/// <summary>
/// The UI language (specs/design/design.md "Language"): French (default) or English. The choice is kept
/// in <c>localStorage</c> (not a secret: only "fr" or "en") and applied at startup in <c>Program.cs</c>;
/// changing it reloads the page. Dates and numbers follow the same culture.
/// </summary>
public static class UiCulture
{
    public const string French = "fr";
    public const string English = "en";
    public const string Default = French;

    /// <summary>Supported cultures, in toggle order.</summary>
    public static readonly IReadOnlyList<string> Supported = [French, English];

    /// <summary>The saved choice if supported (any case, region ignored: "en-GB" → en), else French.</summary>
    public static CultureInfo Resolve(string? saved)
    {
        var name = saved?.Trim().Split('-', '_')[0].ToLowerInvariant();
        return CultureInfo.GetCultureInfo(Supported.Contains(name) ? name! : Default);
    }

    /// <summary>Sets the culture for the whole app (call once, before the app runs).</summary>
    public static void Apply(CultureInfo culture)
    {
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>The saved choice (<c>wwwroot/js/culture.js</c>); null when none or unreadable.</summary>
    public static async Task<string?> ReadSavedAsync(IJSRuntime js)
    {
        try
        {
            return await js.InvokeAsync<string?>("parkinyCulture.get");
        }
        catch (JSException)
        {
            return null; // storage blocked: use the default
        }
    }

    public static ValueTask SaveAsync(IJSRuntime js, string culture) => js.InvokeVoidAsync("parkinyCulture.set", culture);
}
