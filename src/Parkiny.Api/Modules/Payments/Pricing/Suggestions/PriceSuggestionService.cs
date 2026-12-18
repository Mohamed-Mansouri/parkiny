using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Assistant;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>What <see cref="PriceSuggestionService.SuggestAsync"/> did.</summary>
public enum SuggestOutcome
{
    Done,

    /// <summary>Not the caller's parking, archived or unknown: <c>404 not_found</c>.</summary>
    NotFound,

    /// <summary>No type has a rate: <c>422 no_rate</c>.</summary>
    NoRate,

    /// <summary>The Owner already has an AI run: <c>409 pricing_running</c>.</summary>
    Running,

    /// <summary>M2's statistics failed: <c>503 stats_unavailable</c>, nothing stored.</summary>
    StatsUnavailable,
}

public sealed record SuggestResult(SuggestOutcome Outcome, PriceSuggestionRunDto? Run = null);

/// <summary>What <see cref="PriceSuggestionService.ApplyAsync"/> or <see cref="PriceSuggestionService.IgnoreAsync"/> did.</summary>
public enum DecisionOutcome
{
    Done,

    /// <summary>Not the caller's suggestion (or parking), or unknown: <c>404</c>.</summary>
    NotFound,

    /// <summary><c>409 already_decided</c>.</summary>
    AlreadyDecided,

    /// <summary>The type's rate is no longer the one the suggestion was made from: <c>409 rate_changed</c>.</summary>
    RateChanged,

    /// <summary>The suggested rate is the current one: <c>422 unchanged</c>.</summary>
    Unchanged,
}

public sealed record DecisionResult(DecisionOutcome Outcome, PriceSuggestionDto? Suggestion = null);

/// <summary>
/// The AI price suggestion (008 contracts/api.md, decisions D1, D2, D6). The AI proposes, the Owner decides: a
/// suggestion never changes a rate by itself; « Appliquer » goes through <see cref="RateService.SaveAsync"/>.
/// Ownership is checked through <see cref="RateService.GetAsync"/> (a parking that is not the caller's looks as if
/// it did not exist). Nothing of the prompt, the numbers or the raw answer is stored or logged (FR-004).
/// </summary>
public sealed class PriceSuggestionService(
    PaymentsDbContext db,
    RateService rates,
    PricingInputBuilder builder,
    IAssistant assistant,
    PricingGate gate,
    IOptions<PricingAiOptions> options,
    ICurrentUser user,
    TimeProvider time,
    ILogger<PriceSuggestionService> logger)
{
    /// <summary>The page's state: undecided rows of the last request and the last decided ones; null when the parking is not the caller's.</summary>
    public async Task<PriceSuggestionsDto?> GetAsync(Guid parkingId, CancellationToken ct = default)
    {
        var current = await rates.GetAsync(parkingId, ct);
        if (current is null)
        {
            return null;
        }

        var pending = await db.PriceSuggestions.AsNoTracking()
            .Where(s => s.ParkingId == parkingId && s.Decision == PriceDecision.None)
            .ToListAsync(ct);
        var history = await db.PriceSuggestions.AsNoTracking()
            .Where(s => s.ParkingId == parkingId && s.Decision != PriceDecision.None)
            .OrderByDescending(s => s.DecidedAt)
            .Take(PricingRules.HistorySize)
            .ToListAsync(ct);
        return new PriceSuggestionsDto(
            current.ParkingName,
            assistant.IsAvailable,
            current.Types.Any(t => t.HourlyMillimes is not null),
            pending.OrderBy(s => s.SpaceType).Select(ToDto).ToList(),
            history.Select(ToDto).ToList());
    }

    public async Task<SuggestResult> SuggestAsync(Guid parkingId, CancellationToken ct = default)
    {
        var current = await rates.GetAsync(parkingId, ct);
        if (current is null)
        {
            return new SuggestResult(SuggestOutcome.NotFound);
        }

        if (current.Types.All(t => t.HourlyMillimes is null))
        {
            return new SuggestResult(SuggestOutcome.NoRate);
        }

        PricingSnapshot? snapshot;
        try
        {
            snapshot = await builder.BuildAsync(parkingId, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning("Pricing statistics unavailable: {Error}", e.GetType().Name);
            return new SuggestResult(SuggestOutcome.StatsUnavailable);
        }

        if (snapshot is null)
        {
            return new SuggestResult(SuggestOutcome.NotFound);
        }

        var input = snapshot.Input;
        var withoutRate = current.Types.Where(t => t.HourlyMillimes is null).Select(t => t.Type).ToList();

        // No AI call, no gate: too little data, or the AI is off.
        if (input.Bookings < PricingRules.MinBookings)
        {
            return await StoreRulesAsync(parkingId, input, PricingRules.Notes.InsufficientData, insufficient: true, withoutRate, ct);
        }

        if (!assistant.IsAvailable)
        {
            return await StoreRulesAsync(parkingId, input, PricingRules.Notes.AiOff, insufficient: false, withoutRate, ct);
        }

        // The gate is taken only now, just before the AI call (D2).
        var (lease, refusal) = gate.TryEnter(user.UserId!.Value);
        if (lease is null)
        {
            return refusal == PricingRefusal.OwnerBusy
                ? new SuggestResult(SuggestOutcome.Running)
                : await StoreRulesAsync(parkingId, input, PricingRules.Notes.AiBusy, insufficient: false, withoutRate, ct);
        }

        IReadOnlyList<ParsedSuggestion>? parsed = null;
        string? note = null;
        using (lease)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
            try
            {
                var answer = await assistant.AskAsync(PricingPrompt.Build(input), limit.Token);
                parsed = PricingAnswerParser.Parse(answer, input.Types);
                note = parsed is null ? PricingRules.Notes.AiFailed : null;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                note = PricingRules.Notes.AiTimeout;
            }
            catch (AssistantUnavailableException)
            {
                note = PricingRules.Notes.AiFailed;
            }
        }

        return parsed is null
            ? await StoreRulesAsync(parkingId, input, note ?? PricingRules.Notes.AiFailed, insufficient: false, withoutRate, ct)
            : await StoreAiAsync(parkingId, input, parsed, withoutRate, ct);
    }

    /// <summary>« Appliquer »: the rate changes through <see cref="RateService.SaveAsync"/>, with the decision, in one transaction (D6).</summary>
    public async Task<DecisionResult> ApplyAsync(Guid suggestionId, CancellationToken ct = default)
    {
        var row = await db.PriceSuggestions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == suggestionId, ct);
        var current = row is null ? null : await rates.GetAsync(row.ParkingId, ct);
        if (row is null || current is null)
        {
            return new DecisionResult(DecisionOutcome.NotFound);
        }

        if (row.Decision != PriceDecision.None)
        {
            return new DecisionResult(DecisionOutcome.AlreadyDecided);
        }

        var rate = current.Types.FirstOrDefault(t => t.Type == row.SpaceType)?.HourlyMillimes;
        if (rate != row.OldMillimes)
        {
            return new DecisionResult(DecisionOutcome.RateChanged);
        }

        if (row.SuggestedMillimes == rate)
        {
            return new DecisionResult(DecisionOutcome.Unchanged);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var saved = await rates.SaveAsync(row.ParkingId, new SaveRatesRequest([new RateDto(row.SpaceType, row.SuggestedMillimes)]), ct);
        if (saved.Outcome != RatesOutcome.Done)
        {
            await transaction.RollbackAsync(ct);
            return saved.Outcome == RatesOutcome.NotFound
                ? new DecisionResult(DecisionOutcome.NotFound)
                : throw new InvalidOperationException("A validated suggestion was refused by the rate rules.");
        }

        if (!await DecideAsync(suggestionId, PriceDecision.Applied, ct))
        {
            await transaction.RollbackAsync(ct);
            return new DecisionResult(DecisionOutcome.AlreadyDecided);
        }

        await transaction.CommitAsync(ct);
        return new DecisionResult(DecisionOutcome.Done, await ReadAsync(suggestionId, ct));
    }

    /// <summary>« Ignorer »: only the decision is recorded; no rate changes.</summary>
    public async Task<DecisionResult> IgnoreAsync(Guid suggestionId, CancellationToken ct = default)
    {
        var row = await db.PriceSuggestions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == suggestionId, ct);
        if (row is null || await rates.GetAsync(row.ParkingId, ct) is null)
        {
            return new DecisionResult(DecisionOutcome.NotFound);
        }

        if (row.Decision != PriceDecision.None || !await DecideAsync(suggestionId, PriceDecision.Ignored, ct))
        {
            return new DecisionResult(DecisionOutcome.AlreadyDecided);
        }

        return new DecisionResult(DecisionOutcome.Done, await ReadAsync(suggestionId, ct));
    }

    /// <summary>Records the decision of an undecided row; false when it was decided meanwhile.</summary>
    private async Task<bool> DecideAsync(Guid id, PriceDecision decision, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var by = user.UserId!.Value;
        return await db.PriceSuggestions
            .Where(s => s.Id == id && s.Decision == PriceDecision.None)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Decision, decision)
                .SetProperty(x => x.DecidedAt, now)
                .SetProperty(x => x.DecidedBy, by), ct) == 1;
    }

    private async Task<PriceSuggestionDto> ReadAsync(Guid id, CancellationToken ct) =>
        ToDto(await db.PriceSuggestions.AsNoTracking().SingleAsync(s => s.Id == id, ct));

    private Task<SuggestResult> StoreAiAsync(
        Guid parkingId, PricingInput input, IReadOnlyList<ParsedSuggestion> parsed, IReadOnlyList<SpaceType> withoutRate, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var rows = parsed.Select(p =>
        {
            var type = input.Types.Single(t => t.Type == p.Type);
            return NewRow(parkingId, now, type).Init(r =>
            {
                r.SuggestedMillimes = p.SuggestedMillimes;
                r.Source = PriceSource.Ai;
                r.Confidence = p.Confidence;
                r.Limited = p.Limited;
                r.ReasonFr = p.ReasonFr;
                r.ReasonEn = p.ReasonEn;
            });
        }).ToList();
        return ReplaceAsync(parkingId, rows, aiNote: null, insufficient: false, withoutRate, ct);
    }

    private Task<SuggestResult> StoreRulesAsync(
        Guid parkingId, PricingInput input, string note, bool insufficient, IReadOnlyList<SpaceType> withoutRate, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var rows = input.Types.Select(type =>
        {
            var rule = RuleBasedSuggester.Suggest(type.RateMillimes, type.OccupancyPercent);
            return NewRow(parkingId, now, type).Init(r =>
            {
                r.SuggestedMillimes = rule.SuggestedMillimes;
                r.Source = PriceSource.Rules;
                r.Limited = rule.Limited;
                r.ReasonCode = rule.ReasonCode;
                r.OccupancyPercent = rule.OccupancyPercent;
                r.InsufficientData = insufficient;
                r.AiNote = note;
            });
        }).ToList();
        return ReplaceAsync(parkingId, rows, note, insufficient, withoutRate, ct);
    }

    private PriceSuggestion NewRow(Guid parkingId, DateTimeOffset now, PricingTypeInput type) => new()
    {
        Id = Guid.NewGuid(),
        ParkingId = parkingId,
        RequestedBy = user.UserId!.Value,
        SpaceType = type.Type,
        OldMillimes = type.RateMillimes,
        CreatedAt = now,
        Decision = PriceDecision.None,
    };

    /// <summary>The parking's undecided rows are replaced by the new ones in one serializable transaction.</summary>
    private async Task<SuggestResult> ReplaceAsync(
        Guid parkingId, List<PriceSuggestion> rows, string? aiNote, bool insufficient, IReadOnlyList<SpaceType> withoutRate, CancellationToken ct)
    {
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            await db.PriceSuggestions.Where(s => s.ParkingId == parkingId && s.Decision == PriceDecision.None).ExecuteDeleteAsync(ct);
            db.PriceSuggestions.AddRange(rows);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("Pricing run: {Outcome}, {Rows} rows", aiNote ?? "ai_ok", rows.Count);
        var run = new PriceSuggestionRunDto(aiNote, insufficient, rows.OrderBy(r => r.SpaceType).Select(ToDto).ToList(), withoutRate);
        return new SuggestResult(SuggestOutcome.Done, run);
    }

    public static PriceSuggestionDto ToDto(PriceSuggestion s) => new(
        s.Id,
        s.SpaceType,
        s.OldMillimes,
        s.SuggestedMillimes,
        s.Source,
        s.Confidence,
        s.Limited,
        s.ReasonCode,
        s.OccupancyPercent,
        s.ReasonFr,
        s.ReasonEn,
        s.InsufficientData,
        s.AiNote,
        s.CreatedAt,
        s.Decision,
        s.DecidedAt);
}

internal static class PriceSuggestionRowExtensions
{
    /// <summary>Sets fields of a new row and returns it.</summary>
    public static PriceSuggestion Init(this PriceSuggestion row, Action<PriceSuggestion> set)
    {
        set(row);
        return row;
    }
}
