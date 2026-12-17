using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Search;

/// <summary>
/// « Recommandé » (007 US3, FR-014, clarification 4, research.md R11): plain rules on data already shown,
/// no AI. Only when at least two listed parkings have free spaces. With « Place PMR », only those with a
/// free PMR space when any has one. The nearest with a place (ties: more free spaces, then list order),
/// otherwise the most free spaces (ties: list order). 005 (spec Assumptions): a parking without rates
/// (<see cref="PriceNote.RatesNotSet"/>) can't be booked, so it is never recommended.
/// </summary>
public static class RecommendationRules
{
    public static Recommendation? Pick(IReadOnlyList<ParkingResult> results, bool hasPlace, bool pmr)
    {
        var candidates = results.Select((r, index) => (Result: r, Index: index)).Where(x => x.Result.FreeSpaces > 0 && x.Result.PriceNote != PriceNote.RatesNotSet).ToList();
        if (candidates.Count < 2)
        {
            return null;
        }

        if (pmr && candidates.Any(x => x.Result.FreePmrSpaces > 0))
        {
            candidates = [.. candidates.Where(x => x.Result.FreePmrSpaces > 0)];
        }

        var best = hasPlace
            ? candidates.OrderBy(x => x.Result.DistanceKm ?? double.MaxValue).ThenByDescending(x => x.Result.FreeSpaces).ThenBy(x => x.Index).First()
            : candidates.OrderByDescending(x => x.Result.FreeSpaces).ThenBy(x => x.Index).First();

        return new Recommendation(
            best.Result.Id,
            hasPlace ? AssistRules.ReasonNearest : AssistRules.ReasonMostFree,
            pmr && best.Result.FreePmrSpaces > 0);
    }
}
