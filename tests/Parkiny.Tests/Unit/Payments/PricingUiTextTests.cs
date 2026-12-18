extern alias client;

using System.Globalization;
using System.Resources;
using client::Parkiny.Client.Resources;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments;

/// <summary>
/// 008 resource parity (T046): the keys the « Suggérer un prix » panel builds at run time
/// (<c>L[$"Pricing_Confidence_{c}"]</c>, <c>L[$"Pricing_Reason_{code}"]</c>, the notes) can't be found by
/// <c>UiTextTests</c>' search for literal keys, so each value is checked here in French and in English.
/// </summary>
public sealed class PricingUiTextTests
{
    private static readonly ResourceManager Texts = new(typeof(UiText));

    public static TheoryData<string> Keys()
    {
        var keys = new List<string>();
        keys.AddRange(Enum.GetNames<PriceConfidence>().Select(n => $"Pricing_Confidence_{n}"));
        keys.AddRange(new[]
        {
            PricingRules.Reasons.OccupancyHigh, PricingRules.Reasons.OccupancyLow, PricingRules.Reasons.OccupancyStable,
        }.Select(c => $"Pricing_Reason_{c}"));
        keys.AddRange(
        [
            "Pricing_NoteInsufficient", "Pricing_NoteAiOff", "Pricing_NoteAiBusy", "Pricing_NoteAiTimeout", "Pricing_NoteAiFailed",
        ]);
        keys.AddRange(Enum.GetNames<SpaceType>().Select(n => $"SpaceType_{n}"));
        return new TheoryData<string>(keys.Distinct());
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void A_run_time_pricing_key_has_a_text_in_both_languages(string key)
    {
        Assert.False(string.IsNullOrWhiteSpace(Texts.GetString(key, CultureInfo.GetCultureInfo("fr"))), $"fr: {key}");
        Assert.False(string.IsNullOrWhiteSpace(Texts.GetString(key, CultureInfo.GetCultureInfo("en"))), $"en: {key}");
    }
}
