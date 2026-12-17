extern alias client;

using System.Globalization;
using System.Net;
using System.Reflection;
using System.Resources;
using System.Xml.Linq;
using client::Parkiny.Client.Localization;
using client::Parkiny.Client.Modules.Core;
using client::Parkiny.Client.Resources;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// UI text in French and English (specs/design/design.md "Language", constitution III): both resource
/// files have the same keys and no empty text; every key the code uses exists; every problem type the API
/// can send has a message; the saved language choice is read safely.
/// </summary>
public sealed class UiTextTests
{
    private static readonly string ResourcesFolder = Path.Combine(RepoRoot(), "src", "Parkiny.Client", "Resources");

    private static readonly Dictionary<string, string> French = Read("UiText.resx");
    private static readonly Dictionary<string, string> English = Read("UiText.en.resx");

    [Fact]
    public void Every_key_exists_in_both_French_and_English()
    {
        Assert.Empty(French.Keys.Except(English.Keys));
        Assert.Empty(English.Keys.Except(French.Keys));
    }

    [Fact]
    public void No_text_is_empty()
    {
        Assert.Empty(French.Where(e => string.IsNullOrWhiteSpace(e.Value)).Select(e => "fr: " + e.Key));
        Assert.Empty(English.Where(e => string.IsNullOrWhiteSpace(e.Value)).Select(e => "en: " + e.Key));
    }

    [Fact]
    public void Placeholders_match_between_languages()
    {
        foreach (var (key, fr) in French)
        {
            Assert.True(Placeholders(fr).SetEquals(Placeholders(English[key])), $"{{n}} placeholders differ for '{key}'");
        }
    }

    [Fact]
    public void Menu_and_shortcut_keys_exist()
    {
        var keys = Navigation.Items.Select(i => i.TitleKey)
            .Concat(Navigation.RoleGroups.Select(g => g.TitleKey))
            .Append(Navigation.GeneralGroupKey)
            .Concat(Shortcuts.ResourceKeys)
            .Concat(Enum.GetNames<Role>().Select(r => "Role_" + r)) // user box (MainLayout), profile
            .Concat(Enum.GetNames<VehicleType>().Select(t => "VehicleType_" + t)) // vehicles page
            .Concat(Enum.GetNames<UserStatus>().Select(s => "Status_" + s)) // users page
            .Concat(new[] { ParkingStatus.Draft, ParkingStatus.Published }.Select(s => "ParkingStatus_" + s)) // Mes parkings, details
            .Concat(OpeningHours.DayNames.Select(d => "Day_" + d)) // opening hours editor
            .Concat(Enum.GetNames<SpaceType>().Select(t => "SpaceType_" + t)) // builder: canvas, side panel
            .Concat(Enum.GetNames<AisleDirection>().SelectMany(d => new[] { "AisleDirection_" + d, "Builder_AisleLabel_" + d }))
            .Concat(Enum.GetNames<EntranceKind>().Select(k => "EntranceKind_" + k))
            .Concat(Enum.GetNames<client::Parkiny.Client.Modules.ParkingBuilder.Canvas.EditorTool>()
                .SelectMany(t => new[] { "Builder_Tool_" + t, "Builder_ToolHint_" + t }));

        Assert.All(keys, k => Assert.True(French.ContainsKey(k), $"Missing UI text key '{k}'"));
    }

    [Fact]
    public void Every_literal_key_used_in_a_razor_file_exists()
    {
        // L["Key"] with a literal key in any .razor file of the client (keys built at run time, such as
        // Role_{role}, are covered by the other tests).
        var client = Path.Combine(RepoRoot(), "src", "Parkiny.Client");
        var used = Directory.EnumerateFiles(client, "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"L\[""([A-Za-z0-9_]+)""\]")
                .Select(m => (File: Path.GetFileName(f), Key: m.Groups[1].Value)))
            .ToList();

        Assert.NotEmpty(used);
        Assert.All(used, u => Assert.True(French.ContainsKey(u.Key), $"{u.File}: missing UI text key '{u.Key}'"));
    }

    [Fact]
    public void Every_key_chosen_by_a_condition_in_a_razor_file_exists()
    {
        // L[condition ? "KeyA" : "KeyB"]: both keys must exist.
        var client = Path.Combine(RepoRoot(), "src", "Parkiny.Client");
        var used = Directory.EnumerateFiles(client, "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(
                    File.ReadAllText(f), @"L\[[^\[\]""]+\?\s*""([A-Za-z0-9_]+)""\s*:\s*""([A-Za-z0-9_]+)""\]")
                .SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value })
                .Select(k => (File: Path.GetFileName(f), Key: k)))
            .ToList();

        Assert.Contains(used, u => u.Key == "Parkings_NewPageTitle");
        Assert.All(used, u => Assert.True(French.ContainsKey(u.Key), $"{u.File}: missing UI text key '{u.Key}'"));
    }

    [Fact]
    public void Every_problem_type_has_a_message()
    {
        var codes = new[] { typeof(ProblemTypes), typeof(BuilderProblemTypes), typeof(BookingProblemTypes), typeof(Parkiny.Shared.Payments.PaymentProblemTypes) }
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.Equal(codes.Order(), ProblemMessages.Codes.Order());
        Assert.All(
            codes.Select(c => ProblemMessages.KeyPrefix + c).Append(ProblemMessages.UnknownKey),
            k => Assert.True(French.ContainsKey(k), $"Missing UI text key '{k}'"));
    }

    [Fact]
    public void Every_publish_missing_item_has_a_message() =>
        Assert.All(
            PublishMissing.All.Select(ProblemMessages.MissingKeyFor),
            k => Assert.True(French.ContainsKey(k), $"Missing UI text key '{k}'"));

    [Theory]
    [InlineData("duplicate_plate", HttpStatusCode.Conflict, "Problem_duplicate_plate")]
    [InlineData("publish_incomplete", HttpStatusCode.Conflict, "Problem_publish_incomplete")]
    [InlineData("spaces_booked", HttpStatusCode.Conflict, "Problem_spaces_booked")]
    [InlineData("last_admin", HttpStatusCode.Conflict, "Problem_last_admin")]
    [InlineData(null, HttpStatusCode.Forbidden, "Problem_forbidden")]
    [InlineData(null, HttpStatusCode.NotFound, "Problem_not_found")]
    [InlineData(null, HttpStatusCode.BadRequest, "Problem_validation")]
    [InlineData("something_new", HttpStatusCode.InternalServerError, "Problem_unknown")]
    public void Problem_message_is_chosen_by_code_then_status(string? type, HttpStatusCode status, string expected) =>
        Assert.Equal(expected, ProblemMessages.KeyFor(type, status));

    [Theory]
    [InlineData(null, "fr")]
    [InlineData("", "fr")]
    [InlineData("fr", "fr")]
    [InlineData("en", "en")]
    [InlineData("EN", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("de", "fr")]
    [InlineData("<script>", "fr")]
    public void Saved_language_is_French_or_English_French_by_default(string? saved, string expected) =>
        Assert.Equal(expected, UiCulture.Resolve(saved).Name);

    [Theory]
    [InlineData("fr", "Accueil")]
    [InlineData("en", "Home")]
    public void Compiled_resources_give_the_text_of_the_culture(string culture, string expected)
    {
        var resources = new ResourceManager(typeof(UiText).FullName!, typeof(UiText).Assembly);

        Assert.Equal(expected, resources.GetString("Nav_Home", CultureInfo.GetCultureInfo(culture)));
    }

    private static Dictionary<string, string> Read(string file) =>
        XDocument.Load(Path.Combine(ResourcesFolder, file)).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "");

    private static HashSet<string> Placeholders(string text) =>
        [.. System.Text.RegularExpressions.Regex.Matches(text, @"\{\d+\}").Select(m => m.Value)];

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Parkiny.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Parkiny.sln not found above " + AppContext.BaseDirectory);
    }
}
