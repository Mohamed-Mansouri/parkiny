using MudBlazor;

namespace Parkiny.Client.Theme;

/// <summary>
/// The MudBlazor theme built from specs/design/design.md (colors, fonts, radius). The same values are
/// CSS variables (<c>--pk-*</c>) in <c>wwwroot/css/app.css</c> for the few custom styles.
/// </summary>
public static class ParkinyTheme
{
    public const string Primary = "#1DE9C8";
    public const string PrimaryHover = "#5CF2DB";
    public const string OnPrimary = "#04201B";
    public const string PrimaryLight = "#123A36";
    public const string Background = "#0F1112";
    public const string Surface = "#181B1C";
    public const string Surface2 = "#202425";
    public const string Border = "#2B2F30";
    public const string Text = "#F2F5F5";
    public const string TextSecondary = "#B4BDBD";
    public const string TextMuted = "#8A9595";
    public const string Success = "#34D399";
    public const string Error = "#FF6B7A";

    /// <summary>AI suggestions only (dashed outline); <see cref="AiLight"/> as their background.</summary>
    public const string Ai = "#A78BFA";
    public const string AiLight = "#1C1A2A";

    private static readonly string[] HeadingFont = ["Ubuntu", "system-ui", "sans-serif"];
    private static readonly string[] TextFont = ["Ubuntu", "system-ui", "sans-serif"];

    public static MudTheme Create() => new()
    {
        PaletteDark = new PaletteDark
        {
            Primary = Primary,
            PrimaryContrastText = OnPrimary,
            PrimaryDarken = PrimaryHover,
            PrimaryLighten = PrimaryLight,
            Secondary = Surface2,
            Tertiary = Ai,
            Success = Success,
            Error = Error,
            Background = Background,
            BackgroundGray = Surface2,
            Surface = Surface,
            AppbarBackground = Surface,
            AppbarText = Text,
            DrawerBackground = Surface,
            DrawerText = Text,
            TextPrimary = Text,
            TextSecondary = TextSecondary,
            TextDisabled = TextMuted,
            ActionDefault = TextSecondary,
            LinesDefault = Border,
            LinesInputs = "#3A3F40",
            Divider = Border,
            DividerLight = Border,
            TableLines = Border,
            OverlayDark = "rgba(0,0,0,0.65)",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = TextFont, FontWeight = "400" },
            H1 = new H1Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "1.75rem", LineHeight = "1.1", LetterSpacing = "-0.01em" },
            H2 = new H2Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "1.5rem", LineHeight = "1.15", LetterSpacing = "-0.01em" },
            H3 = new H3Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "1.3rem", LineHeight = "1.2", LetterSpacing = "0" },
            H4 = new H4Typography { FontFamily = HeadingFont, FontWeight = "700", FontSize = "1.2rem", LineHeight = "1.25", LetterSpacing = "0" },
            H5 = new H5Typography { FontFamily = HeadingFont, FontWeight = "600", FontSize = "1.1rem", LineHeight = "1.3", LetterSpacing = "0" },
            H6 = new H6Typography { FontFamily = HeadingFont, FontWeight = "600", FontSize = "1rem", LineHeight = "1.3", LetterSpacing = "0" },
            Subtitle1 = new Subtitle1Typography { FontFamily = TextFont, FontWeight = "500" },
            Subtitle2 = new Subtitle2Typography { FontFamily = TextFont, FontWeight = "600" },
            Body1 = new Body1Typography { FontFamily = TextFont, FontWeight = "400" },
            Body2 = new Body2Typography { FontFamily = TextFont, FontWeight = "400" },
            Button = new ButtonTypography { FontFamily = TextFont, FontWeight = "600", TextTransform = "none", LetterSpacing = "0" },
            Overline = new OverlineTypography { FontFamily = TextFont, FontWeight = "600", LetterSpacing = "0.08em" },
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px", // inputs and buttons; cards 14 px and panels 18 px in app.css
            DrawerWidthLeft = "16rem",
        },
    };
}
