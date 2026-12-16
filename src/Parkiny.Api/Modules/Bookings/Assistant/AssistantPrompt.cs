using System.Globalization;
using System.Text;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// The prompt sent to the assistant (007 contracts/assistant.md "Prompt"): <c>assistant-prompt.txt</c>
/// (embedded; <c>tools/assistant-eval.ps1</c> reads the same file) with today's weekday and date in Tunisia
/// and the masked sentence. Nothing else: no name, email, vehicle, plate, position or parking list.
/// </summary>
public static class AssistantPrompt
{
    public const string ResourceName = "Parkiny.Api.Modules.Bookings.Assistant.assistant-prompt.txt";

    private static readonly Lazy<string> TemplateText = new(ReadTemplate);

    /// <summary>The template with its <c>{weekday}</c>, <c>{today}</c> and <c>{sentence}</c> placeholders.</summary>
    public static string Template => TemplateText.Value;

    /// <summary>
    /// The prompt for a sentence already masked by <see cref="SentenceMask"/>. Control characters (new lines
    /// included) become spaces so the sentence stays on its own last line; it is filled last, so text in it
    /// that looks like a placeholder is left as it is.
    /// </summary>
    public static string Build(string maskedSentence, DateOnly today) =>
        Template
            .Replace("{weekday}", today.DayOfWeek.ToString(), StringComparison.Ordinal)
            .Replace("{today}", today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{sentence}", OneLine(maskedSentence), StringComparison.Ordinal);

    /// <summary>The sentence with every control character replaced by a space, trimmed.</summary>
    public static string OneLine(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(char.IsControl(c) ? ' ' : c);
        }

        return builder.ToString().Trim();
    }

    private static string ReadTemplate()
    {
        using var stream = typeof(AssistantPrompt).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd() + "\n";
    }
}
