using Parkiny.Api.Modules.Bookings.Search;
using Parkiny.Shared.Bookings;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>« Recommandé » (007 T025; US3, FR-014, clarification 4, research.md R11).</summary>
public sealed class RecommendationRulesTests
{
    private static ParkingResult Result(string name, double? km, int free, int freePmr = 0) =>
        new(Guid.NewGuid(), name, "", 36.8m, 10.2m, km, free, free == 0, true, [], PriceNote.SetByM3, freePmr);

    [Fact]
    public void With_a_place_the_nearest_with_free_spaces_wins()
    {
        ParkingResult[] results = [Result("Full", 0.2, 0), Result("Near", 0.8, 3), Result("Far", 2.5, 40)];

        var pick = RecommendationRules.Pick(results, hasPlace: true, pmr: false);

        Assert.Equal(new Recommendation(results[1].Id, AssistRules.ReasonNearest, false), pick);
    }

    [Fact]
    public void Without_a_place_the_most_free_spaces_wins()
    {
        ParkingResult[] results = [Result("A", null, 3), Result("B", null, 12), Result("C", null, 12)];

        var pick = RecommendationRules.Pick(results, hasPlace: false, pmr: false);

        Assert.Equal(new Recommendation(results[1].Id, AssistRules.ReasonMostFree, false), pick); // tie: list order
    }

    [Fact]
    public void A_distance_tie_goes_to_more_free_spaces()
    {
        ParkingResult[] results = [Result("A", 1.0, 2), Result("B", 1.0, 9)];

        Assert.Equal(results[1].Id, RecommendationRules.Pick(results, true, false)!.ParkingId);
    }

    [Fact]
    public void With_pmr_a_parking_with_a_free_pmr_space_wins_over_a_nearer_one()
    {
        ParkingResult[] results = [Result("Near", 0.5, 10), Result("Pmr", 1.5, 4, freePmr: 1), Result("Far pmr", 3, 9, freePmr: 2)];

        var pick = RecommendationRules.Pick(results, hasPlace: true, pmr: true);

        Assert.Equal(new Recommendation(results[1].Id, AssistRules.ReasonNearest, true), pick);
    }

    [Fact]
    public void With_pmr_and_no_free_pmr_space_anywhere_the_usual_rule_applies()
    {
        ParkingResult[] results = [Result("Near", 0.5, 10), Result("Far", 1.5, 4)];

        Assert.Equal(new Recommendation(results[0].Id, AssistRules.ReasonNearest, false), RecommendationRules.Pick(results, true, true));
    }

    [Fact]
    public void Fewer_than_two_parkings_with_free_spaces_gives_no_badge()
    {
        Assert.Null(RecommendationRules.Pick([Result("Only", 0.5, 3), Result("Full", 0.2, 0)], true, false));
        Assert.Null(RecommendationRules.Pick([], false, false));
    }
}
