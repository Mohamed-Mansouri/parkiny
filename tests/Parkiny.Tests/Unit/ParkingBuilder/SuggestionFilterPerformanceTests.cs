using System.Diagnostics;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// 003 T061 (plan.md "Performance Goals"): the overlap filter and the acceptance of 100 suggestions on a
/// level of 300 spaces take under 50 ms. The best of 10 runs is measured after a warm-up, so a busy test
/// machine doesn't fail it; it runs on .NET here, the browser (WebAssembly) is slower, which Med's browser
/// checks cover. It runs alone (<see cref="TimingCollection"/>): with the whole suite in parallel the
/// machine is shared and a timing says little (measured alone: about 7 ms, P-0087).
/// </summary>
[Collection(TimingCollection.Name)]
public sealed class SuggestionFilterPerformanceTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(50);

    private const int Runs = 10;

    /// <summary>300 spaces of 40 × 80 in 10 rows of 30, 60 units apart, x 40–1780, y 100–1450 (inside the board).</summary>
    private static readonly IReadOnlyList<Shape> Spaces =
        [.. Enumerable.Range(0, 300).Select(i => new Shape(40 + ((i % 30) * 60), 100 + ((i / 30) * 135), 40, 80, 0))];

    /// <summary>100 suggestions turned 30°: half on drawn spaces (hidden), half in the free strip at the right.</summary>
    private static readonly IReadOnlyList<Shape> Suggestions =
        [.. Enumerable.Range(0, 100).Select(i => i % 2 == 0
            ? Spaces[i * 3] with { X = Spaces[i * 3].X + 5, Rotation = 30 }
            : new Shape(1900 + ((i % 10) * 45), 100 + ((i / 10) * 120), 40, 80, 30))];

    private static readonly IReadOnlyList<ZoneDto> Zones =
    [
        new(Guid.NewGuid(), "A", 1000, 400, 1900, 700, 0, null, null),
        new(Guid.NewGuid(), "B", 2150, 700, 480, 1300, 0, null, null),
    ];

    private static readonly string[] UsedCodes = [.. Enumerable.Range(1, 300).Select(n => $"A{n:00}")];

    [Fact]
    public void Filtering_and_accepting_100_suggestions_over_300_spaces_takes_under_50_ms()
    {
        var shown = Run().Shown; // warm-up (JIT)
        Assert.Equal(50, shown); // the 50 on drawn spaces are hidden

        var best = TimeSpan.MaxValue;
        for (var i = 0; i < Runs; i++)
        {
            var watch = Stopwatch.StartNew();
            Run();
            watch.Stop();
            best = watch.Elapsed < best ? watch.Elapsed : best;
        }

        Assert.True(best < Limit, $"best of {Runs} runs: {best.TotalMilliseconds:0.0} ms");
    }

    private static (int Shown, int Accepted) Run()
    {
        var filtered = SuggestionFilter.Apply(Suggestions, Spaces);
        var accepted = SuggestionAcceptance.Accept(filtered.Shown.Select(i => Suggestions[i]), Zones, UsedCodes);
        return (filtered.Shown.Count, accepted.Count);
    }
}

/// <summary>Timing tests: xUnit runs this collection after the parallel ones, on its own.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingCollection
{
    public const string Name = "Timing";
}
