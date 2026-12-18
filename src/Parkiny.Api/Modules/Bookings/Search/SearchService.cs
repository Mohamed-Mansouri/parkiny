using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Reviews.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Search;

/// <summary>
/// « Trouver une place » (004 US1; FR-001–FR-005; research.md R5). M1's published parkings are filtered in
/// memory (opening hours over the whole slot, radius), nearest first, at most 20; free counts come from
/// one query on M2's bookings. Parkings with no free space are listed last, as « Complet ». 005 (FR-009): each
/// result carries the slot's price, from the rates M3 gives in one call (<see cref="IBookingPricing"/>).
/// </summary>
public sealed class SearchService(IParkingDirectory directory, BookingsDbContext db, IBookingPricing pricing, IReviewsDirectory reviews)
{
    /// <summary>
    /// The parkings for a valid slot. With no place (<paramref name="lat"/> / <paramref name="lng"/> null)
    /// there is no radius and the list is sorted by name (spec US1 scenario 8). 007: free PMR counts and the
    /// « Recommandé » parking (<see cref="RecommendationRules"/>; <paramref name="pmr"/> only changes that).
    /// </summary>
    public async Task<SearchResponse> SearchAsync(LocalSlot slot, double? lat, double? lng, int radiusKm, bool pmr = false, CancellationToken ct = default)
    {
        var parkings = await directory.GetPublishedAsync(ct);
        var open = parkings.Where(p => SearchRules.IsOpenForSlot(p.AlwaysOpen, p.OpeningPeriods, slot.StartLocal, slot.EndLocal));

        var matched = (lat, lng) is ({ } la, { } ln)
            ? open
                .Select(p => (Parking: p, Distance: (double?)SearchRules.DistanceKm(la, ln, (double)p.Latitude, (double)p.Longitude)))
                .Where(x => x.Distance <= radiusKm)
                .OrderBy(x => x.Distance)
                .ThenBy(x => x.Parking.Name, StringComparer.CurrentCulture)
                .ToList()
            : open
                .Select(p => (Parking: p, Distance: (double?)null))
                .OrderBy(x => x.Parking.Name, StringComparer.CurrentCulture)
                .ToList();

        var shown = matched.Take(SearchRules.MaxResults).ToList();
        var (startUtc, endUtc) = (TunisTime.ToUtc(slot.StartLocal), TunisTime.ToUtc(slot.EndLocal));
        var taken = await db.TakenSpacesAsync(shown.Select(x => x.Parking.Id).ToList(), startUtc, endUtc, ct);
        var rates = pricing.Enabled ? await pricing.RatesAsync(shown.Select(x => x.Parking.Id).ToList(), ct) : null;
        var ratings = await RatingsAsync(shown.Select(x => x.Parking.Id).ToList(), ct);

        var results = new List<ParkingResult>(shown.Count);
        foreach (var (parking, distance) in shown)
        {
            var spaces = await directory.GetSpacesAsync(parking.Id, ct) ?? [];
            var freeSpaces = spaces.Where(s => !s.OutOfService && !taken.Contains(s.Id)).ToList();
            var free = freeSpaces.Count;
            var (note, priceFrom, varies) = Price(rates, parking.Id, spaces, freeSpaces, startUtc, endUtc);
            results.Add(new ParkingResult(
                parking.Id,
                parking.Name,
                parking.Address,
                parking.Latitude,
                parking.Longitude,
                distance is { } d ? Math.Round(d, 2) : null,
                free,
                free == 0,
                parking.AlwaysOpen,
                parking.OpeningPeriods.Select(OpeningHours.ToDto).ToList(),
                note,
                freeSpaces.Count(s => s.Type == SpaceType.Pmr),
                priceFrom,
                varies,
                ratings.TryGetValue(parking.Id, out var rating) ? rating.Average : (double?)null,
                rating?.Count ?? 0));
        }

        // « Complet » last, the order kept otherwise (OrderBy is stable).
        var ordered = results.OrderBy(r => r.Full).ToList();
        return new SearchResponse(ordered, matched.Count > shown.Count, RecommendationRules.Pick(ordered, lat is not null, pmr));
    }

    /// <summary>
    /// 006 (D3): the page's ratings in <b>one</b> call to M4. Any failure leaves the ratings empty: the search still
    /// answers, without stars (spec US2.5).
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, RatingSummary>> RatingsAsync(IReadOnlyCollection<Guid> parkingIds, CancellationToken ct)
    {
        try
        {
            return await reviews.GetRatingsAsync(parkingIds, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return new Dictionary<Guid, RatingSummary>();
        }
    }

    /// <summary>
    /// A result's price (FR-009): the slot at the lowest rate among the rated types with free spaces; for a
    /// full parking (or when no free type is rated) among its in-service spaces. Null price with
    /// <see cref="PriceNote.RatesNotSet"/> when no type is rated; the placeholder when no pricing module is on.
    /// </summary>
    private (string Note, int? PriceFrom, bool Varies) Price(
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<SpaceType, int>>? rates,
        Guid parkingId,
        IReadOnlyList<PublishedSpace> spaces,
        IReadOnlyList<PublishedSpace> freeSpaces,
        DateTime startUtc,
        DateTime endUtc)
    {
        if (rates is null)
        {
            return (PriceNote.SetByM3, null, false);
        }

        var parkingRates = rates.GetValueOrDefault(parkingId);
        var ratedFree = RatedRates(parkingRates, freeSpaces);
        var chosen = ratedFree.Count > 0 ? ratedFree : RatedRates(parkingRates, spaces.Where(s => !s.OutOfService));
        return chosen.Count == 0
            ? (PriceNote.RatesNotSet, null, false)
            : (PriceNote.Price, pricing.Price(chosen.Min(), startUtc, endUtc), chosen.Distinct().Count() > 1);
    }

    private static List<int> RatedRates(IReadOnlyDictionary<SpaceType, int>? rates, IEnumerable<PublishedSpace> spaces) =>
        rates is null
            ? []
            : spaces.Select(s => s.Type).Distinct().Where(rates.ContainsKey).Select(t => rates[t]).ToList();
}
