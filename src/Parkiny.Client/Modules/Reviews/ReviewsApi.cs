using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Localization;
using Parkiny.Client.Auth;
using Parkiny.Client.Resources;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;

namespace Parkiny.Client.Modules.Reviews;

/// <summary>
/// The outcome of one <c>/api/feedback</c> call: the reply on success, otherwise the localized problem message and, for a
/// <c>400 invalid</c>, each wrong field with its code (<c>stars</c> → <c>stars_range</c>), so a form shows its own text.
/// </summary>
public sealed record ReviewsResult<T>(
    T? Value,
    HttpStatusCode Status,
    string? Message = null,
    IReadOnlyDictionary<string, string>? FieldErrors = null)
{
    public bool Succeeded => Message is null;
}

/// <summary>
/// Typed client for M4's API (006 contracts/api.md). It uses the app's <see cref="HttpClient"/> (CSRF header, 401/403 handling by
/// <see cref="ApiErrorHandler"/>). Server text is never shown: a failure becomes the message <c>Feedback_Error_&lt;code&gt;</c> of
/// <c>UiText</c>, or the global <c>Problem_&lt;code&gt;</c> for a code M4 does not own. The stories add the calls of their pages.
/// </summary>
public sealed class ReviewsApi(HttpClient http, IStringLocalizer<UiText> localizer)
{
    public const string BaseUrl = "api/feedback";

    public const string DriverUrl = BaseUrl + "/driver";

    /// <summary>The most booking ids one <see cref="GetBookingStatesAsync"/> call may carry (contracts/api.md #6).</summary>
    public const int MaxStateIds = 50;

    /// <summary>#1: one page of the visible reviews of a published parking with its totals; <paramref name="stars"/> filters.</summary>
    public async Task<ReviewsResult<ReviewPage>> GetReviewsAsync(
        Guid parkingId, int? stars = null, int page = 1, CancellationToken cancellationToken = default)
    {
        var url = $"{BaseUrl}/parkings/{parkingId}/reviews?page={page}" + (stars is { } s ? $"&stars={s}" : "");
        using var response = await http.GetAsync(url, cancellationToken);
        return await ReadAsync<ReviewPage>(response, cancellationToken);
    }

    /// <summary>#2: the Driver's reviews, newest first.</summary>
    public async Task<ReviewsResult<IReadOnlyList<MyReviewDto>>> GetMineAsync(CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{DriverUrl}/reviews", cancellationToken);
        return await ReadAsync<IReadOnlyList<MyReviewDto>>(response, cancellationToken);
    }

    /// <summary>#3: reviews an ended booking (201 with the review).</summary>
    public async Task<ReviewsResult<MyReviewDto>> CreateAsync(Guid bookingId, ReviewRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{DriverUrl}/bookings/{bookingId}/review", request, cancellationToken);
        return await ReadAsync<MyReviewDto>(response, cancellationToken);
    }

    /// <summary>#4: edits the Driver's review.</summary>
    public async Task<ReviewsResult<MyReviewDto>> EditAsync(Guid reviewId, ReviewRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync($"{DriverUrl}/reviews/{reviewId}", request, cancellationToken);
        return await ReadAsync<MyReviewDto>(response, cancellationToken);
    }

    /// <summary>#5: deletes the Driver's review (204).</summary>
    public async Task<ReviewsResult<bool>> DeleteAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        using var response = await http.DeleteAsync($"{DriverUrl}/reviews/{reviewId}", cancellationToken);
        var result = await ReadAsync<bool>(response, cancellationToken);
        return result.Succeeded ? result with { Value = true } : result;
    }

    /// <summary>#6: the review and the open complaint of each booking among <paramref name="bookingIds"/> (at most 50 per call).</summary>
    public async Task<ReviewsResult<IReadOnlyList<BookingFeedbackState>>> GetBookingStatesAsync(
        IEnumerable<Guid> bookingIds, CancellationToken cancellationToken = default)
    {
        var ids = string.Join(',', bookingIds.Distinct().Take(MaxStateIds));
        using var response = await http.GetAsync($"{DriverUrl}/booking-states?ids={ids}", cancellationToken);
        return await ReadAsync<IReadOnlyList<BookingFeedbackState>>(response, cancellationToken);
    }

    public const string OwnerUrl = BaseUrl + "/owner";

    /// <summary>#11: the Owner's active parkings with their open complaints.</summary>
    public async Task<ReviewsResult<IReadOnlyList<OwnerParkingDto>>> GetOwnerParkingsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{OwnerUrl}/parkings", cancellationToken);
        return await ReadAsync<IReadOnlyList<OwnerParkingDto>>(response, cancellationToken);
    }

    /// <summary>#12: posts the Owner's reply to a review, or edits it.</summary>
    public async Task<ReviewsResult<ReplyDto>> ReplyAsync(Guid reviewId, string text, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync($"{OwnerUrl}/reviews/{reviewId}/reply", new ReplyRequest(text), cancellationToken);
        return await ReadAsync<ReplyDto>(response, cancellationToken);
    }

    /// <summary>#24 (009): the stored analysis of a parking and what changed since; no AI call.</summary>
    public async Task<ReviewsResult<ReviewAnalysisStateDto>> GetAnalysisAsync(Guid parkingId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{OwnerUrl}/parkings/{parkingId}/analysis", cancellationToken);
        return await ReadAsync<ReviewAnalysisStateDto>(response, cancellationToken);
    }

    /// <summary>#25 (009): runs an analysis (AI, or the automatic one) and stores it; the answer has the same shape as #24.</summary>
    public async Task<ReviewsResult<ReviewAnalysisStateDto>> AnalyseAsync(Guid parkingId, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{OwnerUrl}/parkings/{parkingId}/analysis", null, cancellationToken);
        return await ReadAsync<ReviewAnalysisStateDto>(response, cancellationToken);
    }

    public const string AdminUrl = BaseUrl + "/admin";

    private static string AreaUrl(AuthorRole role) => role switch
    {
        AuthorRole.Owner => OwnerUrl,
        AuthorRole.Administrator => AdminUrl,
        _ => DriverUrl,
    };

    /// <summary>#16: reviews of any parking for the Administrator, newest first, 20 a page; <paramref name="hidden"/> filters by visibility.</summary>
    public async Task<ReviewsResult<IReadOnlyList<AdminReviewDto>>> GetAdminReviewsAsync(
        bool? hidden = null, Guid? parkingId = null, int page = 1, CancellationToken cancellationToken = default, bool aiFlagged = false)
    {
        var url = $"{AdminUrl}/reviews?page={page}" + (hidden is { } h ? $"&hidden={(h ? "true" : "false")}" : "") + (parkingId is { } p ? $"&parkingId={p}" : "")
            + (aiFlagged ? "&aiFlagged=true" : "");
        using var response = await http.GetAsync(url, cancellationToken);
        return await ReadAsync<IReadOnlyList<AdminReviewDto>>(response, cancellationToken);
    }

    /// <summary>#17: hides a review with its reason (5–300 characters).</summary>
    public async Task<ReviewsResult<AdminReviewDto>> HideReviewAsync(Guid reviewId, string reason, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{AdminUrl}/reviews/{reviewId}/hide", new HideReviewRequest(reason), cancellationToken);
        return await ReadAsync<AdminReviewDto>(response, cancellationToken);
    }

    /// <summary>#18: restores a hidden review.</summary>
    public async Task<ReviewsResult<AdminReviewDto>> RestoreReviewAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{AdminUrl}/reviews/{reviewId}/restore", null, cancellationToken);
        return await ReadAsync<AdminReviewDto>(response, cancellationToken);
    }

    /// <summary>#19: the hides and restores of a review, oldest first.</summary>
    public async Task<ReviewsResult<IReadOnlyList<ModerationEntryDto>>> GetReviewHistoryAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{AdminUrl}/reviews/{reviewId}/history", cancellationToken);
        return await ReadAsync<IReadOnlyList<ModerationEntryDto>>(response, cancellationToken);
    }

    /// <summary>#7: the Driver's complaints, newest first.</summary>
    public async Task<ReviewsResult<IReadOnlyList<ComplaintSummaryDto>>> GetMyComplaintsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{DriverUrl}/complaints", cancellationToken);
        return await ReadAsync<IReadOnlyList<ComplaintSummaryDto>>(response, cancellationToken);
    }

    /// <summary>#8: files a complaint on a booking of the Driver (201 with the complaint).</summary>
    public async Task<ReviewsResult<ComplaintDto>> FileComplaintAsync(Guid bookingId, ComplaintRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{DriverUrl}/bookings/{bookingId}/complaints", request, cancellationToken);
        return await ReadAsync<ComplaintDto>(response, cancellationToken);
    }

    /// <summary>#9, #14, #21: one complaint with its conversation, through the endpoint group of <paramref name="role"/>.</summary>
    public async Task<ReviewsResult<ComplaintDto>> GetComplaintAsync(AuthorRole role, Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{AreaUrl(role)}/complaints/{id}", cancellationToken);
        return await ReadAsync<ComplaintDto>(response, cancellationToken);
    }

    /// <summary>#10, #15, #22: one message in the conversation, as <paramref name="role"/> (the server takes the role from the group).</summary>
    public async Task<ReviewsResult<ComplaintMessageDto>> SendComplaintMessageAsync(
        AuthorRole role, Guid id, string text, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{AreaUrl(role)}/complaints/{id}/messages", new ComplaintMessageRequest(text), cancellationToken);
        return await ReadAsync<ComplaintMessageDto>(response, cancellationToken);
    }

    /// <summary>#13: the complaints of one parking of the Owner, newest first, 20 a page.</summary>
    public async Task<ReviewsResult<IReadOnlyList<ComplaintSummaryDto>>> GetParkingComplaintsAsync(
        Guid parkingId, ComplaintStatus? status = null, int page = 1, CancellationToken cancellationToken = default)
    {
        var url = $"{OwnerUrl}/parkings/{parkingId}/complaints?page={page}" + (status is { } s ? $"&status={s}" : "");
        using var response = await http.GetAsync(url, cancellationToken);
        return await ReadAsync<IReadOnlyList<ComplaintSummaryDto>>(response, cancellationToken);
    }

    /// <summary>#20: every complaint for the Administrator, by status and parking, newest first, 20 a page.</summary>
    public async Task<ReviewsResult<IReadOnlyList<ComplaintSummaryDto>>> GetAllComplaintsAsync(
        ComplaintStatus? status = null, Guid? parkingId = null, int page = 1, CancellationToken cancellationToken = default)
    {
        var url = $"{AdminUrl}/complaints?page={page}" + (status is { } s ? $"&status={s}" : "") + (parkingId is { } p ? $"&parkingId={p}" : "");
        using var response = await http.GetAsync(url, cancellationToken);
        return await ReadAsync<IReadOnlyList<ComplaintSummaryDto>>(response, cancellationToken);
    }

    /// <summary>#23: the Administrator moves a complaint's status.</summary>
    public async Task<ReviewsResult<ComplaintDto>> SetComplaintStatusAsync(Guid id, ComplaintStatus status, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{AdminUrl}/complaints/{id}/status", new SetComplaintStatusRequest(status), cancellationToken);
        return await ReadAsync<ComplaintDto>(response, cancellationToken);
    }

    /// <summary>The key of the message of a code: M4's own <c>Feedback_Error_&lt;code&gt;</c> when it exists.</summary>
    public static string ErrorKey(string code) => "Feedback_Error_" + code;

    /// <summary>Turns a reply into a <see cref="ReviewsResult{T}"/>: the JSON body on success, else the localized problem.</summary>
    internal async Task<ReviewsResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = response.StatusCode == HttpStatusCode.NoContent
                ? default
                : await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            return new ReviewsResult<T>(value, response.StatusCode);
        }

        var (type, fields) = await ReadProblemAsync(response, cancellationToken);
        return new ReviewsResult<T>(default, response.StatusCode, await MessageAsync(response, type, fields, cancellationToken), fields);
    }

    private async Task<string> MessageAsync(
        HttpResponseMessage response, string? type, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken)
    {
        // A 400 names the wrong field's code: show that text; any code M4 has a message for; else the global message.
        var code = type == FeedbackProblemTypes.Invalid && fields.Values.FirstOrDefault() is { } field ? field
            : response.StatusCode == HttpStatusCode.TooManyRequests ? "rate_limited"
            : type;
        if (code is not null && localizer[ErrorKey(code)] is { ResourceNotFound: false } known)
        {
            return known.Value;
        }

        return await ApiErrorHandler.GetMessageAsync(response, localizer, cancellationToken);
    }

    private static async Task<(string? Type, IReadOnlyDictionary<string, string> Fields)> ReadProblemAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (body.Length == 0)
            {
                return (null, new Dictionary<string, string>());
            }

            using var doc = JsonDocument.Parse(body);
            var type = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String
                ? t.GetString()
                : null;
            var fields = new Dictionary<string, string>();
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in errors.EnumerateObject())
                {
                    if (field.Value is { ValueKind: JsonValueKind.Array } codes && codes.GetArrayLength() > 0 && codes[0].GetString() is { } code)
                    {
                        fields[field.Name] = code;
                    }
                }
            }

            return (type, fields);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            return (null, new Dictionary<string, string>());
        }
    }
}
