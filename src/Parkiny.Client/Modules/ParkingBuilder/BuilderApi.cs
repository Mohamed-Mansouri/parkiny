using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Localization;
using Parkiny.Client.Auth;
using Parkiny.Client.Resources;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Client.Modules.ParkingBuilder;

/// <summary>
/// The outcome of one <c>/api/builder</c> call: the reply on success, otherwise what the page shows.
/// <see cref="Message"/> is the localized problem message, <see cref="ListItems"/> the lines under it
/// (missing items, space codes), and <see cref="ErrorFields"/> the camelCase fields of a
/// <c>validation</c> problem, so a form can mark them with its own text.
/// </summary>
public sealed record BuilderResult<T>(
    T? Value,
    HttpStatusCode Status,
    string? Message = null,
    IReadOnlyList<string>? ListItems = null,
    IReadOnlyCollection<string>? ErrorFields = null)
{
    public bool Succeeded => Message is null;
}

/// <summary>
/// Typed client for M1's API (contracts/api.md). It uses the app's <see cref="HttpClient"/>, which already
/// sends the CSRF header and handles 401/403 (<see cref="ApiErrorHandler"/>). Server text is never shown:
/// failures become localized messages from <c>UiText</c>. The user stories (US1–US8) add the calls.
/// </summary>
public sealed class BuilderApi(HttpClient http, IStringLocalizer<UiText> localizer)
{
    public const string BaseUrl = "api/builder";

    public const string ParkingsUrl = BaseUrl + "/parkings";

    /// <summary>"Mes parkings": the caller's parkings, newest first (US2).</summary>
    public async Task<BuilderResult<IReadOnlyList<ParkingSummary>>> ListParkingsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(ParkingsUrl, cancellationToken);
        return await ReadAsync<IReadOnlyList<ParkingSummary>>(response, cancellationToken);
    }

    /// <summary>Creates a draft parking with its first level (US1).</summary>
    public async Task<BuilderResult<ParkingDetails>> CreateParkingAsync(CreateParkingRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync(ParkingsUrl, request, cancellationToken);
        return await ReadAsync<ParkingDetails>(response, cancellationToken);
    }

    /// <summary>One parking's details and levels (US1).</summary>
    public async Task<BuilderResult<ParkingDetails>> GetParkingAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{ParkingsUrl}/{id}", cancellationToken);
        return await ReadAsync<ParkingDetails>(response, cancellationToken);
    }

    /// <summary>Changes a parking's details; its status is kept (US1, FR-003).</summary>
    public async Task<BuilderResult<ParkingDetails>> UpdateParkingAsync(Guid id, SaveParkingRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync($"{ParkingsUrl}/{id}", request, cancellationToken);
        return await ReadAsync<ParkingDetails>(response, cancellationToken);
    }

    /// <summary>Publishes a draft (US6); refused with <c>publish_incomplete</c> and every missing item.</summary>
    public async Task<BuilderResult<ParkingDetails>> PublishParkingAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{ParkingsUrl}/{id}/publish", content: null, cancellationToken);
        return await ReadAsync<ParkingDetails>(response, cancellationToken);
    }

    /// <summary>Unpublishes a parking (US8); refused with <c>has_future_bookings</c> or <c>not_published</c>.</summary>
    public async Task<BuilderResult<ParkingDetails>> UnpublishParkingAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{ParkingsUrl}/{id}/unpublish", content: null, cancellationToken);
        return await ReadAsync<ParkingDetails>(response, cancellationToken);
    }

    /// <summary>
    /// Deletes a draft (US8): for good if it was never published, otherwise archived; refused with
    /// <c>parking_published</c> while it is published.
    /// </summary>
    public async Task<BuilderResult<object>> DeleteParkingAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.DeleteAsync($"{ParkingsUrl}/{id}", cancellationToken);
        return await ReadAsync<object>(response, cancellationToken);
    }

    /// <summary>The layout of one level (US3).</summary>
    public async Task<BuilderResult<LevelLayout>> GetLayoutAsync(Guid parkingId, Guid levelId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(LayoutUrl(parkingId, levelId), cancellationToken);
        return await ReadAsync<LevelLayout>(response, cancellationToken);
    }

    /// <summary>Saves the whole layout of one level; the reply is the layout as stored (US3, research.md B3).</summary>
    public async Task<BuilderResult<LevelLayout>> SaveLayoutAsync(
        Guid parkingId, Guid levelId, LevelLayout layout, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync(LayoutUrl(parkingId, levelId), layout, cancellationToken);
        return await ReadAsync<LevelLayout>(response, cancellationToken);
    }

    /// <summary>Adds a level after the others (US5).</summary>
    public async Task<BuilderResult<LevelSummary>> AddLevelAsync(Guid parkingId, string name, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync(LevelsUrl(parkingId), new LevelNameRequest(name), cancellationToken);
        return await ReadAsync<LevelSummary>(response, cancellationToken);
    }

    /// <summary>Renames a level (US5).</summary>
    public async Task<BuilderResult<LevelSummary>> RenameLevelAsync(Guid parkingId, Guid levelId, string name, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync($"{LevelsUrl(parkingId)}/{levelId}", new LevelNameRequest(name), cancellationToken);
        return await ReadAsync<LevelSummary>(response, cancellationToken);
    }

    /// <summary>Puts the levels in this order, every level exactly once (US5).</summary>
    public async Task<BuilderResult<IReadOnlyList<LevelSummary>>> ReorderLevelsAsync(
        Guid parkingId, IReadOnlyList<Guid> levelIds, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync($"{LevelsUrl(parkingId)}/order", new LevelOrderRequest(levelIds), cancellationToken);
        return await ReadAsync<IReadOnlyList<LevelSummary>>(response, cancellationToken);
    }

    /// <summary>Deletes a level with its contents (US5); refused when its spaces have future bookings.</summary>
    public async Task<BuilderResult<object>> DeleteLevelAsync(Guid parkingId, Guid levelId, CancellationToken cancellationToken = default)
    {
        using var response = await http.DeleteAsync($"{LevelsUrl(parkingId)}/{levelId}", cancellationToken);
        return await ReadAsync<object>(response, cancellationToken);
    }

    private static string LevelsUrl(Guid parkingId) => $"{ParkingsUrl}/{parkingId}/levels";

    private static string LayoutUrl(Guid parkingId, Guid levelId) => $"{ParkingsUrl}/{parkingId}/levels/{levelId}/layout";

    /// <summary>Turns a reply into a <see cref="BuilderResult{T}"/>: the JSON body on success, else the localized problem.</summary>
    internal async Task<BuilderResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = response.StatusCode == HttpStatusCode.NoContent
                ? default
                : await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            return new BuilderResult<T>(value, response.StatusCode);
        }

        return new BuilderResult<T>(
            default,
            response.StatusCode,
            await ApiErrorHandler.GetMessageAsync(response, localizer, cancellationToken),
            await ApiErrorHandler.GetListItemsAsync(response, localizer, cancellationToken),
            await ApiErrorHandler.GetErrorFieldsAsync(response, cancellationToken));
    }
}
