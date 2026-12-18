using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>
/// The accent-free keywords of the rule-based analysis (009 contracts/review-ai.md). A keyword matches a word when they are
/// equal, or when the keyword has five letters or more and the word starts with it.
/// </summary>
public static class ReviewKeywords
{
    /// <summary>The minimum length for a keyword to match the start of a longer word.</summary>
    public const int PrefixLength = 5;

    public static readonly IReadOnlyDictionary<ReviewTheme, IReadOnlyList<string>> French = new Dictionary<ReviewTheme, IReadOnlyList<string>>
    {
        [ReviewTheme.Cleanliness] = ["propre", "proprete", "sale", "salete", "nettoy", "poubelle", "dechet", "odeur", "crasseux"],
        [ReviewTheme.Safety] = ["securite", "securise", "surveill", "camera", "vol", "voleur", "danger", "agress", "peur", "gardien"],
        [ReviewTheme.Price] = ["prix", "tarif", "cher", "couteux", "abordable", "gratuit", "cout"],
        [ReviewTheme.Access] = ["acces", "entree", "sortie", "barriere", "rampe", "portail", "ascenseur", "escalier", "etroit"],
        [ReviewTheme.Lighting] = ["eclair", "lumiere", "sombre", "obscur", "noir"],
        [ReviewTheme.Availability] = ["place", "places", "complet", "plein", "libre", "disponib", "attente", "file"],
        [ReviewTheme.Staff] = ["personnel", "accueil", "agent", "employe", "aimable", "poli", "impoli"],
    };

    public static readonly IReadOnlyDictionary<ReviewTheme, IReadOnlyList<string>> English = new Dictionary<ReviewTheme, IReadOnlyList<string>>
    {
        [ReviewTheme.Cleanliness] = ["clean", "dirty", "filthy", "trash", "smell", "litter", "mess"],
        [ReviewTheme.Safety] = ["safe", "secure", "unsafe", "security", "theft", "stolen", "guard", "scary", "dangerous"],
        [ReviewTheme.Price] = ["price", "expensive", "cheap", "costly", "fee", "pricey", "overpriced"],
        [ReviewTheme.Access] = ["access", "entrance", "exit", "gate", "ramp", "elevator", "stairs", "narrow"],
        [ReviewTheme.Lighting] = ["lighting", "light", "dark", "dim", "lit"],
        [ReviewTheme.Availability] = ["full", "available", "availability", "spot", "spots", "crowded", "wait", "queue"],
        [ReviewTheme.Staff] = ["staff", "attendant", "friendly", "rude", "employee", "helpful", "welcome"],
    };

    /// <summary>The French and English keywords of a theme (empty for <see cref="ReviewTheme.Other"/>).</summary>
    public static IEnumerable<string> Of(ReviewTheme theme) =>
        (French.TryGetValue(theme, out var fr) ? fr : []).Concat(English.TryGetValue(theme, out var en) ? en : []);
}
