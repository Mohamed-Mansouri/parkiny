using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Localization;
using Parkiny.Client.Auth;
using Parkiny.Client.Resources;
using Parkiny.Shared.Bookings;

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

    public const string MineUrl = BaseUrl + "/mine";

    public const string AssistUrl = BaseUrl + "/assist";

    /// <summary>US1: published parkings open for the slot, near the place when there is one (else by name).</summary>
    public Task<BookingsResult<SearchResponse>> SearchAsync(
        SlotDto slot, double? lat, double? lng, int radiusKm, bool pmr = false, CancellationToken cancellationToken = default)
    {
        var url = $"{BaseUrl}/search?{SlotQuery(slot)}&radiusKm={radiusKm.ToString(CultureInfo.InvariantCulture)}";
        if (pmr)
        {
            url += "&pmr=true"; // 007: only for the « Recommandé » rule
        }

        if (lat is { } la && lng is { } lo)
        {
            url += $"&lat={la.ToString(CultureInfo.InvariantCulture)}&lng={lo.ToString(CultureInfo.InvariantCulture)}";
        }

        return GetAsync<SearchResponse>(url, cancellationToken);
    }

    /// <summary>US2: a parking's levels with each space's state for the slot.</summary>
    public Task<BookingsResult<ParkingAvailability>> GetAvailabilityAsync(Guid parkingId, SlotDto slot, CancellationToken cancellationToken = default) =>
        GetAsync<ParkingAvailability>($"{BaseUrl}/parkings/{parkingId}?{SlotQuery(slot)}", cancellationToken);

    /// <summary>US2: books a space (201 with the booking).</summary>
    public async Task<BookingsResult<BookingDto>> CreateAsync(CreateBookingRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync(BaseUrl, request, cancellationToken);
        return await ReadAsync<BookingDto>(response, cancellationToken);
    }

    /// <summary>US3: the Driver's bookings, grouped.</summary>
    public Task<BookingsResult<MyBookings>> GetMineAsync(CancellationToken cancellationToken = default) =>
        GetAsync<MyBookings>(MineUrl, cancellationToken);

    /// <summary>US3: one of the Driver's bookings.</summary>
    public Task<BookingsResult<BookingDto>> GetBookingAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<BookingDto>($"{BaseUrl}/{id}", cancellationToken);

    /// <summary>US3: cancels an upcoming booking (the reply is the cancelled booking).</summary>
    public async Task<BookingsResult<BookingDto>> CancelAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{BaseUrl}/{id}/cancel", content: null, cancellationToken);
        return await ReadAsync<BookingDto>(response, cancellationToken);
    }

    /// <summary>005 (FR-030): whether cancelling now would be refunded, for the cancel dialog.</summary>
    public Task<BookingsResult<CancelPreviewDto>> GetCancelPreviewAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<CancelPreviewDto>($"{BaseUrl}/{id}/cancel-preview", cancellationToken);

    /// <summary>US4: the booking of a scanned or typed code, with its check-in state (10 per minute).</summary>
    public Task<BookingsResult<CheckInLookup>> LookupAsync(string code, CancellationToken cancellationToken = default) =>
        GetAsync<CheckInLookup>($"{OwnerUrl}/checkin/{Uri.EscapeDataString(code)}", cancellationToken);

    /// <summary>US4: marks the arrival of the booking of a code.</summary>
    public async Task<BookingsResult<OwnerBookingDto>> CheckInAsync(string code, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{OwnerUrl}/checkin/{Uri.EscapeDataString(code)}", content: null, cancellationToken);
        return await ReadAsync<OwnerBookingDto>(response, cancellationToken);
    }

    /// <summary>US5: marks the arrival from the day view.</summary>
    public async Task<BookingsResult<OwnerBookingDto>> CheckInByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{OwnerUrl}/{id}/checkin", content: null, cancellationToken);
        return await ReadAsync<OwnerBookingDto>(response, cancellationToken);
    }

    /// <summary>US5: the day's bookings of the Owner's parkings (one parking with <paramref name="parkingId"/>).</summary>
    public Task<BookingsResult<List<OwnerDayParking>>> GetDayAsync(DateOnly day, Guid? parkingId, CancellationToken cancellationToken = default) =>
        GetAsync<List<OwnerDayParking>>(
            $"{OwnerUrl}/day?date={day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" + (parkingId is { } p ? $"&parkingId={p}" : ""),
            cancellationToken);

    /// <summary>US5: the Owner's non-archived parkings, for the filter.</summary>
    public Task<BookingsResult<List<BookingParking>>> GetOwnedParkingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<BookingParking>>($"{OwnerUrl}/parkings", cancellationToken);

    /// <summary>US5: the Owner cancels an upcoming booking with a reason (1–200 characters).</summary>
    public async Task<BookingsResult<OwnerBookingDto>> OwnerCancelAsync(Guid id, string reason, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{OwnerUrl}/{id}/cancel", new OwnerCancelRequest(reason), cancellationToken);
        return await ReadAsync<OwnerBookingDto>(response, cancellationToken);
    }

    /// <summary>007: whether the search assistant is on.</summary>
    public Task<BookingsResult<AssistInfo>> AssistInfoAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AssistInfo>(AssistUrl, cancellationToken);

    /// <summary>007: reads a sentence and returns suggested search fields (nothing is searched or booked).</summary>
    public async Task<BookingsResult<AssistSuggestion>> AssistAsync(string sentence, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync(AssistUrl, new AssistRequest(sentence), cancellationToken);
        return await ReadAsync<AssistSuggestion>(response, cancellationToken);
    }

    /// <summary>The slot as query string parameters (also used in the app's own URLs).</summary>
    public static string SlotQuery(SlotDto slot) =>
        $"startDate={Uri.EscapeDataString(slot.StartDate)}&start={Uri.EscapeDataString(slot.Start)}"
        + $"&endDate={Uri.EscapeDataString(slot.EndDate)}&end={Uri.EscapeDataString(slot.End)}";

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
