using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// One analysis (007 contracts/assistant.md "From answer to suggestion"): mask the sentence, build the
/// prompt, ask the assistant, read its answer strictly, then resolve the day and times on the server's
/// clock and match the place against published parkings. It returns a suggestion or null (nothing
/// usable); it has no access to bookings, so no answer can ever book anything (FR-015).
/// </summary>
public sealed class AssistantService(IAssistant assistant, IParkingDirectory directory, TimeProvider time)
{
    public bool IsAvailable => assistant.IsAvailable;

    /// <summary>Throws <see cref="AssistantUnavailableException"/> or <see cref="OperationCanceledException"/>.</summary>
    public async Task<AssistSuggestion?> AnalyseAsync(string sentence, CancellationToken ct)
    {
        var localNow = TunisTime.LocalNow(time);
        var prompt = AssistantPrompt.Build(SentenceMask.Apply(sentence), DateOnly.FromDateTime(localNow));
        var answer = AssistantAnswerParser.ParseAnswer(await assistant.AskAsync(prompt, ct));
        return await SuggestAsync(answer, localNow, ct);
    }

    /// <summary>The suggestion for an answer at Tunisia's local <paramref name="localNow"/>; null when nothing is usable.</summary>
    public async Task<AssistSuggestion?> SuggestAsync(AssistantAnswer answer, DateTime localNow, CancellationToken ct = default)
    {
        var slot = AssistSlotBuilder.Build(answer, localNow);
        var hints = new Dictionary<string, string>(slot.Hints);

        AssistPlace? place = null;
        if (answer.Place is { } phrase)
        {
            var parkings = (await directory.GetPublishedAsync(ct))
                .Select(p => new PlaceCandidate(p.Id, p.Name, p.Address, p.Latitude, p.Longitude));
            if (PlaceMatcher.Match(phrase, parkings) is { } match)
            {
                place = new AssistPlace(AssistRules.ParkingPlace, match.Id, match.Name, match.Lat, match.Lng);
            }
        }

        if (place is null && answer.MyPosition)
        {
            place = new AssistPlace(AssistRules.MyPosition);
        }
        else if (place is null && answer.Place is not null)
        {
            hints[AssistRules.PlaceField] = AssistRules.PlaceUnknown;
        }

        if (place is null && !slot.HasAny && !answer.Pmr && answer.Vehicle is null)
        {
            return null; // nothing usable: 422 assist_not_understood
        }

        return new AssistSuggestion(
            place,
            Format(slot.StartDate),
            Format(slot.Start),
            Format(slot.EndDate),
            Format(slot.End),
            answer.Pmr,
            answer.Vehicle,
            hints);
    }

    private static string? Format(DateOnly? date) => date?.ToString(TunisTime.DateFormat, System.Globalization.CultureInfo.InvariantCulture);

    private static string? Format(TimeOnly? value) => value?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}
