using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Localization;
using Parkiny.Client.Auth;
using Parkiny.Client.Resources;
using Parkiny.Shared.Payments;

namespace Parkiny.Client.Modules.Payments;

/// <summary>
/// The outcome of one <c>/api/payments</c> call: the reply on success, otherwise the localized problem
/// message and, for <c>validation</c>, each field's code (<see cref="RateRules.Errors"/>), so the page shows
/// its own text next to the field.
/// </summary>
public sealed record PaymentsResult<T>(
    T? Value,
    HttpStatusCode Status,
    string? Message = null,
    IReadOnlyDictionary<string, string>? FieldErrors = null)
{
    public bool Succeeded => Message is null;
}

/// <summary>
/// Typed client for M3's API (005 contracts/api.md). It uses the app's <see cref="HttpClient"/> (CSRF header,
/// 401/403 handling by <see cref="ApiErrorHandler"/>). Server text is never shown: failures become messages
/// from <c>UiText</c> (<c>Problem_&lt;code&gt;</c>). The user stories (US1–US6) add the calls.
/// </summary>
public sealed class PaymentsApi(HttpClient http, IStringLocalizer<UiText> localizer)
{
    public const string BaseUrl = "api/payments";

    public const string OwnerUrl = BaseUrl + "/owner";

    /// <summary>US1: the parking's space types with their hourly rates.</summary>
    public async Task<PaymentsResult<RatesDto>> GetRatesAsync(Guid parkingId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(RatesUrl(parkingId), cancellationToken);
        return await ReadAsync<RatesDto>(response, cancellationToken);
    }

    /// <summary>US1: saves the rates sent (null clears one); the reply is the page as saved.</summary>
    public async Task<PaymentsResult<RatesDto>> SaveRatesAsync(
        Guid parkingId, IReadOnlyList<RateDto> rates, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync(RatesUrl(parkingId), new SaveRatesRequest(rates), cancellationToken);
        return await ReadAsync<RatesDto>(response, cancellationToken);
    }

    /// <summary>008 US1: the undecided suggestions of the parking and the last decided ones.</summary>
    public async Task<PaymentsResult<PriceSuggestionsDto>> GetPriceSuggestionsAsync(Guid parkingId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(PriceSuggestionsUrl(parkingId), cancellationToken);
        return await ReadAsync<PriceSuggestionsDto>(response, cancellationToken);
    }

    /// <summary>008 US1: « Suggérer un prix »; the rows replace the parking's undecided ones. Nothing is applied.</summary>
    public async Task<PaymentsResult<PriceSuggestionRunDto>> SuggestPriceAsync(Guid parkingId, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync(PriceSuggestionsUrl(parkingId), null, cancellationToken);
        return await ReadAsync<PriceSuggestionRunDto>(response, cancellationToken);
    }

    /// <summary>008 US1: « Appliquer »: the rate changes, with the decision.</summary>
    public async Task<PaymentsResult<PriceSuggestionDto>> ApplyPriceSuggestionAsync(Guid suggestionId, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{OwnerUrl}/price-suggestions/{suggestionId}/apply", null, cancellationToken);
        return await ReadAsync<PriceSuggestionDto>(response, cancellationToken);
    }

    /// <summary>008 US1: « Ignorer »: only the decision is recorded.</summary>
    public async Task<PaymentsResult<PriceSuggestionDto>> IgnorePriceSuggestionAsync(Guid suggestionId, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{OwnerUrl}/price-suggestions/{suggestionId}/ignore", null, cancellationToken);
        return await ReadAsync<PriceSuggestionDto>(response, cancellationToken);
    }

    private static string PriceSuggestionsUrl(Guid parkingId) => $"{OwnerUrl}/parkings/{parkingId}/price-suggestions";

    /// <summary>US3: the payment page of a pending booking (amount, deadline, last attempt).</summary>
    public async Task<PaymentsResult<PayPageDto>> GetPayPageAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{BaseUrl}/bookings/{bookingId}/pay", cancellationToken);
        return await ReadAsync<PayPageDto>(response, cancellationToken);
    }

    /// <summary>US3: registers the payment at the gateway; the reply says where to send the Driver.</summary>
    public async Task<PaymentsResult<StartPaymentResponse>> StartAsync(Guid bookingId, string language, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{BaseUrl}/bookings/{bookingId}/start", new StartPaymentRequest(language), cancellationToken);
        return await ReadAsync<StartPaymentResponse>(response, cancellationToken);
    }

    /// <summary>US3 (simulator only): the order the simulator's page shows.</summary>
    public async Task<PaymentsResult<SimulatorOrderDto>> GetSimulatorOrderAsync(string orderId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{BaseUrl}/simulator/{Uri.EscapeDataString(orderId)}", cancellationToken);
        return await ReadAsync<SimulatorOrderDto>(response, cancellationToken);
    }

    /// <summary>US3 (simulator only): « Payer » (false) or « Simuler un refus » (true).</summary>
    public async Task<PaymentsResult<object>> SimulatorPayAsync(string orderId, bool decline, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync($"{BaseUrl}/simulator/{Uri.EscapeDataString(orderId)}", new SimulatorPayRequest(decline), cancellationToken);
        return await ReadAsync<object>(response, cancellationToken);
    }

    /// <summary>US4: the receipt of a successful payment.</summary>
    public async Task<PaymentsResult<ReceiptDto>> GetReceiptAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{BaseUrl}/{paymentId}/receipt", cancellationToken);
        return await ReadAsync<ReceiptDto>(response, cancellationToken);
    }

    /// <summary>US4: « Mes paiements », newest first, 50 per page.</summary>
    public async Task<PaymentsResult<IReadOnlyList<MyPaymentDto>>> GetMyPaymentsAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{BaseUrl}/mine?page={page}", cancellationToken);
        return await ReadAsync<IReadOnlyList<MyPaymentDto>>(response, cancellationToken);
    }

    /// <summary>US5 (Administrator): refunds still failing 24 hours after their first try.</summary>
    public async Task<PaymentsResult<IReadOnlyList<FailedRefundDto>>> GetFailedRefundsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"{BaseUrl}/admin/failed-refunds", cancellationToken);
        return await ReadAsync<IReadOnlyList<FailedRefundDto>>(response, cancellationToken);
    }

    /// <summary>US6 (Owner): paid, refunded and net per day of <paramref name="month"/>, or per month of the year when it is null.</summary>
    public async Task<PaymentsResult<EarningsDto>> GetEarningsAsync(
        int year, int? month, Guid? parkingId, CancellationToken cancellationToken = default)
    {
        var url = $"{BaseUrl}/owner/earnings?year={year}" + (month is { } m ? $"&month={m}" : "") + (parkingId is { } p ? $"&parkingId={p}" : "");
        using var response = await http.GetAsync(url, cancellationToken);
        return await ReadAsync<EarningsDto>(response, cancellationToken);
    }

    private static string RatesUrl(Guid parkingId) => $"{OwnerUrl}/parkings/{parkingId}/rates";

    /// <summary>Turns a reply into a <see cref="PaymentsResult{T}"/>: the JSON body on success, else the localized problem.</summary>
    private async Task<PaymentsResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = response.StatusCode == HttpStatusCode.NoContent
                ? default
                : await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            return new PaymentsResult<T>(value, response.StatusCode);
        }

        // The handler buffers the body, so it can be read again for the field codes.
        var message = await ApiErrorHandler.GetMessageAsync(response, localizer, cancellationToken);
        return new PaymentsResult<T>(default, response.StatusCode, message, await FieldErrorsAsync(response, cancellationToken));
    }

    /// <summary>A validation problem's <c>errors</c>, field → first code; empty for any other reply.</summary>
    private static async Task<IReadOnlyDictionary<string, string>> FieldErrorsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var problem = body.Length == 0 ? null : JsonSerializer.Deserialize<ValidationBody>(body, JsonSerializerOptions.Web);
            return problem?.Errors?
                .Where(e => e.Value is { Length: > 0 })
                .ToDictionary(e => e.Key, e => e.Value[0], StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, string>();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            return new Dictionary<string, string>();
        }
    }

    private sealed record ValidationBody(Dictionary<string, string[]>? Errors);
}
