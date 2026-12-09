using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// A level's layout on its own (002 tasks.md T036, data-model.md Zone / Space / Aisle / Entrance, research.md
/// B7, B13): codes, duplicates in the layout, sizes and board limits, enum values, auto-fill settings;
/// errors keyed by element and field (<c>spaces[1].code</c>).
/// </summary>
public sealed class LayoutValidationTests
{
    private static readonly Guid ZoneId = Guid.NewGuid();

    private static ZoneDto Zone(string letter = "A", double x = 400, double y = 300, double width = 600, double length = 100,
        double rotation = 0, int? count = null, int? angle = null) =>
        new(Guid.NewGuid(), letter, x, y, width, length, rotation, count, angle);

    private static SpaceDto Space(string code = "A01", Guid? zoneId = null, double x = 100, double y = 100, double width = 50,
        double length = 100, double rotation = 0, SpaceType type = SpaceType.Standard) =>
        new(Guid.NewGuid(), zoneId, code, type, false, x, y, width, length, rotation);

    private static AisleDto Aisle(double x = 600, double y = 600, double width = 70, double length = 500, double rotation = 270,
        AisleDirection direction = AisleDirection.OneWay) =>
        new(Guid.NewGuid(), x, y, width, length, rotation, direction);

    private static LevelLayout Layout(
        IReadOnlyList<ZoneDto>? zones = null,
        IReadOnlyList<SpaceDto>? spaces = null,
        IReadOnlyList<AisleDto>? aisles = null,
        IReadOnlyList<EntranceDto>? entrances = null) =>
        new(zones ?? [], spaces ?? [], aisles ?? [], entrances ?? []);

    [Fact]
    public void A_complete_level_is_valid()
    {
        var zone = Zone() with { Id = ZoneId };
        var layout = Layout(
            [zone],
            [Space("A01", ZoneId, x: 400, y: 300), Space("P-1", type: SpaceType.Electric)],
            [Aisle()],
            [new EntranceDto(Guid.NewGuid(), 0, 700, EntranceKind.EntranceExit)]);

        Assert.Empty(LayoutValidation.Validate(layout));
        Assert.Empty(LayoutValidation.Validate(LevelLayout.Empty));
    }

    [Theory]
    [InlineData("a01", true)]
    [InlineData(" B-12 ", true)]
    [InlineData("ABCDEFGHIJ", true)]
    [InlineData("ABCDEFGHIJK", false)]
    [InlineData("A 01", false)]
    [InlineData("A_01", false)]
    [InlineData("É01", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void Codes_are_letters_digits_and_dash_up_to_ten(string code, bool valid)
    {
        Assert.Equal(valid, LayoutValidation.IsValidCode(code));
        var errors = LayoutValidation.Validate(Layout(spaces: [Space("A02"), Space(code)]));
        Assert.Equal(valid ? [] : ["spaces[1].code"], errors.Keys);
    }

    [Fact]
    public void Codes_are_upper_cased_and_trimmed()
    {
        Assert.Equal("A-01", LayoutValidation.NormalizeCode(" a-01 "));
        var normalized = LayoutValidation.Normalize(Layout([Zone(" b ")], [Space(" a01 ")]));
        Assert.Equal("A01", normalized.Spaces[0].Code);
        Assert.Equal("B", normalized.Zones[0].Letter);
    }

    [Fact]
    public void A_code_used_twice_in_the_layout_is_refused_whatever_its_case() =>
        Assert.Equal(["spaces[2].code"], LayoutValidation.Validate(Layout(spaces: [Space("A01"), Space("A02"), Space("a01")])).Keys);

    [Fact]
    public void A_zone_letter_used_twice_or_malformed_is_refused()
    {
        Assert.Equal(["zones[1].letter"], LayoutValidation.Validate(Layout([Zone("A"), Zone("a", y: 600)])).Keys);
        Assert.Equal(["zones[0].letter"], LayoutValidation.Validate(Layout([Zone("A1")])).Keys);
        Assert.Equal(["zones[0].letter"], LayoutValidation.Validate(Layout([Zone("ABCD")])).Keys);
    }

    public static TheoryData<SpaceDto, string> BadSpaces => new()
    {
        { Space(width: 0), "spaces[0].width" },
        { Space(length: -5), "spaces[0].length" },
        { Space(width: double.NaN), "spaces[0].width" },
        { Space(x: 10), "spaces[0].position" }, // half of it is left of the board
        { Space(x: Board.Width - 20), "spaces[0].position" },
        { Space(y: Board.Height), "spaces[0].position" },
        { Space(x: 40, y: 100, rotation: 90), "spaces[0].position" }, // turned, it is 100 wide
        { Space(zoneId: Guid.NewGuid()), "spaces[0].zoneId" }, // a zone that isn't on the level
        { Space(type: (SpaceType)7), "spaces[0].type" },
    };

    [Theory]
    [MemberData(nameof(BadSpaces))]
    public void A_space_must_have_a_size_be_on_the_board_and_have_known_values(SpaceDto space, string key) =>
        Assert.Equal([key], LayoutValidation.Validate(Layout(spaces: [space])).Keys);

    [Fact]
    public void A_turned_shape_inside_the_board_is_valid() =>
        Assert.Empty(LayoutValidation.Validate(Layout(spaces: [Space(x: 50, y: 100, rotation: 90)])));

    public static TheoryData<ZoneDto, string> BadZones => new()
    {
        { Zone(count: 0), "zones[0].spaceCount" },
        { Zone(count: -3), "zones[0].spaceCount" },
        { Zone(angle: 30), "zones[0].angle" },
        { Zone(x: Board.Width), "zones[0].position" },
        { Zone(width: 0), "zones[0].width" },
    };

    [Theory]
    [MemberData(nameof(BadZones))]
    public void A_zone_must_have_a_size_be_on_the_board_and_valid_auto_fill_settings(ZoneDto zone, string key) =>
        Assert.Equal([key], LayoutValidation.Validate(Layout([zone])).Keys);

    [Theory]
    [InlineData(90)]
    [InlineData(60)]
    [InlineData(45)]
    [InlineData(0)]
    public void Auto_fill_angles_are_90_60_45_and_0(int angle) =>
        Assert.Empty(LayoutValidation.Validate(Layout([Zone(count: 10, angle: angle)])));

    [Fact]
    public void Aisles_and_entrances_need_known_values_and_the_board()
    {
        var errors = LayoutValidation.Validate(Layout(
            aisles: [Aisle(direction: (AisleDirection)5), Aisle(length: 0)],
            entrances: [new EntranceDto(Guid.NewGuid(), -1, 10, EntranceKind.Exit), new EntranceDto(Guid.NewGuid(), 5, 5, (EntranceKind)9)]));

        Assert.Equal(
            new[] { "aisles[0].direction", "aisles[1].length", "entrances[0].position", "entrances[1].kind" }.Order(),
            errors.Keys.Order());
    }

    [Fact]
    public void Each_element_needs_its_own_id()
    {
        var space = Space();
        var errors = LayoutValidation.Validate(Layout(
            [Zone() with { Id = space.Id }],
            [space, Space("A02") with { Id = Guid.Empty }]));

        Assert.Equal(new[] { "spaces[0].id", "spaces[1].id" }.Order(), errors.Keys.Order());
    }

    [Fact]
    public void Missing_lists_count_as_empty() =>
        Assert.Empty(LayoutValidation.Validate(new LevelLayout(null!, null!, null!, null!)));
}
