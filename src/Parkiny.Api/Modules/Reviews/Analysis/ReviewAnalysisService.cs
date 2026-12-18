using System.Data;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Assistant;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>What <see cref="ReviewAnalysisService.RunAsync"/> did.</summary>
public enum AnalysisOutcome
{
    Done,

    /// <summary>Not the caller's parking, archived or unknown: <c>404 not_found</c>.</summary>
    NotFound,

    /// <summary>Fewer than 5 commented reviews: <c>422 not_enough_reviews</c>, no call, nothing stored.</summary>
    NotEnough,

    /// <summary>The same user already has an analysis running: <c>409 analysis_running</c>.</summary>
    Running,
}

public sealed record AnalysisResult(AnalysisOutcome Outcome, ReviewAnalysisStateDto? State = null);

/// <summary>
/// The AI analysis of a parking's reviews (009 contracts/api.md #24 and #25, review-ai.md). The AI proposes, the Owner reads: nothing
/// here changes a review, a reply, a rating or a moderation state. Ownership is checked through <see cref="FeedbackAccess"/> (a parking
/// that is not the caller's looks as if it did not exist). The review texts are untrusted data: they only reach the model inside
/// the delimiters of <see cref="ReviewPromptBuilder"/>, and the answer only counts once <see cref="ReviewAnswerParser"/> accepts it. Only
/// outcome names and counts are logged; the prompt, the texts and the raw answer are never stored or logged.
/// </summary>
public sealed class ReviewAnalysisService(
    FeedbackDbContext db,
    FeedbackAccess access,
    ReviewCorpus corpus,
    IAssistant assistant,
    ReviewAnalysisGate gate,
    IOptions<ReviewAiOptions> options,
    ICurrentUser user,
    TimeProvider time,
    ILogger<ReviewAnalysisService> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Call #24: the stored analysis and what changed since; null when the parking is not the caller's. No AI call.</summary>
    public async Task<ReviewAnalysisStateDto?> GetStateAsync(Guid parkingId, CancellationToken ct = default)
    {
        if (!await IsMineAsync(parkingId, ct))
        {
            return null;
        }

        return await BuildStateAsync(parkingId, replacedAi: false, ct);
    }

    /// <summary>Call #25: runs an analysis and stores it (replacing the parking's previous one).</summary>
    public async Task<AnalysisResult> RunAsync(Guid parkingId, CancellationToken ct = default)
    {
        if (!await IsMineAsync(parkingId, ct))
        {
            return new AnalysisResult(AnalysisOutcome.NotFound);
        }

        var reviews = await corpus.GetAsync(parkingId, ct);
        if (reviews.Count < ReviewAnalysisRules.MinimumReviews)
        {
            return new AnalysisResult(AnalysisOutcome.NotEnough);
        }

        // No AI call, no gate: the AI is off.
        if (!assistant.IsAvailable)
        {
            return await StoreRulesAsync(parkingId, reviews, ReviewAnalysisRules.AiOff, ct);
        }

        // The gate is taken only now, just before the AI call.
        var (lease, refusal) = gate.TryEnter(user.UserId!.Value);
        if (lease is null)
        {
            return refusal == AnalysisRefusal.OwnerBusy
                ? new AnalysisResult(AnalysisOutcome.Running)
                : await StoreRulesAsync(parkingId, reviews, ReviewAnalysisRules.AiBusy, ct);
        }

        ParsedAnalysis? parsed = null;
        string? note = null;
        using (lease)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
            try
            {
                var answer = await assistant.AskAsync(ReviewPromptBuilder.Build(reviews), limit.Token);
                parsed = ReviewAnswerParser.Parse(answer, Math.Min(reviews.Count, ReviewAnalysisRules.MaxReviews));
                note = parsed is null ? ReviewAnalysisRules.AiFailed : null;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                note = ReviewAnalysisRules.AiTimeout;
            }
            catch (AssistantUnavailableException)
            {
                note = ReviewAnalysisRules.AiFailed;
            }
        }

        return parsed is null
            ? await StoreRulesAsync(parkingId, reviews, note ?? ReviewAnalysisRules.AiFailed, ct)
            : await StoreAiAsync(parkingId, reviews, parsed, ct);
    }

    private async Task<bool> IsMineAsync(Guid parkingId, CancellationToken ct)
    {
        var parking = await access.FindParkingAsync(parkingId, ct);
        return parking is not null && parking.OwnerId == user.UserId && parking.Status != ParkingStatus.Archived;
    }

    private Task<AnalysisResult> StoreAiAsync(Guid parkingId, IReadOnlyList<CorpusReview> reviews, ParsedAnalysis parsed, CancellationToken ct)
    {
        var analysed = reviews.Take(ReviewAnalysisRules.MaxReviews).ToList();
        var tags = parsed.Tags.OrderBy(t => t.N).Select(t => new ReviewTagResult(t.Sentiment, t.ThemeBits)).ToList();
        var rows = parsed.Tags.Select(t =>
        {
            var tag = new ReviewTag
            {
                ReviewId = analysed[t.N - 1].Id,
                ParkingId = parkingId,
                Sentiment = t.Sentiment,
                Themes = (short)t.ThemeBits,
                Stamp = analysed[t.N - 1].Stamp,
            };
            if (parsed.Flags.FirstOrDefault(f => f.N == t.N) is { } flag)
            {
                tag.FlagCode = flag.Code;
                tag.FlagReasonFr = flag.ReasonFr;
                tag.FlagReasonEn = flag.ReasonEn;
            }

            return tag;
        }).ToList();

        var analysis = NewAnalysis(parkingId, AnalysisSource.Ai, null, analysed.Count, tags);
        analysis.SummaryFr = parsed.SummaryFr;
        analysis.SummaryEn = parsed.SummaryEn;
        analysis.SuggestionsJson = JsonSerializer.Serialize(parsed.Suggestions, Json);
        return ReplaceAsync(analysis, rows, ct);
    }

    private Task<AnalysisResult> StoreRulesAsync(Guid parkingId, IReadOnlyList<CorpusReview> reviews, string note, CancellationToken ct)
    {
        var analysed = reviews.Take(ReviewAnalysisRules.MaxReviews).ToList();
        var tags = analysed.Select(r => RuleBasedAnalyzer.Tag(r.Stars, r.Comment)).ToList();
        var rows = analysed.Select((r, i) => new ReviewTag
        {
            ReviewId = r.Id,
            ParkingId = parkingId,
            Sentiment = tags[i].Sentiment,
            Themes = (short)tags[i].ThemeBits,
            Stamp = r.Stamp,
        }).ToList();
        return ReplaceAsync(NewAnalysis(parkingId, AnalysisSource.Rules, note, analysed.Count, tags), rows, ct);
    }

    private ReviewAnalysis NewAnalysis(Guid parkingId, AnalysisSource source, string? note, int count, IReadOnlyList<ReviewTagResult> tags)
    {
        var shares = ReviewNumbers.Shares(tags);
        return new ReviewAnalysis
        {
            Id = Guid.NewGuid(),
            ParkingId = parkingId,
            RequestedBy = user.UserId!.Value,
            Source = source,
            AiNote = note,
            CreatedAt = time.GetUtcNow(),
            ReviewCount = count,
            PositivePercent = (byte)shares.Positive,
            NeutralPercent = (byte)shares.Neutral,
            NegativePercent = (byte)shares.Negative,
            ThemesJson = JsonSerializer.Serialize(ReviewNumbers.Themes(tags), Json),
        };
    }

    /// <summary>The parking's analysis and tags are replaced in one serializable transaction.</summary>
    private async Task<AnalysisResult> ReplaceAsync(ReviewAnalysis analysis, List<ReviewTag> rows, CancellationToken ct)
    {
        var parkingId = analysis.ParkingId;
        var replacedAi = false;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            replacedAi = analysis.AiNote is not null
                && await db.ReviewAnalyses.AnyAsync(a => a.ParkingId == parkingId && a.Source == AnalysisSource.Ai, ct);
            await db.ReviewTags.Where(t => t.ParkingId == parkingId).ExecuteDeleteAsync(ct);
            await db.ReviewAnalyses.Where(a => a.ParkingId == parkingId).ExecuteDeleteAsync(ct);
            foreach (var row in rows)
            {
                row.AnalysisId = analysis.Id;
            }

            db.ReviewAnalyses.Add(analysis);
            db.ReviewTags.AddRange(rows);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception e) when (e is DbUpdateException or SqlException)
        {
            // Two runs of the same parking crossed (unique index, deadlock): the other one wins, this one reports it.
            db.ChangeTracker.Clear();
            logger.LogWarning("Review analysis not stored: {Error}", e.GetType().Name);
            return new AnalysisResult(AnalysisOutcome.Running);
        }

        logger.LogInformation("Review analysis: {Outcome}, {Reviews} reviews", analysis.AiNote ?? "ai_ok", analysis.ReviewCount);
        db.ChangeTracker.Clear();
        return new AnalysisResult(AnalysisOutcome.Done, await BuildStateAsync(parkingId, replacedAi, ct));
    }

    private async Task<ReviewAnalysisStateDto> BuildStateAsync(Guid parkingId, bool replacedAi, CancellationToken ct)
    {
        var reviews = await corpus.GetAsync(parkingId, ct);
        var commented = await db.Reviews.AsNoTracking()
            .CountAsync(r => r.ParkingId == parkingId && !r.IsHidden && r.Comment != null && r.Comment != "", ct);
        var analysis = await db.ReviewAnalyses.AsNoTracking().FirstOrDefaultAsync(a => a.ParkingId == parkingId, ct);
        var aiAvailable = assistant.IsAvailable;
        if (analysis is null)
        {
            return new ReviewAnalysisStateDto(aiAvailable, commented, ReviewAnalysisRules.MinimumReviews, null, 0, 0, false, false);
        }

        var tags = await db.ReviewTags.AsNoTracking().Where(t => t.AnalysisId == analysis.Id).ToListAsync(ct);
        var changes = ReviewChangeDetector.Detect(reviews, tags.Select(t => new StoredTag(t.ReviewId, t.Stamp)).ToList(), analysis.ReviewCount);
        var current = tags
            .Where(t => changes.CurrentTagIds.Contains(t.ReviewId))
            .OrderBy(t => t.ReviewId)
            .Select(t => new ReviewTagDto(
                t.ReviewId,
                ReviewAnalysisRules.SentimentCode(t.Sentiment),
                ReviewAnalysisRules.ThemesOf(t.Themes).Select(ReviewAnalysisRules.ThemeCode).ToList()))
            .ToList();

        var dto = new ReviewAnalysisDto(
            ReviewAnalysisRules.SourceCode(analysis.Source),
            analysis.AiNote,
            analysis.CreatedAt,
            analysis.ReviewCount,
            new ReviewSharesDto(analysis.PositivePercent, analysis.NeutralPercent, analysis.NegativePercent),
            JsonSerializer.Deserialize<List<ReviewThemeDto>>(analysis.ThemesJson, Json) ?? [],
            analysis.SummaryFr,
            analysis.SummaryEn,
            analysis.SuggestionsJson is null ? [] : JsonSerializer.Deserialize<List<ReviewSuggestionDto>>(analysis.SuggestionsJson, Json) ?? [],
            current);

        var automaticAndAiBack = analysis.Source == AnalysisSource.Rules && analysis.AiNote is not null && aiAvailable;
        var canReanalyse = commented >= ReviewAnalysisRules.MinimumReviews
            && (changes.NewReviews + changes.ChangedReviews > 0 || automaticAndAiBack);
        return new ReviewAnalysisStateDto(
            aiAvailable, commented, ReviewAnalysisRules.MinimumReviews, dto, changes.NewReviews, changes.ChangedReviews, canReanalyse, replacedAi);
    }
}
