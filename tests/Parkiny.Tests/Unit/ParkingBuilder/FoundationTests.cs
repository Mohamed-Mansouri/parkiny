extern alias client;

using System.Text.Json;
using client::Parkiny.Client.Localization;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// M1 foundation (002 tasks.md T003–T006, T011, T014): JSON shape of the shared contracts, the default
/// <see cref="IFutureBookings"/>, and how the client lists the items of M1 problems.
/// </summary>
public sealed class FoundationTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Enums_are_written_as_strings()
    {
        Assert.Equal("\"Published\"", JsonSerializer.Serialize(ParkingStatus.Published, Web));
        Assert.Equal("\"Pmr\"", JsonSerializer.Serialize(SpaceType.Pmr, Web));
        Assert.Equal("\"OneWay\"", JsonSerializer.Serialize(AisleDirection.OneWay, Web));
        Assert.Equal("\"EntranceExit\"", JsonSerializer.Serialize(EntranceKind.EntranceExit, Web));
    }

    [Fact]
    public void Level_layout_has_the_contract_shape()
    {
        var zoneId = Guid.NewGuid();
        var layout = new LevelLayout(
            [new ZoneDto(zoneId, "A", 400, 300, 600, 100, 0, 10, 90)],
            [new SpaceDto(Guid.NewGuid(), zoneId, "A01", SpaceType.Electric, false, 130, 300, 60, 100, 0)],
            [new AisleDto(Guid.NewGuid(), 400, 400, 600, 60, 0, AisleDirection.OneWay)],
            [new EntranceDto(Guid.NewGuid(), 50, 50, EntranceKind.Entrance)]);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(layout, Web));
        var root = doc.RootElement;

        Assert.Equal(["zones", "spaces", "aisles", "entrances"], root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            ["id", "letter", "x", "y", "width", "length", "rotation", "spaceCount", "angle"],
            root.GetProperty("zones")[0].EnumerateObject().Select(p => p.Name));
        var space = root.GetProperty("spaces")[0];
        Assert.Equal(
            ["id", "zoneId", "code", "type", "outOfService", "x", "y", "width", "length", "rotation"],
            space.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Electric", space.GetProperty("type").GetString());
        Assert.Equal("OneWay", root.GetProperty("aisles")[0].GetProperty("direction").GetString());
        Assert.Equal("Entrance", root.GetProperty("entrances")[0].GetProperty("kind").GetString());

        var back = JsonSerializer.Deserialize<LevelLayout>(root.GetRawText(), Web)!;
        Assert.Equal(layout.Zones, back.Zones);
        Assert.Equal(layout.Spaces, back.Spaces);
        Assert.Equal(layout.Aisles, back.Aisles);
        Assert.Equal(layout.Entrances, back.Entrances);
    }

    [Fact]
    public void Save_parking_request_reads_the_contract_example()
    {
        const string json = """
            {
              "name": "Parking Lac 2",
              "address": "Rue du Lac Léman, Les Berges du Lac, Tunis",
              "latitude": 36.8381, "longitude": 10.2386,
              "alwaysOpen": false,
              "periods": [ { "day": "Monday", "opens": "07:00", "closes": "22:00" },
                           { "day": "Friday", "opens": "18:00", "closes": "02:00" } ]
            }
            """;

        var request = JsonSerializer.Deserialize<SaveParkingRequest>(json, Web)!;

        Assert.Equal("Parking Lac 2", request.Name);
        Assert.Equal(36.8381m, request.Latitude);
        Assert.False(request.AlwaysOpen);
        Assert.Equal([new OpeningPeriodDto("Monday", "07:00", "22:00"), new OpeningPeriodDto("Friday", "18:00", "02:00")], request.Periods!);
    }

    [Fact]
    public void Create_request_gives_its_parking_fields_without_the_level_name()
    {
        var create = new CreateParkingRequest("P", "Some address", 1m, 2m, true, [], "Niveau 0");

        Assert.Equal(new SaveParkingRequest("P", "Some address", 1m, 2m, true, []), create.Parking);
    }

    [Fact]
    public void Board_matches_research_B5_and_B6()
    {
        Assert.Equal((2400d, 1400d, 10d), (Board.Width, Board.Height, Board.Snap));
        Assert.Equal((25, 200), (Board.MinZoomPercent, Board.MaxZoomPercent));
        Assert.Equal(20d, Board.MinSpaceSize);
    }

    [Fact]
    public async Task Until_M2_exists_nothing_has_future_bookings()
    {
        var bookings = new NoFutureBookings();
        var spaces = new[] { Guid.NewGuid(), Guid.NewGuid() };

        Assert.Empty(await bookings.BookedSpacesAsync(spaces));
        Assert.False(await bookings.HasAnyAsync(Guid.NewGuid()));
    }

    [Fact]
    public void Publish_incomplete_lists_each_known_missing_item_localized()
    {
        var items = ProblemMessages.ListItems(
            BuilderProblemTypes.PublishIncomplete,
            [PublishMissing.Location, "something_new", PublishMissing.Entrance],
            null,
            key => "<" + key + ">");

        Assert.Equal(["<PublishMissing_location>", "<PublishMissing_entrance>"], items);
    }

    [Theory]
    [InlineData(BuilderProblemTypes.SpacesBooked)]
    [InlineData(BuilderProblemTypes.DuplicateSpaceCode)]
    public void Space_code_problems_list_the_codes(string type) =>
        Assert.Equal(["A01", "B02"], ProblemMessages.ListItems(type, null, ["A01", "B02"], key => key));

    [Theory]
    [InlineData(BuilderProblemTypes.NotPublished)]
    [InlineData("validation")]
    [InlineData(null)]
    public void Other_problems_list_nothing(string? type) =>
        Assert.Empty(ProblemMessages.ListItems(type, ["name"], ["A01"], key => key));

    [Fact]
    public void Every_M1_problem_type_is_known_to_the_client() =>
        Assert.All(BuilderProblemTypes.All, code => Assert.Contains(code, ProblemMessages.Codes));
}
