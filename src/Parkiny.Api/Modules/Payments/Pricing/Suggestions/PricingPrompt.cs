using System.Globalization;
using System.Text;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>
/// The prompt sent to the model (008 contracts/pricing-ai.md "What is sent"): the fixed text of
/// <c>pricing-prompt.txt</c> (embedded) and the numbers of <see cref="PricingInput"/> as one JSON block. Nothing
/// else: no parking name or address, no id, no booking, user, plate or e-mail.
/// </summary>
public static class PricingPrompt
{
    public const string ResourceName = "Parkiny.Api.Modules.Payments.Pricing.Suggestions.pricing-prompt.txt";

    private static readonly Lazy<string> TemplateText = new(ReadTemplate);

    public static string Template => TemplateText.Value;

    /// <summary>The prompt for <paramref name="input"/>; the same input always gives the same text.</summary>
    public static string Build(PricingInput input) =>
        Template
            .Replace("{windowDays}", input.WindowDays.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{numbers}", input.ToJson(), StringComparison.Ordinal);

    private static string ReadTemplate()
    {
        using var stream = typeof(PricingPrompt).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd() + "\n";
    }
}
