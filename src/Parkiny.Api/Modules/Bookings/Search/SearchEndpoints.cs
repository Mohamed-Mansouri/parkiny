using System.Globalization;

namespace Parkiny.Api.Modules.Bookings.Search;

/// <summary><c>GET /api/bookings/search</c> (004 contracts/api.md, US1; 007: <c>pmr</c> for the recommendation).</summary>
public static class SearchEndpoints
{
    public static RouteGroupBuilder MapSearchEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/search", SearchAsync);
        return group;
    }

    private static async Task<IResult> SearchAsync(
        string? startDate, string? start, string? endDate, string? end, string? lat, string? lng, string? radiusKm, string? pmr,
        SearchService search, TimeProvider time, CancellationToken ct)
    {
        var invalid = new List<string>();
        var latitude = ReadNumber(lat, -90, 90, "lat", invalid);
        var longitude = ReadNumber(lng, -180, 180, "lng", invalid);
        if ((latitude is null) != (longitude is null) && invalid.Count == 0)
        {
            invalid.Add(latitude is null ? "lat" : "lng"); // a place needs both
        }

        var radius = SearchRules.DefaultRadiusKm;
        if (!string.IsNullOrWhiteSpace(radiusKm)
            && (!int.TryParse(radiusKm, NumberStyles.None, CultureInfo.InvariantCulture, out radius) || !SearchRules.Radii.Contains(radius)))
        {
            invalid.Add("radiusKm");
        }

        var pmrWanted = pmr switch
        {
            null or "" or "false" or "0" => false,
            "true" or "1" => true,
            _ => (bool?)null,
        };
        if (pmrWanted is null)
        {
            invalid.Add("pmr");
        }

        if (invalid.Count > 0)
        {
            return BookingProblems.Validation([.. invalid]);
        }

        var (slot, error) = BookingProblems.ReadSlot(startDate, start, endDate, end, time);
        if (error != Shared.Bookings.SlotError.None)
        {
            return BookingProblems.Slot(error);
        }

        return Results.Ok(await search.SearchAsync(slot, latitude, longitude, radius, pmrWanted ?? false, ct));
    }

    private static double? ReadNumber(string? text, double min, double max, string field, List<string> invalid)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max)
        {
            return value;
        }

        invalid.Add(field);
        return null;
    }
}
