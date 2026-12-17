using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Parkiny.Api.Modules.Payments.Gateways;

/// <summary>
/// The real gateway (005 contracts/gateway.md "ClicToPayGateway"; FR-022, FR-023; decision D8): SMT's merchant
/// REST API on a typed <see cref="HttpClient"/>. Amounts are in millimes, currency 788 (TND). Network errors,
/// timeouts, HTTP errors and unreadable answers come back as <see cref="GatewayErrors.Unavailable"/>, never
/// as exceptions. The merchant user name and password are only sent, never logged (FR-025).
/// </summary>
public sealed class ClicToPayGateway(HttpClient http, IOptions<PaymentsOptions> options, ILogger<ClicToPayGateway> logger) : IPaymentGateway
{
    /// <summary>ISO 4217 numeric code of the Tunisian dinar.</summary>
    public const string CurrencyTnd = "788";

    public string Provider => PaymentsOptions.ClicToPayProvider;

    public async Task<GatewayRegistration> RegisterAsync(GatewayOrder order, CancellationToken ct)
    {
        var answer = await PostAsync("register.do", new Dictionary<string, string>
        {
            ["orderNumber"] = order.PaymentId.ToString("N"),
            ["amount"] = order.AmountMillimes.ToString(CultureInfo.InvariantCulture),
            ["currency"] = CurrencyTnd,
            ["returnUrl"] = order.ReturnUrl.ToString(),
            ["failUrl"] = order.FailUrl.ToString(),
            ["language"] = order.Language,
        }, ct);

        if (answer is null)
        {
            return new GatewayRegistration(false, null, null, GatewayErrors.Unavailable);
        }

        var root = answer.Value;
        var code = ErrorCodeOf(root);
        var orderId = StringOf(root, "orderId");
        var formUrl = StringOf(root, "formUrl");
        if (code is null or "0" && orderId is not null && Uri.TryCreate(formUrl, UriKind.Absolute, out var form))
        {
            return new GatewayRegistration(true, orderId, form, null);
        }

        return new GatewayRegistration(false, null, null, code is null or "0" ? GatewayErrors.Unavailable : "clictopay_" + code);
    }

    public async Task<GatewayStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        var answer = await PostAsync("getOrderStatusExtended.do", new Dictionary<string, string> { ["orderId"] = gatewayOrderId }, ct);
        if (answer is null)
        {
            return new GatewayStatus(GatewayOrderState.Unknown, null, GatewayErrors.Unavailable);
        }

        var root = answer.Value;
        var code = ErrorCodeOf(root);
        if (code is not null and not "0")
        {
            return new GatewayStatus(GatewayOrderState.Unknown, null, "clictopay_" + code);
        }

        var amount = root.TryGetProperty("amount", out var a) && a.ValueKind == JsonValueKind.Number && a.TryGetInt32(out var millimes)
            ? millimes
            : (int?)null;
        var status = root.TryGetProperty("orderStatus", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt32(out var n) ? n : -1;
        var state = status switch
        {
            2 => GatewayOrderState.Paid,
            0 or 1 => GatewayOrderState.NotPaid,
            3 or 6 => GatewayOrderState.Declined,
            4 => GatewayOrderState.Refunded,
            _ => GatewayOrderState.Unknown,
        };
        return new GatewayStatus(state, amount, null);
    }

    public async Task<GatewayRefund> RefundAsync(string gatewayOrderId, int amountMillimes, CancellationToken ct)
    {
        var answer = await PostAsync("refund.do", new Dictionary<string, string>
        {
            ["orderId"] = gatewayOrderId,
            ["amount"] = amountMillimes.ToString(CultureInfo.InvariantCulture),
        }, ct);

        if (answer is null)
        {
            return new GatewayRefund(false, GatewayErrors.Unavailable);
        }

        var code = ErrorCodeOf(answer.Value);
        return code is null or "0" ? new GatewayRefund(true, null) : new GatewayRefund(false, "clictopay_" + code);
    }

    /// <summary>Posts the form with the merchant credentials; null when the call failed in any way.</summary>
    private async Task<JsonElement?> PostAsync(string path, Dictionary<string, string> fields, CancellationToken ct)
    {
        var settings = options.Value.ClicToPay;
        fields["userName"] = settings.UserName ?? "";
        fields["password"] = settings.Password ?? "";
        try
        {
            using var content = new FormUrlEncodedContent(fields);
            using var response = await http.PostAsync(path, content, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("ClicToPay {Path} answered HTTP {Status}.", path, (int)response.StatusCode);
                return null;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning("ClicToPay {Path} answered something that is not an object.", path);
                return null;
            }

            // Cloned: the document is disposed here. Credentials are never part of what is logged.
            var root = document.RootElement.Clone();
            logger.LogDebug("ClicToPay {Path} answered errorCode {ErrorCode}.", path, ErrorCodeOf(root) ?? "none");
            return root;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            logger.LogWarning("ClicToPay {Path} failed: {Error}.", path, e.GetType().Name);
            return null;
        }
    }

    /// <summary>The <c>errorCode</c> of an answer as text (the API sends it as a string or a number); null when absent.</summary>
    private static string? ErrorCodeOf(JsonElement root) =>
        root.TryGetProperty("errorCode", out var code)
            ? code.ValueKind switch
            {
                JsonValueKind.String => code.GetString(),
                JsonValueKind.Number => code.GetRawText(),
                _ => null,
            }
            : null;

    private static string? StringOf(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
