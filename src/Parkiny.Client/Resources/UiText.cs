using System.Resources;

// French is the default UI language: UiText.resx holds the French text, UiText.en.resx the English text
// (specs/design/design.md "Language").
[assembly: NeutralResourcesLanguage("fr")]

namespace Parkiny.Client.Resources;

/// <summary>
/// Marker type for the UI text resources (<c>IStringLocalizer&lt;UiText&gt;</c>). All UI text comes from
/// <c>UiText.resx</c> (fr) and <c>UiText.en.resx</c> (en); pages hold keys, never text (constitution III).
/// </summary>
public sealed class UiText;
