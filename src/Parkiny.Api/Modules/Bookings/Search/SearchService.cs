using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Search;

/// <summary>
/// « Trouver une place » (004 US1; FR-001–FR-005; research.md R5). M1's published parkings are filtered in
/// memory (opening hours over the whole slot, radius), nearest first, at most 20; free counts come from
/// one query on M2's bookings. Parkings with no free space are listed last, as « Complet ».
/// </summary>
public sealed class SearchService(IParkingDirectory directory, BookingsDbContext db)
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

        var results = new List<ParkingResult>(shown.Count);
        foreach (var (parking, distance) in shown)
        {
            var spaces = await directory.GetSpacesAsync(parking.Id, ct) ?? [];
            var freeSpaces = spaces.Where(s => !s.OutOfService && !taken.Contains(s.Id)).ToList();
            var free = freeSpaces.Count;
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
                PriceNote.SetByM3,
                freeSpaces.Count(s => s.Type == SpaceType.Pmr)));
        }

        // « Complet » last, the order kept otherwise (OrderBy is stable).
        var ordered = results.OrderBy(r => r.Full).ToList();
        return new SearchResponse(ordered, matched.Count > shown.Count, RecommendationRules.Pick(ordered, lat is not null, pmr));
    }
}
