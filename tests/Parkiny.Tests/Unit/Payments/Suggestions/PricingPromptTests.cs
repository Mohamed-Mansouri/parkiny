using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.Payments.Suggestions;

/// <summary><see cref="PricingPrompt"/> (008 T017, SC-003): only numbers and type names reach the model.</summary>
public sealed class PricingPromptTests
{
    private static PricingInput Input() => new(
        30, 42, 8, 4,
        [new PricingTypeInput(SpaceType.Standard, 40, 2000, 86), new PricingTypeInput(SpaceType.Pmr, 4, 2500, 22)],
        Enumerable.Range(0, 24).Select(h => h * 3).ToList(),
        [70, 68, 66, 71, 82, 40, 25]);

    [Fact]
    public void The_prompt_holds_the_numbers_and_the_type_names()
    {
        var prompt = PricingPrompt.Build(Input());

        Assert.Contains("\"bookings\": 42", prompt);
        Assert.Contains("\"cancelledPercent\": 8", prompt);
        Assert.Contains("\"type\": \"standard\", \"spaces\": 40, \"currentRateTnd\": 2.000, \"occupancyPercent\": 86", prompt);
        Assert.Contains("\"type\": \"pmr\"", prompt);
        Assert.Contains("\"currentRateTnd\": 2.500", prompt);
        Assert.Contains("\"friday\": 82", prompt);
        Assert.Contains("last 30 days", prompt);
        Assert.DoesNotContain("{numbers}", prompt);
        Assert.DoesNotContain("{windowDays}", prompt);
    }

    [Fact]
    public void The_prompt_holds_no_name_address_id_email_or_plate()
    {
        var prompt = PricingPrompt.Build(Input());

        foreach (var forbidden in new[] { "Parking Lac", "Rue du Lac", "@", "123TU4567", "Samia" })
        {
            Assert.DoesNotContain(forbidden, prompt);
        }

        Assert.DoesNotMatch(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", prompt);
    }

    [Fact]
    public void The_same_input_gives_the_same_text()
    {
        Assert.Equal(PricingPrompt.Build(Input()), PricingPrompt.Build(Input()));
    }

    [Fact]
    public void The_prompt_asks_for_the_strict_answer_format()
    {
        var prompt = PricingPrompt.Template;

        Assert.Contains("30 %", prompt);
        Assert.Contains("200 characters", prompt);
        Assert.Contains("reasonFr", prompt);
        Assert.Contains("reasonEn", prompt);
        Assert.Contains("JSON object only", prompt);
    }
}
