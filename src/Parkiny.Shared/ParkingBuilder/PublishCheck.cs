namespace Parkiny.Shared.ParkingBuilder;

/// <summary>A space as the publishing check sees it.</summary>
public sealed record PublishSpace(bool OutOfService, bool Removed = false);

/// <summary>A level as the publishing check sees it: its spaces and the kinds of its entrances/exits.</summary>
public sealed record PublishLevel(bool Removed, IReadOnlyList<PublishSpace> Spaces, IReadOnlyList<EntranceKind> Entrances);

/// <summary>
/// The publishing check (FR-015, SC-007; research.md B14; data-model.md "Derived values"): every item a
/// parking still misses before it can be published, as <see cref="PublishMissing"/> codes in their
/// contract order. Empty = it can be published. Pure, so the API and the tests share it.
/// </summary>
public static class PublishCheck
{
    /// <summary>
    /// What <paramref name="parking"/> misses: a valid name and address, a map location, opening hours
    /// ("open 24/7", or at least one valid open period), at least one in-service space and at least one
    /// entrance/exit of any kind, on levels that aren't removed.
    /// </summary>
    public static IReadOnlyList<string> Missing(SaveParkingRequest parking, IEnumerable<PublishLevel> levels)
    {
        ArgumentNullException.ThrowIfNull(parking);
        ArgumentNullException.ThrowIfNull(levels);

        var errors = ParkingValidation.Validate(parking);
        var live = levels.Where(l => !l.Removed).ToList();
        var missing = new List<string>();

        if (errors.ContainsKey(ParkingValidation.NameField))
        {
            missing.Add(PublishMissing.Name);
        }

        if (errors.ContainsKey(ParkingValidation.AddressField))
        {
            missing.Add(PublishMissing.Address);
        }

        if (parking.Latitude is null || parking.Longitude is null || errors.ContainsKey(ParkingValidation.LocationField))
        {
            missing.Add(PublishMissing.Location);
        }

        if (!parking.AlwaysOpen && !(OpeningHours.TryParse(parking.Periods, out var periods) && periods.Count > 0))
        {
            missing.Add(PublishMissing.OpeningHours);
        }

        if (!live.Any(l => l.Spaces.Any(s => !s.Removed && !s.OutOfService)))
        {
            missing.Add(PublishMissing.InServiceSpace);
        }

        if (!live.Any(l => l.Entrances.Count > 0))
        {
            missing.Add(PublishMissing.Entrance);
        }

        return missing;
    }
}
