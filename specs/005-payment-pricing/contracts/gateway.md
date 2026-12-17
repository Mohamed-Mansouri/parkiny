# Contract: payment gateway

**Feature**: `005-payment-pricing` (research.md R4–R6, decisions D7–D9)

## IPaymentGateway (M3, `Modules/Payments/Gateways`)

```csharp
public interface IPaymentGateway
{
    string Provider { get; }                       // "ClicToPay" | "Simulator"

    // Registers an order; returns the gateway's order id and the page to send the Driver to.
    Task<GatewayRegistration> RegisterAsync(GatewayOrder order, CancellationToken ct);

    // Asks the gateway what happened to an order (never trusts the browser).
    Task<GatewayStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct);

    // Refunds the full amount of a paid order.
    Task<GatewayRefund> RefundAsync(string gatewayOrderId, int amountMillimes, CancellationToken ct);
}

public sealed record GatewayOrder(Guid PaymentId, int AmountMillimes, Uri ReturnUrl, Uri FailUrl, string Language);
public sealed record GatewayRegistration(bool Ok, string? OrderId, Uri? FormUrl, string? ErrorCode);
public enum GatewayOrderState { NotPaid, Paid, Declined, Refunded, Unknown }
public sealed record GatewayStatus(GatewayOrderState State, int? AmountMillimes, string? ErrorCode);
public sealed record GatewayRefund(bool Ok, string? ErrorCode);
```

- Network errors and timeouts are returned as `ErrorCode = "gateway_unavailable"`, never thrown to the
  endpoint; the caller decides (payment page message, retry later).
- What the caller does with `NotPaid` (research.md R5): on the Driver's return → payment `Declined`; in the
  sweep → stays `Started` and is asked again, until `StartedAt + HoldMinutes + 10 min` (hold plus the gateway
  page lifetime), then `Declined`. `Paid` after the hold → late payment, refunded (`RefundReason = Late`).
- Chosen once at startup by `Payments:Provider` (`Simulator` default, or `ClicToPay`); registered as a
  singleton (`ClicToPayGateway` through `AddHttpClient<ClicToPayGateway>`).

## Configuration

```json
"Payments": {
  "Provider": "Simulator",
  "WorkerEnabled": true,
  "HoldMinutes": 15,
  "ClicToPay": { "BaseUrl": "https://test.clictopay.com/payment/rest/", "TimeoutSeconds": 20 }
}
```

`Payments:ClicToPay:UserName` and `Password` come only from user-secrets (or environment variables on a
server); never in `appsettings*.json`. With `Provider = ClicToPay` and either missing, the app fails at
startup with a clear message naming the missing settings (spec edge case).

## ClicToPayGateway

| Method | HTTP | Mapping |
|---|---|---|
| `RegisterAsync` | `POST {BaseUrl}register.do` form: `userName`, `password`, `orderNumber` = payment id (`N`), `amount` = millimes, `currency` = `788`, `returnUrl`, `failUrl`, `language` | `errorCode` absent or `0` and `orderId` + `formUrl` → Ok; else `ErrorCode = "clictopay_<errorCode>"` |
| `GetStatusAsync` | `POST {BaseUrl}getOrderStatusExtended.do` form: `userName`, `password`, `orderId` | `orderStatus` 2 → `Paid`; 0, 1 → `NotPaid`; 3, 6 → `Declined`; 4 → `Refunded`; other → `Unknown`; `amount` → `AmountMillimes` |
| `RefundAsync` | `POST {BaseUrl}refund.do` form: `userName`, `password`, `orderId`, `amount` | `errorCode` `0` → Ok; else `clictopay_<errorCode>` |

- Requests and answers are logged at debug level **without** `userName` and `password`.
- Unit tests (`Unit/Payments/ClicToPayGatewayTests`) use a fake `HttpMessageHandler`: they check the URL, the
  form fields (amount in millimes, currency 788, both URLs), the answers above (success, error codes,
  malformed JSON, HTTP 500, timeout) and that credentials never appear in logs.
- The field names and status values follow SMT's merchant API and must be checked against its documentation
  before going live (quickstart.md).

## ClicToPaySimulator

- `RegisterAsync`: order id `SIM-<payment id>`, `FormUrl = /paiement/simulateur/{orderId}`.
- `GetStatusAsync`: reads `Payments.SimulatedOutcome` (`Paid` → `Paid`, `Declined` → `Declined`, null →
  `NotPaid`; refunded payments → `Refunded`).
- `RefundAsync`: Ok at once, unless `Payments:Simulator:FailRefunds` is true (tests of FR-033 retries).
- Simulator-only endpoints (mapped only when the simulator is the provider; policy `Driver`, own payment):
  - `GET /api/payments/simulator/{orderId}` → amount, parking name, return URL, seconds left in the hold (`secondsLeft`, for the page's countdown).
  - `POST /api/payments/simulator/{orderId}` `{ "decline": bool }` → sets `SimulatedOutcome`; the page then
    navigates to the return URL, like ClicToPay. The page asks for a test card number, expiry and name, then a 4-digit
    code (only `0000` pays; any other code or « Annuler » sends `decline: true`); those values are checked in the browser
    only and never sent: the body is exactly the boolean (P-0137, FR-025).
