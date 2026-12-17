using System.Text.Json;
using Parkiny.Api.Modules.Bookings.Assistant;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Xunit.Abstractions;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>
/// The 16 evaluation sentences (007 T014, SC-001, research.md R12) through the server's whole reading:
/// CLI wrapper → strict answer → days, times, limits, place. The outputs in Fixtures/assistant/ are Med's
/// real run of <c>tools/assistant-eval.ps1</c> (<c>specs/007-reservation-ai/eval/runs/20261216-110545/</c>,
/// claude 2.1.340, day Monday 2026-12-14; they replaced the hand-written ones in P-0113). SC-001: at least
/// 80 % of the fields right (or left empty with a hint), and no field wrong more than twice. That run got all
/// 16 sentences right, so every fixture must also give exactly the expected suggestion.
/// </summary>
public sealed class AssistantFixtureTests(ITestOutputHelper output)
{
    private static readonly DateTime Now = new(2026, 12, 14, 12, 0, 0);

    private static readonly string[] Fields = ["place", "startDate", "start", "endDate", "end", "pmr", "vehicle"];

    private sealed record Case(string Id, string Sentence, JsonElement Expected, string Stdout, bool Handwritten);

    private static (List<Case> Cases, List<PublishedParking> Parkings) Load()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AssistantTextTests.RepoRoot(), "specs", "007-reservation-ai", "eval", "sentences.json")));
        var parkings = doc.RootElement.GetProperty("parkings").EnumerateArray()
            .Select((p, i) => new PublishedParking(Guid.NewGuid(), p.GetProperty("name").GetString()!, p.GetProperty("address").GetString()!, 36.8m + i, 10.2m, true, []))
            .ToList();
        var folder = Path.Combine(AppContext.BaseDirectory, "Unit", "Bookings", "Fixtures", "assistant");
        var cases = doc.RootElement.GetProperty("sentences").EnumerateArray().Select(s =>
        {
            var id = s.GetProperty("id").GetString()!;
            var stdout = File.ReadAllText(Path.Combine(folder, id + ".out"));
            using var wrapper = JsonDocument.Parse(stdout);
            var handwritten = wrapper.RootElement.ValueKind == JsonValueKind.Object
                && wrapper.RootElement.TryGetProperty("handwritten", out var h) && h.ValueKind == JsonValueKind.True;
            return new Case(id, s.GetProperty("sentence").GetString()!, s.GetProperty("expected").Clone(), stdout, handwritten);
        }).ToList();
        return (cases, parkings);
    }

    private static async Task<AssistSuggestion?> ReadAsync(string stdout, IReadOnlyList<PublishedParking> parkings)
    {
        var service = new AssistantService(new UnavailableAssistant(), new Directory(parkings), TimeProvider.System);
        var answer = AssistantAnswerParser.ParseAnswer(AssistantAnswerParser.ResultText(stdout));
        return await service.SuggestAsync(answer, Now);
    }

    private static string? Actual(AssistSuggestion? s, string field) => field switch
    {
        "place" => s?.Place is { Kind: AssistRules.MyPosition } ? "myPosition" : s?.Place?.Name,
        "startDate" => s?.StartDate,
        "start" => s?.Start,
        "endDate" => s?.EndDate,
        "end" => s?.End,
        "pmr" => s?.Pmr == true ? "true" : "false",
        "vehicle" => s?.Vehicle?.ToString(),
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    private static string? Expected(JsonElement expected, string field)
    {
        var value = expected.GetProperty(field);
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => value.GetString(),
        };
    }

    /// <summary>The hint key of a field (endDate shares end's, startDate is date's); null when it has none.</summary>
    private static string? HintKey(string field) => field switch
    {
        "place" => AssistRules.PlaceField,
        "startDate" => AssistRules.DateField,
        "start" => AssistRules.StartField,
        "endDate" or "end" => AssistRules.EndField,
        _ => null,
    };

    [Fact]
    public async Task The_evaluation_sentences_meet_SC_001()
    {
        var (cases, parkings) = Load();
        Assert.Equal(16, cases.Count);
        var (right, total) = (0, 0);
        var wrong = Fields.ToDictionary(f => f, _ => 0);
        foreach (var c in cases)
        {
            var suggestion = await ReadAsync(c.Stdout, parkings);
            foreach (var field in Fields)
            {
                total++;
                var (actual, expected) = (Actual(suggestion, field), Expected(c.Expected, field));
                var hinted = HintKey(field) is { } key && suggestion?.Hints.ContainsKey(key) == true;
                if (actual == expected || (actual is null && hinted))
                {
                    right++;
                }
                else if (actual is not null && actual != "false")
                {
                    wrong[field]++;
                    output.WriteLine($"{c.Id} {field}: expected {expected ?? "empty"}, got {actual}");
                }
            }
        }

        output.WriteLine($"SC-001: {right}/{total} fields right; hand-written fixtures: {cases.Count(c => c.Handwritten)}/{cases.Count}");
        Assert.True(right >= total * 0.8, $"{right}/{total} fields right (SC-001 needs 80 %)");
        Assert.All(wrong, w => Assert.True(w.Value <= 2, $"{w.Key} wrong {w.Value} times"));
    }

    /// <summary>The fixtures are real CLI answers: the JSON wrapper of a successful single turn, none hand-written.</summary>
    [Fact]
    public void The_fixtures_are_real_cli_outputs()
    {
        var (cases, _) = Load();
        Assert.All(cases, c =>
        {
            Assert.False(c.Handwritten, $"{c.Id} is hand-written");
            using var wrapper = JsonDocument.Parse(c.Stdout);
            Assert.Equal("result", wrapper.RootElement.GetProperty("type").GetString());
            Assert.Equal("success", wrapper.RootElement.GetProperty("subtype").GetString());
            Assert.False(wrapper.RootElement.GetProperty("is_error").GetBoolean());
            Assert.Equal(1, wrapper.RootElement.GetProperty("num_turns").GetInt32());
        });
    }

    /// <summary>Med's run got every sentence right, so the rules must give exactly the expected suggestion, hints included.</summary>
    [Fact]
    public async Task Every_fixture_gives_exactly_the_expected_suggestion()
    {
        var (cases, parkings) = Load();
        foreach (var c in cases)
        {
            var suggestion = await ReadAsync(c.Stdout, parkings);
            Assert.NotNull(suggestion);
            foreach (var field in Fields)
            {
                Assert.True(Expected(c.Expected, field) == Actual(suggestion, field), $"{c.Id} {field}: expected {Expected(c.Expected, field)}, got {Actual(suggestion, field)}");
            }

            var hints = c.Expected.GetProperty("hints").EnumerateObject().Select(p => $"{p.Name}:{p.Value.GetString()}").Order();
            Assert.Equal(hints, suggestion.Hints.Select(h => $"{h.Key}:{h.Value}").Order());
        }
    }

    private sealed class Directory(IReadOnlyList<PublishedParking> parkings) : IParkingDirectory
    {
        public Task<IReadOnlyList<PublishedParking>> GetPublishedAsync(CancellationToken ct = default) => Task.FromResult(parkings);

        public Task<IReadOnlyList<PublishedSpace>?> GetSpacesAsync(Guid parkingId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ParkingReference?> FindAsync(Guid parkingId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<SpaceReference?> FindSpaceAsync(Guid spaceId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ParkingReference>> GetOwnedAsync(Guid ownerId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<PublishedLevel>?> GetLevelsAsync(Guid parkingId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlySet<SpaceType>?> GetSpaceTypesAsync(Guid parkingId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
