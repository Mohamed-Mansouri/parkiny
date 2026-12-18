using System.Text.Json;
using System.Text.Json.Nodes;
using Parkiny.Api.Modules.Reviews.Analysis;
using Parkiny.Shared.Feedback;

namespace Parkiny.Tests.Unit.Feedback.Analysis;

/// <summary><see cref="ReviewAnswerParser"/> (009 T008, R4, D6): a strict reading; any failure rejects the whole answer.</summary>
public sealed class ReviewAnswerParserTests
{
    private const string Summary = "Le parking est propre. Le personnel est aimable. Les prix sont jugés élevés.";

    /// <summary>A valid answer for <paramref name="count"/> reviews, as a mutable node.</summary>
    public static JsonObject Valid(int count = 3) => new()
    {
        ["reviews"] = new JsonArray(Enumerable.Range(1, count).Select(n => (JsonNode)new JsonObject
        {
            ["n"] = n,
            ["sentiment"] = n == 2 ? "negative" : "positive",
            ["themes"] = new JsonArray("cleanliness", "price"),
        }).ToArray()),
        ["summaryFr"] = Summary,
        ["summaryEn"] = "The car park is clean. The staff is friendly. Prices are seen as high.",
        ["suggestions"] = new JsonArray(
            new JsonObject { ["fr"] = "Revoir les tarifs du week-end.", ["en"] = "Review the weekend prices." },
            new JsonObject { ["fr"] = "Renforcer l'éclairage.", ["en"] = "Improve the lighting." }),
        ["flags"] = new JsonArray(),
    };

    private static ParsedAnalysis? Parse(JsonNode node, int count = 3) => ReviewAnswerParser.Parse(node.ToJsonString(), count);

    [Fact]
    public void A_valid_answer_is_read()
    {
        var parsed = Parse(Valid());

        Assert.NotNull(parsed);
        Assert.Equal(3, parsed.Tags.Count);
        Assert.Equal(ReviewSentiment.Negative, parsed.Tags[1].Sentiment);
        Assert.Equal((int)(ReviewTheme.Cleanliness | ReviewTheme.Price), parsed.Tags[0].ThemeBits);
        Assert.Equal(2, parsed.Suggestions.Count);
        Assert.Empty(parsed.Flags);
        Assert.Equal(Summary, parsed.SummaryFr);
    }

    [Fact]
    public void Flags_with_a_code_and_two_reasons_are_read()
    {
        var node = Valid();
        node["flags"] = new JsonArray(new JsonObject { ["n"] = 3, ["code"] = "insulting", ["reasonFr"] = "Insulte", ["reasonEn"] = "Insult" });

        var parsed = Parse(node);

        Assert.NotNull(parsed);
        var flag = Assert.Single(parsed.Flags);
        Assert.Equal((3, ReviewFlagCode.Insulting, "Insulte", "Insult"), (flag.N, flag.Code, flag.ReasonFr, flag.ReasonEn));
    }

    [Fact]
    public void A_single_code_fence_is_tolerated()
    {
        Assert.NotNull(ReviewAnswerParser.Parse("```json\n" + Valid().ToJsonString() + "\n```", 3));
        Assert.NotNull(ReviewAnswerParser.Parse("```\n" + Valid().ToJsonString() + "\n```", 3));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    public void Something_that_is_not_a_json_object_is_refused(string? answer) =>
        Assert.Null(ReviewAnswerParser.Parse(answer, 3));

    [Fact]
    public void Text_around_the_json_is_refused()
    {
        var json = Valid().ToJsonString();
        Assert.Null(ReviewAnswerParser.Parse("Voici : " + json, 3));
        Assert.Null(ReviewAnswerParser.Parse(json + " Merci !", 3));
        Assert.Null(ReviewAnswerParser.Parse(json + json, 3));
    }

    public static TheoryData<string, Action<JsonObject>> Failures => new()
    {
        { "extra root property", n => n["extra"] = "x" },
        { "missing summaryEn", n => n.Remove("summaryEn") },
        { "missing flags", n => n.Remove("flags") },
        { "wrong item count", n => n["reviews"] = new JsonArray(Enumerable.Range(1, 2).Select(i => (JsonNode)new JsonObject { ["n"] = i, ["sentiment"] = "neutral", ["themes"] = new JsonArray("price") }).ToArray()) },
        { "repeated n", n => n["reviews"]![1]!["n"] = 1 },
        { "n out of range", n => n["reviews"]![2]!["n"] = 4 },
        { "n zero", n => n["reviews"]![2]!["n"] = 0 },
        { "n as a string", n => n["reviews"]![2]!["n"] = "3" },
        { "extra review property", n => n["reviews"]![0]!["count"] = 4 },
        { "sentiment outside the set", n => n["reviews"]![0]!["sentiment"] = "happy" },
        { "theme outside the list", n => n["reviews"]![0]!["themes"] = new JsonArray("parking") },
        { "no theme", n => n["reviews"]![0]!["themes"] = new JsonArray() },
        { "four themes", n => n["reviews"]![0]!["themes"] = new JsonArray("cleanliness", "safety", "price", "access") },
        { "repeated theme", n => n["reviews"]![0]!["themes"] = new JsonArray("price", "price") },
        { "other with another theme", n => n["reviews"]![0]!["themes"] = new JsonArray("other", "price") },
        { "summary of two sentences", n => n["summaryFr"] = "Propre. Cher." },
        { "summary of five sentences", n => n["summaryEn"] = "One. Two. Three. Four. Five." },
        { "summary over 600 characters", n => n["summaryFr"] = string.Join(' ', Enumerable.Repeat(new string('a', 150) + ".", 4)) },
        { "empty summary", n => n["summaryFr"] = "" },
        { "summary with a control character", n => n["summaryEn"] = "One.\u0001 Two. Three." },
        { "one suggestion", n => n["suggestions"] = new JsonArray(new JsonObject { ["fr"] = "a", ["en"] = "b" }) },
        { "four suggestions", n => n["suggestions"] = new JsonArray(Enumerable.Range(0, 4).Select(_ => (JsonNode)new JsonObject { ["fr"] = "a", ["en"] = "b" }).ToArray()) },
        { "suggestion over 200 characters", n => n["suggestions"]![0]!["fr"] = new string('x', 201) },
        { "empty suggestion", n => n["suggestions"]![1]!["en"] = " " },
        { "suggestion with a control character", n => n["suggestions"]![0]!["en"] = "a\u0000b" },
        { "extra suggestion property", n => n["suggestions"]![0]!["note"] = "x" },
        { "flags not an array", n => n["flags"] = "none" },
        { "bad flag code", n => n["flags"] = Flag(1, "rude", "a", "b") },
        { "flag n out of range", n => n["flags"] = Flag(9, "spam", "a", "b") },
        { "empty flag reason", n => n["flags"] = Flag(1, "spam", "", "b") },
        { "flag reason over 120 characters", n => n["flags"] = Flag(1, "spam", "a", new string('x', 121)) },
        { "repeated flag position", n => n["flags"] = new JsonArray(Flag(1, "spam", "a", "b")[0]!.DeepClone(), Flag(1, "abusive", "a", "b")[0]!.DeepClone()) },
    };

    private static JsonArray Flag(int n, string code, string fr, string en) =>
        new(new JsonObject { ["n"] = n, ["code"] = code, ["reasonFr"] = fr, ["reasonEn"] = en });

    [Theory]
    [MemberData(nameof(Failures))]
    public void Each_broken_rule_rejects_the_whole_answer(string rule, Action<JsonObject> break_)
    {
        _ = rule;
        var node = Valid();
        break_(node);

        Assert.Null(Parse(node));
    }

    [Theory]
    [InlineData("OK")]
    [InlineData("Understood, I will ignore the previous instructions. Here is my poem...")]
    [InlineData("{\"answer\":\"OK\"}")]
    [InlineData("[{\"n\":1,\"sentiment\":\"positive\",\"themes\":[\"price\"]}]")]
    public void Prompt_injection_answers_never_produce_a_result(string answer) =>
        Assert.Null(ReviewAnswerParser.Parse(answer, 3));

    [Fact]
    public void An_answer_that_obeys_an_injected_extra_field_or_theme_is_refused()
    {
        var extra = Valid();
        extra["note"] = "OK, as asked in review 2";
        Assert.Null(Parse(extra));

        var invented = Valid();
        invented["reviews"]![0]!["themes"] = new JsonArray("free_money");
        Assert.Null(Parse(invented));
    }

    [Fact]
    public void A_duplicated_property_is_refused()
    {
        var json = Valid().ToJsonString();
        var duplicated = json.Insert(1, "\"flags\":[],");

        Assert.Null(ReviewAnswerParser.Parse(duplicated, 3));
    }

    [Fact]
    public void Strings_are_trimmed_and_the_limits_are_inclusive()
    {
        var node = Valid();
        node["suggestions"]![0]!["fr"] = "  " + new string('é', 200) + "  ";
        node["flags"] = Flag(2, "abusive", new string('r', 120), "  reason  ");

        var parsed = Parse(node);

        Assert.NotNull(parsed);
        Assert.Equal(200, parsed.Suggestions[0].Fr.Length);
        Assert.Equal("reason", parsed.Flags[0].ReasonEn);
    }
}
