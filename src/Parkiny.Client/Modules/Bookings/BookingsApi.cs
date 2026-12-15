using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Localization;
using Parkiny.Client.Auth;
using Parkiny.Client.Resources;

namespace Parkiny.Client.Modules.Bookings;

/// <summary>
/// The outcome of one <c>/api/bookings</c> call: the reply on success, otherwise the localized problem
/// message and, for <c>validation</c>, the camelCase fields to mark.
/// </summary>
public sealed record BookingsResult<T>(
    T? Value,
    HttpStatusCode Status,
    string? Message = null,
    IReadOnlyCollection<string>? ErrorFields = null)
{
    public bool Succeeded => Message is null;
}

/// <summary>
/// Typed client for M2's API (004 contracts/api.md). It uses the app's <see cref="HttpClient"/> (CSRF
/// header, 401/403 handling by <see cref="ApiErrorHandler"/>). Server text is never shown: failures become
/// messages from <c>UiText</c> (<c>Problem_&lt;code&gt;</c>). The user stories (US1–US6) add the calls.
/// </summary>
public sealed class BookingsApi(HttpClient http, IStringLocalizer<UiText> localizer)
{
    public const string BaseUrl = "api/bookings";

    public const string OwnerUrl = BaseUrl + "/owner";

    /// <summary>GET of an M2 URL, read as <typeparamref name="T"/> or as the localized problem.</summary>
    internal async Task<BookingsResult<T>> GetAsync<T>(string url, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(url, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    /// <summary>Turns a reply into a <see cref="BookingsResult{T}"/>: the JSON body on success, else the localized problem.</summary>
    internal async Task<BookingsResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = response.StatusCode == HttpStatusCode.NoContent
                ? default
                : await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            return new BookingsResult<T>(value, response.StatusCode);
        }

        return new BookingsResult<T>(
            default,
            response.StatusCode,
            await ApiErrorHandler.GetMessageAsync(response, localizer, cancellationToken),
            await ApiErrorHandler.GetErrorFieldsAsync(response, cancellationToken));
    }
}
