using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments.Suggestions;

/// <summary><see cref="PricingAnswerParser"/> (008 T019, contracts/pricing-ai.md "What is read").</summary>
public sealed class PricingAnswerParserTests
{
    private static readonly PricingTypeInput[] Types =
    [
        new(SpaceType.Standard, 40, 2000, 86),
        new(SpaceType.Pmr, 4, 2000, 22),
    ];

    private static string Item(string type = "standard", string rate = "2.160", string confidence = "\"high\"",
        string fr = "\"Forte demande.\"", string en = "\"High demand.\"") =>
        $$"""{"type": "{{type}}", "rateTnd": {{rate}}, "reasonFr": {{fr}}, "reasonEn": {{en}}, "confidence": {{confidence}}}""";

    private static string Answer(params string[] items) => "{\"suggestions\": [" + string.Join(",", items) + "]}";

    private static string Valid(string standardRate = "2.160", string pmrRate = "1.800") =>
        Answer(Item(rate: standardRate), Item("pmr", pmrRate, "\"low\""));

    private static IReadOnlyList<ParsedSuggestion>? Parse(string answer) => PricingAnswerParser.Parse(answer, Types);

    [Fact]
    public void A_valid_answer_gives_one_result_per_type_in_the_order_of_the_block()
    {
        var result = Parse(Valid())!;

        Assert.Equal(2, result.Count);
        Assert.Equal(SpaceType.Standard, result[0].Type);
        Assert.Equal(2160, result[0].SuggestedMillimes);
        Assert.Equal(PriceLimit.None, result[0].Limited);
        Assert.Equal(PriceConfidence.High, result[0].Confidence);
        Assert.Equal("Forte demande.", result[0].ReasonFr);
        Assert.Equal("High demand.", result[0].ReasonEn);
        Assert.Equal(1800, result[1].SuggestedMillimes);
        Assert.Equal(PriceConfidence.Low, result[1].Confidence);
    }

    [Fact]
    public void A_rise_above_30_percent_is_clamped_and_marked_percent()
    {
        var result = Parse(Valid(standardRate: "3.000"))!;

        Assert.Equal(2600, result[0].SuggestedMillimes);
        Assert.Equal(PriceLimit.Percent, result[0].Limited);
    }

    [Fact]
    public void A_drop_above_30_percent_is_clamped_and_marked_percent()
    {
        var result = Parse(Valid(standardRate: "0.800"))!;

        Assert.Equal(1400, result[0].SuggestedMillimes);
        Assert.Equal(PriceLimit.Percent, result[0].Limited);
    }

    [Fact]
    public void The_absolute_range_clamps_a_rate_the_percent_allows()
    {
        PricingTypeInput[] types = [new(SpaceType.Standard, 10, 120, 50)];
        var result = PricingAnswerParser.Parse(Answer(Item(rate: "0.090")), types)!;

        Assert.Equal(100, result[0].SuggestedMillimes);
        Assert.Equal(PriceLimit.Range, result[0].Limited);
    }

    [Fact]
    public void A_surrounding_json_fence_is_tolerated_and_confidence_is_case_insensitive()
    {
        var fenced = "```json\n" + Answer(Item(confidence: "\"HIGH\""), Item("PMR", "1.8", "\"Medium\"")) + "\n```";

        var result = Parse(fenced)!;

        Assert.Equal(PriceConfidence.High, result[0].Confidence);
        Assert.Equal(PriceConfidence.Medium, result[1].Confidence);
    }

    [Fact]
    public void Extra_fields_are_ignored()
    {
        var answer = "{\"note\": 1, \"suggestions\": [" +
            Item().Replace("}", ", \"extra\": [1,2]}") + "," + Item("pmr", "1.8", "\"low\"") + "]}";

        Assert.NotNull(Parse(answer));
    }

    public static TheoryData<string, string> Rejected => new()
    {
        { "not json", "not JSON" },
        { "", "empty" },
        { "[]", "not an object" },
        { "{\"other\": []}", "no suggestions" },
        { "{\"suggestions\": {}}", "suggestions not an array" },
        { "Here you go: " + Valid(), "text before the object" },
        { Valid() + " Hope it helps!", "text after the object" },
        { "```json\n" + Valid() + "\n``` and more", "text after the fence" },
        { Answer(Item()), "a type of the block is missing" },
        { Answer(Item(), Item(), Item("pmr", "1.8", "\"low\"")), "a type is repeated" },
        { Answer(Item(), Item("pmr", "1.8", "\"low\""), Item("electric")), "a type that is not in the block" },
        { Answer(Item(rate: "\"2.160\""), Item("pmr", "1.8", "\"low\"")), "a rate that is a string" },
        { Valid(standardRate: "0"), "a rate of zero" },
        { Valid(standardRate: "-2.0"), "a negative rate" },
        { Valid(standardRate: "2.1605"), "a rate with 4 decimals" },
        { Valid(standardRate: "6.001"), "above 3 times the current rate" },
        { Valid(standardRate: "0.666"), "below a third of the current rate" },
        { Answer(Item(confidence: "\"certain\""), Item("pmr", "1.8", "\"low\"")), "an unknown confidence" },
        { Answer(Item(confidence: "3"), Item("pmr", "1.8", "\"low\"")), "a confidence that is a number" },
        { Answer(Item(fr: "null"), Item("pmr", "1.8", "\"low\"")), "a missing French reason" },
        { Answer(Item(en: "\"   \""), Item("pmr", "1.8", "\"low\"")), "an empty English reason" },
        { Answer(Item(en: "\"" + new string('x', 201) + "\""), Item("pmr", "1.8", "\"low\"")), "a 201-character reason" },
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void A_bad_answer_is_rejected_as_a_whole(string answer, string why)
    {
        Assert.True(Parse(answer) is null, why);
    }

    [Fact]
    public void A_200_character_reason_is_accepted()
    {
        var answer = Answer(Item(en: "\"" + new string('x', 200) + "\""), Item("pmr", "1.8", "\"low\""));

        Assert.NotNull(Parse(answer));
    }

    [Fact]
    public void Exactly_three_times_or_a_third_is_not_rejected_but_clamped()
    {
        var result = Parse(Valid(standardRate: "6.000", pmrRate: "0.667"))!;

        Assert.Equal(2600, result[0].SuggestedMillimes);
        Assert.Equal(1400, result[1].SuggestedMillimes);
        Assert.All(result, r => Assert.Equal(PriceLimit.Percent, r.Limited));
    }
}
