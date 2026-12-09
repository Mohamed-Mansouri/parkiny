using MudBlazor;

namespace Parkiny.Client.Theme;

/// <summary>
/// The MudBlazor theme built from specs/design/design.md (colors, fonts, radius). The same values are
/// CSS variables (<c>--pk-*</c>) in <c>wwwroot/css/app.css</c> for the few custom styles.
/// </summary>
public static class ParkinyTheme
{
    public const string Primary = "#2448C9";
    public const string PrimaryHover = "#1A3599";
    public const string PrimaryLight = "#E8EDFC";
    public const string Background = "#F6F7F9";
    public const string Surface = "#FFFFFF";
    public const string Border = "#E4E7EC";
    public const string Text = "#14161C";
    public const string TextSecondary = "#475467";
    public const string TextMuted = "#667085";
    public const string Success = "#12B76A";
    public const string Error = "#B42318";

    /// <summary>AI suggestions only (dashed outline); <see cref="AiLight"/> as their background.</summary>
    public const string Ai = "#7A5AF8";
    public const string AiLight = "#F6F2FE";

    private static readonly string[] HeadingFont = ["Barlow Semi Condensed", "Barlow", "system-ui", "sans-serif"];
    private static readonly string[] TextFont = ["Barlow", "system-ui", "sans-serif"];

    public static MudTheme Create() => new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = Primary,
            PrimaryDarken = PrimaryHover,
            PrimaryLighten = PrimaryLight,
            Tertiary = Ai,
            Success = Success,
            Error = Error,
            Background = Background,
            Surface = Surface,
            AppbarBackground = Surface,
            AppbarText = Text,
            DrawerBackground = Surface,
            DrawerText = Text,
            TextPrimary = Text,
            TextSecondary = TextSecondary,
            TextDisabled = TextMuted,
            LinesDefault = Border,
            LinesInputs = Border,
            Divider = Border,
            TableLines = Border,
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = TextFont, FontWeight = "400" },
            H1 = new H1Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "3rem", LineHeight = "1.1", LetterSpacing = "-0.01em" },
            H2 = new H2Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "2.25rem", LineHeight = "1.15", LetterSpacing = "-0.01em" },
            H3 = new H3Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "1.75rem", LineHeight = "1.2", LetterSpacing = "0" },
            H4 = new H4Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "1.5rem", LineHeight = "1.25", LetterSpacing = "0" },
            H5 = new H5Typography { FontFamily = HeadingFont, FontWeight = "600", FontSize = "1.25rem", LineHeight = "1.3", LetterSpacing = "0" },
            H6 = new H6Typography { FontFamily = HeadingFont, FontWeight = "600", FontSize = "1.1rem", LineHeight = "1.3", LetterSpacing = "0" },
            Subtitle1 = new Subtitle1Typography { FontFamily = TextFont, FontWeight = "500" },
            Subtitle2 = new Subtitle2Typography { FontFamily = TextFont, FontWeight = "600" },
            Body1 = new Body1Typography { FontFamily = TextFont, FontWeight = "400" },
            Body2 = new Body2Typography { FontFamily = TextFont, FontWeight = "400" },
            Button = new ButtonTypography { FontFamily = TextFont, FontWeight = "600", TextTransform = "none", LetterSpacing = "0" },
            Overline = new OverlineTypography { FontFamily = TextFont, FontWeight = "600", LetterSpacing = "0.08em" },
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px", // inputs and buttons; cards 16 px and panels 20 px in app.css
            DrawerWidthLeft = "16rem",
        },
    };
}
