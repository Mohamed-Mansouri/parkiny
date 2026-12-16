using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Parkiny.Client.Localization;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;

namespace Parkiny.Client.Auth;

/// <summary>
/// Reacts to API errors: any 401/403 makes <see cref="BffAuthenticationStateProvider"/> read the
/// session again; 401 → sign-in; 403 <c>account_suspended</c> → <c>/suspended</c>.
/// Other problems are left to the caller, who can turn them into a localized message with
/// <see cref="GetMessageAsync"/>.
/// </summary>
public sealed class ApiErrorHandler(NavigationManager navigation, BffAuthenticationStateProvider authState) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
        {
            return response;
        }

        _ = authState.RefreshAsync();

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            var returnUrl = "/" + navigation.ToBaseRelativePath(navigation.Uri);
            navigation.NavigateTo("/bff/login?returnUrl=" + Uri.EscapeDataString(returnUrl), forceLoad: true);
            return response;
        }

        var problem = await ReadProblemAsync(response, cancellationToken);
        if (problem?.Type == ProblemTypes.AccountSuspended)
        {
            navigation.NavigateTo("/" + BffAuthenticationStateProvider.SuspendedPath);
        }

        return response;
    }

    /// <summary>
    /// The localized message for a failed API response, chosen by its problem type code
    /// (<see cref="ProblemMessages"/>). Text sent by the server (title, detail, errors) is never shown.
    /// </summary>
    public static async Task<string> GetMessageAsync(
        HttpResponseMessage response, IStringLocalizer localizer, CancellationToken cancellationToken = default)
    {
        var problem = await ReadProblemAsync(response, cancellationToken);
        var text = localizer[ProblemMessages.KeyFor(problem?.Type, response.StatusCode)].Value;
        // 004 FR-022a: « 2 réservations à venir : annulez-les d'abord depuis la vue du jour ».
        return problem?.Type == BookingProblemTypes.SpacesBookedOutOfService
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture, text, problem.Bookings?.Length ?? 0)
            : text;
    }

    /// <summary>
    /// The field names (camelCase) of a <c>validation</c> problem's <c>errors</c>, so a form can mark its
    /// fields with its own localized text; empty for any other response.
    /// </summary>
    public static async Task<IReadOnlyCollection<string>> GetErrorFieldsAsync(
        HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        var problem = await ReadProblemAsync(response, cancellationToken);
        return problem?.Errors?.Keys.ToList() ?? [];
    }

    /// <summary>
    /// The lines to show under the message of a failed API response: the localized missing items of
    /// <c>publish_incomplete</c>, or the space codes of <c>spaces_booked</c> / <c>duplicate_space_code</c>
    /// (<see cref="ProblemMessages.ListItems"/>); empty for any other response.
    /// </summary>
    public static async Task<IReadOnlyList<string>> GetListItemsAsync(
        HttpResponseMessage response, IStringLocalizer localizer, CancellationToken cancellationToken = default)
    {
        var problem = await ReadProblemAsync(response, cancellationToken);
        return ProblemMessages.ListItems(problem?.Type, problem?.Missing, problem?.Codes, key => localizer[key], problem?.Bookings);
    }

    private static async Task<Problem?> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            // Read from the buffer as text: the body is read more than once (message, then list items), and
            // a second ReadFromJsonAsync would get the cached stream already at its end (P-0071 bug: the
            // publish refusal showed "Missing:" with no items).
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return body.Length == 0 ? null : JsonSerializer.Deserialize<Problem>(body, JsonSerializerOptions.Web);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private sealed record Problem(
        string? Type,
        string? Title,
        string? Detail,
        Dictionary<string, string[]>? Errors,
        string[]? Missing,
        string[]? Codes,
        BookedSlotDto[]? Bookings);
}
