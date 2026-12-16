using Parkiny.Api.Modules.Bookings.Assistant;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>Reading the assistant's output (007 T007; FR-004, contracts/assistant.md).</summary>
public sealed class AssistantAnswerParserTests
{
    [Fact]
    public void The_cli_wrapper_gives_its_result_text()
    {
        Assert.Equal("{}", AssistantAnswerParser.ResultText("""{"type":"result","subtype":"success","is_error":false,"result":"{}"}"""));
        Assert.Equal("x", AssistantAnswerParser.ResultText("""[{"type":"system"},{"type":"result","subtype":"success","result":"x"}]"""));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"type":"result","is_error":true,"result":"Credit balance is too low"}""")]
    [InlineData("""{"type":"result","subtype":"error_max_turns","result":"{}"}""")]
    [InlineData("""{"type":"result","subtype":"success"}""")]
    [InlineData("""[{"type":"system"}]""")]
    public void A_failed_or_unreadable_cli_output_is_unavailable(string stdout) =>
        Assert.Throws<AssistantUnavailableException>(() => AssistantAnswerParser.ResultText(stdout));

    [Fact]
    public void Every_field_is_read()
    {
        var answer = AssistantAnswerParser.ParseAnswer(
            """{"place":" Tunis City ","myPosition":true,"day":"Tomorrow","start":"9:00","end":"11:30","durationMinutes":120,"pmr":true,"vehicle":"motorcycle"}""");

        Assert.Equal(new AssistantAnswer("Tunis City", true, "tomorrow", new TimeOnly(9, 0), new TimeOnly(11, 30), 120, true, VehicleType.Motorcycle), answer);
    }

    [Fact]
    public void A_json_fence_is_tolerated()
    {
        var answer = AssistantAnswerParser.ParseAnswer("```json\n{\"day\":\"today\"}\n```");

        Assert.Equal("today", answer.Day);
    }

    [Fact]
    public void Values_of_the_wrong_kind_or_out_of_range_are_dropped_one_by_one()
    {
        var answer = AssistantAnswerParser.ParseAnswer(
            """{"place":42,"myPosition":"yes","day":"next week","start":"25:00","end":"9h","durationMinutes":1.5,"pmr":"true","vehicle":"bicycle","extra":"ignored"}""");

        Assert.Equal(AssistantAnswer.Empty, answer);
    }

    [Theory]
    [InlineData("""{"day":"2027-02-31"}""")]
    [InlineData("""{"durationMinutes":0}""")]
    [InlineData("""{"durationMinutes":20000}""")]
    [InlineData("[1,2,3]")]
    [InlineData("I'd be happy to help! You want tomorrow at 9.")]
    [InlineData("""{"place":"" }""")]
    public void Impossible_or_non_object_answers_give_nothing(string text) =>
        Assert.Equal(AssistantAnswer.Empty, AssistantAnswerParser.ParseAnswer(text));

    [Fact]
    public void A_place_longer_than_100_characters_is_dropped() =>
        Assert.Null(AssistantAnswerParser.ParseAnswer($$"""{"place":"{{new string('a', 101)}}"}""").Place);

    [Theory]
    [InlineData("24:00", 0, 0)]
    [InlineData("07:05", 7, 5)]
    [InlineData("7:05", 7, 5)]
    public void Times_are_read_on_24_hours(string text, int hour, int minute) =>
        Assert.Equal(new TimeOnly(hour, minute), AssistantAnswerParser.ReadTime(text));
}
