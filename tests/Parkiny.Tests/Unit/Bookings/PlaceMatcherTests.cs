using Parkiny.Api.Modules.Bookings.Assistant;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>The place phrase against published parkings only (007 T009; FR-008, clarification 2, research.md R7).</summary>
public sealed class PlaceMatcherTests
{
    internal static readonly PlaceCandidate[] Parkings =
    [
        new(Guid.NewGuid(), "Parking Tunis City", "Route de la Marsa, Tunis", 36.8381m, 10.2386m),
        new(Guid.NewGuid(), "Parking Les Berges du Lac 2", "Rue du Lac Windermere, Les Berges du Lac, Tunis", 36.8433m, 10.2710m),
        new(Guid.NewGuid(), "Parking Gare de Tunis", "Place Barcelone, Tunis", 36.7950m, 10.1800m),
        new(Guid.NewGuid(), "Parking Centre Urbain Nord", "Boulevard de la Terre, Centre Urbain Nord, Tunis", 36.8460m, 10.1970m),
    ];

    [Theory]
    [InlineData("Tunis City", "Parking Tunis City")]
    [InlineData("près de tunis city", "Parking Tunis City")]
    [InlineData("Lac 2", "Parking Les Berges du Lac 2")]
    [InlineData("Gare de Tunis", "Parking Gare de Tunis")]
    [InlineData("la gare", "Parking Gare de Tunis")]
    [InlineData("CENTRE-URBAIN-NORD", "Parking Centre Urbain Nord")]
    [InlineData("Place Barcelone", "Parking Gare de Tunis")] // by its address
    [InlineData("boulevard de la terre", "Parking Centre Urbain Nord")]
    public void The_best_word_match_wins(string phrase, string expected) =>
        Assert.Equal(expected, PlaceMatcher.Match(phrase, Parkings)?.Name);

    [Fact]
    public void Accents_and_case_are_ignored()
    {
        PlaceCandidate[] parkings = [new(Guid.NewGuid(), "Parking Médina", "Bab Bhar, Tunis", 36.8m, 10.17m)];

        Assert.Equal("Parking Médina", PlaceMatcher.Match("la medina", parkings)?.Name);
        Assert.Equal("Parking Médina", PlaceMatcher.Match("MÉDINA", parkings)?.Name);
    }

    [Fact]
    public void A_tie_keeps_the_first_by_name()
    {
        PlaceCandidate[] parkings =
        [
            new(Guid.NewGuid(), "Parking Marsa B", "La Marsa", 36.88m, 10.32m),
            new(Guid.NewGuid(), "Parking Marsa A", "La Marsa", 36.88m, 10.32m),
        ];

        Assert.Equal("Parking Marsa A", PlaceMatcher.Match("Marsa", parkings)?.Name);
    }

    [Theory]
    [InlineData("Sousse")]
    [InlineData("le parking")]
    [InlineData("")]
    [InlineData(null)]
    public void No_word_in_common_is_no_match(string? phrase) => Assert.Null(PlaceMatcher.Match(phrase, Parkings));
}
