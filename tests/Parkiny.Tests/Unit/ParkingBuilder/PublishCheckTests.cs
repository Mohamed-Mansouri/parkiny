using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// The publishing check (002 tasks.md T062; FR-015, SC-007; research.md B14, D4, D5): every missing
/// item is named, in contract order; "open 24/7" needs no period; an entrance or in-service space on a
/// removed level doesn't count; any entrance kind counts.
/// </summary>
public sealed class PublishCheckTests
{
    private static readonly OpeningPeriodDto Monday = new("Monday", "07:00", "22:00");

    private static SaveParkingRequest Complete(
        string? name = "Parking Lac 2",
        string? address = "Rue du Lac Léman, Tunis",
        decimal? latitude = 36.8381m,
        decimal? longitude = 10.2386m,
        bool alwaysOpen = false,
        IReadOnlyList<OpeningPeriodDto>? periods = null) =>
        new(name, address, latitude, longitude, alwaysOpen, periods ?? [Monday]);

    private static PublishLevel Level(
        bool removed = false, IReadOnlyList<PublishSpace>? spaces = null, IReadOnlyList<EntranceKind>? entrances = null) =>
        new(removed, spaces ?? [new PublishSpace(OutOfService: false)], entrances ?? [EntranceKind.Entrance]);

    [Fact]
    public void A_complete_parking_misses_nothing() =>
        Assert.Empty(PublishCheck.Missing(Complete(), [Level()]));

    public static TheoryData<SaveParkingRequest, string> MissingOne => new()
    {
        { Complete(name: ""), PublishMissing.Name },
        { Complete(name: "A"), PublishMissing.Name },
        { Complete(address: "  "), PublishMissing.Address },
        { Complete(latitude: null, longitude: null), PublishMissing.Location },
        { Complete(longitude: null), PublishMissing.Location },
        { Complete(periods: []), PublishMissing.OpeningHours },
    };

    [Theory]
    [MemberData(nameof(MissingOne))]
    public void Each_missing_detail_is_named_alone(SaveParkingRequest parking, string code) =>
        Assert.Equal([code], PublishCheck.Missing(parking, [Level()]));

    [Fact]
    public void Open_24_7_needs_no_period_and_every_day_closed_is_missing_opening_hours()
    {
        Assert.Empty(PublishCheck.Missing(Complete(alwaysOpen: true, periods: []), [Level()]));
        Assert.Equal([PublishMissing.OpeningHours], PublishCheck.Missing(Complete(periods: []), [Level()]));
    }

    [Fact]
    public void Only_out_of_service_or_removed_spaces_miss_an_in_service_space()
    {
        var spaces = new[] { new PublishSpace(OutOfService: true), new PublishSpace(OutOfService: false, Removed: true) };

        Assert.Equal([PublishMissing.InServiceSpace], PublishCheck.Missing(Complete(), [Level(spaces: spaces)]));
        Assert.Equal([PublishMissing.InServiceSpace], PublishCheck.Missing(Complete(), [Level(spaces: [])]));
    }

    [Fact]
    public void An_entrance_or_space_on_a_removed_level_does_not_count()
    {
        var levels = new[]
        {
            Level(removed: true),
            Level(spaces: [new PublishSpace(OutOfService: false)], entrances: []),
        };
        Assert.Equal([PublishMissing.Entrance], PublishCheck.Missing(Complete(), levels));

        var spacesOnRemoved = new[] { Level(removed: true), Level(spaces: [], entrances: [EntranceKind.Exit]) };
        Assert.Equal([PublishMissing.InServiceSpace], PublishCheck.Missing(Complete(), spacesOnRemoved));
    }

    [Theory]
    [InlineData(EntranceKind.Entrance)]
    [InlineData(EntranceKind.Exit)]
    [InlineData(EntranceKind.EntranceExit)]
    public void Any_entrance_kind_counts(EntranceKind kind) =>
        Assert.Empty(PublishCheck.Missing(Complete(), [Level(entrances: [kind])]));

    [Fact]
    public void Space_and_entrance_may_be_on_different_levels() =>
        Assert.Empty(PublishCheck.Missing(Complete(), [Level(entrances: []), Level(spaces: [])]));

    [Fact]
    public void Everything_missing_is_listed_at_once_in_contract_order()
    {
        var empty = new SaveParkingRequest(null, null, null, null, false, null);

        Assert.Equal(PublishMissing.All, PublishCheck.Missing(empty, []));
    }
}
