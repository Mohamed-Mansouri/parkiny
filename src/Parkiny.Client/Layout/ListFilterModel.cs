using System.Globalization;
using System.Text;

namespace Parkiny.Client.Layout;

/// <summary>P-0203: one choice of a filter (the value goes in the URL, the label is already translated).</summary>
public sealed record FilterOption(string Value, string Label);

/// <summary>P-0203: a multi-select filter (« Statut », « Paiement »): no selection means no filtering.</summary>
public sealed class MultiFilter(string key, string label, IReadOnlyList<FilterOption> options)
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public IReadOnlyList<FilterOption> Options { get; } = options;
    public HashSet<string> Selected { get; } = [];

    public string LabelOf(string value) => Options.FirstOrDefault(o => o.Value == value)?.Label ?? value;
}

/// <summary>P-0203: a single-choice filter (« Parking »): <see cref="Value"/> null means « all ».</summary>
public sealed class SelectFilter(string key, string label, string allLabel)
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public string AllLabel { get; } = allLabel;
    public IReadOnlyList<FilterOption> Options { get; set; } = [];
    public string? Value { get; set; }

    public string? LabelOfValue => Options.FirstOrDefault(o => o.Value == Value)?.Label;
}

/// <summary>
/// P-0203: the state shown by <see cref="ListFilterBar"/>: free text, multi-selects, one select, a date range and
/// a sort. The page owns it, reads it from the URL and filters its own list with it.
/// </summary>
public sealed class ListFilterModel
{
    public string Text { get; set; } = string.Empty;
    public List<MultiFilter> Multis { get; } = [];
    public List<SelectFilter> Selects { get; } = [];
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public IReadOnlyList<FilterOption> SortOptions { get; set; } = [];

    /// <summary>The chosen sort (null: each list's own default) and its direction.</summary>
    public string? SortKey { get; set; }
    public bool Descending { get; set; }

    public bool IsActive =>
        Text.Trim().Length > 0 || From is not null || To is not null
        || Multis.Any(m => m.Selected.Count > 0) || Selects.Any(s => s.Value is not null);

    public void Clear()
    {
        Text = string.Empty;
        From = To = null;
        foreach (var m in Multis)
        {
            m.Selected.Clear();
        }

        foreach (var s in Selects)
        {
            s.Value = null;
        }
    }

    /// <summary>Lower case without accents, so « Garé » matches « gare ».</summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }

        return sb.ToString();
    }

    /// <summary>True when every word of the text is found in one of the fields (case and accent insensitive).</summary>
    public bool MatchesText(params string?[] fields)
    {
        var words = Fold(Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return true;
        }

        var haystack = Fold(string.Join(' ', fields));
        return words.All(w => haystack.Contains(w, StringComparison.Ordinal));
    }
}
