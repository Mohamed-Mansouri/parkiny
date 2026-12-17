using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Payments;
using Parkiny.Api.Modules.Payments.Gateways;

namespace Parkiny.Tests.Unit.Payments;

/// <summary>
/// The real gateway against a fake HTTP handler (005 T029; contracts/gateway.md "ClicToPayGateway"): what is
/// sent (URL, form fields, amount in millimes, currency 788), how each answer is read, and that a network
/// error, a timeout, an HTTP error or unreadable JSON become <c>gateway_unavailable</c> and never an exception.
/// </summary>
public sealed class ClicToPayGatewayTests
{
    private const string UserName = "merchant-user";
    private const string Password = "merchant-s3cret";

    private static readonly Guid PaymentId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private sealed class Handler(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(Uri? Url, Dictionary<string, string> Form)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri, body.Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split('=', 2))
                .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p.ElementAtOrDefault(1) ?? "").Replace('+', ' '))));
            return answer(request, body);
        }
    }

    private sealed class ListLogger : ILogger<ClicToPayGateway>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception) + " " + exception);
    }

    private static (ClicToPayGateway Gateway, Handler Handler, ListLogger Log) Create(Func<HttpRequestMessage, string, HttpResponseMessage> answer)
    {
        var handler = new Handler(answer);
        var log = new ListLogger();
        var options = Options.Create(new PaymentsOptions { ClicToPay = { UserName = UserName, Password = Password } });
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.clictopay.com/payment/rest/") };
        return (new ClicToPayGateway(http, options, log), handler, log);
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static GatewayOrder Order(string language = "fr") => new(
        PaymentId, 4000, new Uri("https://parkiny.test/api/payments/return?paymentId=" + PaymentId), new Uri("https://parkiny.test/fail"), language);

    [Fact]
    public async Task Register_sends_the_amount_in_millimes_currency_788_and_both_urls()
    {
        var (gateway, handler, _) = Create((_, _) => Json("""{"orderId":"abc-123","formUrl":"https://test.clictopay.com/payment/merchants/x/payment_fr.html?mdOrder=abc-123"}"""));

        var result = await gateway.RegisterAsync(Order("en"), CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal("abc-123", result.OrderId);
        Assert.Equal("https://test.clictopay.com/payment/merchants/x/payment_fr.html?mdOrder=abc-123", result.FormUrl!.ToString());
        var (url, form) = Assert.Single(handler.Requests);
        Assert.Equal("https://test.clictopay.com/payment/rest/register.do", url!.ToString());
        Assert.Equal("4000", form["amount"]);
        Assert.Equal("788", form["currency"]);
        Assert.Equal(PaymentId.ToString("N"), form["orderNumber"]);
        Assert.Equal("en", form["language"]);
        Assert.Equal(Order().ReturnUrl.ToString(), form["returnUrl"]);
        Assert.Equal("https://parkiny.test/fail", form["failUrl"]);
        Assert.Equal((UserName, Password), (form["userName"], form["password"]));
    }

    [Theory]
    [InlineData("""{"errorCode":"1","errorMessage":"Order already registered"}""", "clictopay_1")]
    [InlineData("""{"errorCode":5,"errorMessage":"Access denied"}""", "clictopay_5")]
    [InlineData("""{"errorCode":"0"}""", GatewayErrors.Unavailable)] // success without an order id or page: unusable
    public async Task Register_error_answers_keep_the_gateways_code_never_its_message(string json, string expected)
    {
        var (gateway, _, _) = Create((_, _) => Json(json));

        var result = await gateway.RegisterAsync(Order(), CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(expected, result.ErrorCode);
        Assert.Null(result.OrderId);
    }

    [Theory]
    [InlineData(0, GatewayOrderState.NotPaid)]
    [InlineData(1, GatewayOrderState.NotPaid)]
    [InlineData(2, GatewayOrderState.Paid)]
    [InlineData(3, GatewayOrderState.Declined)]
    [InlineData(4, GatewayOrderState.Refunded)]
    [InlineData(6, GatewayOrderState.Declined)]
    [InlineData(5, GatewayOrderState.Unknown)]
    public async Task Status_follows_the_documented_order_status_values_and_reads_the_amount(int orderStatus, GatewayOrderState expected)
    {
        var (gateway, handler, _) = Create((_, _) => Json($$"""{"errorCode":"0","orderStatus":{{orderStatus}},"amount":4000}"""));

        var status = await gateway.GetStatusAsync("abc-123", CancellationToken.None);

        Assert.Equal((expected, 4000), (status.State, status.AmountMillimes));
        var (url, form) = Assert.Single(handler.Requests);
        Assert.EndsWith("getOrderStatusExtended.do", url!.ToString());
        Assert.Equal("abc-123", form["orderId"]);
    }

    [Fact]
    public async Task Status_with_an_error_code_is_unknown_with_that_code()
    {
        var (gateway, _, _) = Create((_, _) => Json("""{"errorCode":"6","errorMessage":"Unknown order"}"""));

        var status = await gateway.GetStatusAsync("nope", CancellationToken.None);

        Assert.Equal((GatewayOrderState.Unknown, "clictopay_6"), (status.State, status.ErrorCode));
    }

    [Fact]
    public async Task Refund_sends_the_order_and_amount_and_reads_ok_and_errors()
    {
        var (gateway, handler, _) = Create((_, _) => Json("""{"errorCode":"0"}"""));
        var ok = await gateway.RefundAsync("abc-123", 4000, CancellationToken.None);
        Assert.True(ok.Ok);
        var (url, form) = Assert.Single(handler.Requests);
        Assert.EndsWith("refund.do", url!.ToString());
        Assert.Equal(("abc-123", "4000"), (form["orderId"], form["amount"]));

        var (failing, _, _) = Create((_, _) => Json("""{"errorCode":"7","errorMessage":"Refund not allowed"}"""));
        var refused = await failing.RefundAsync("abc-123", 4000, CancellationToken.None);
        Assert.Equal((false, "clictopay_7"), (refused.Ok, refused.ErrorCode));
    }

    [Fact]
    public async Task An_http_error_malformed_json_or_a_non_object_is_gateway_unavailable_for_every_call()
    {
        foreach (var answer in new Func<HttpRequestMessage, string, HttpResponseMessage>[]
                 {
                     (_, _) => Json("""{"error":"boom"}""", HttpStatusCode.InternalServerError),
                     (_, _) => Json("<html>not json</html>"),
                     (_, _) => Json("[1,2,3]"),
                 })
        {
            var (gateway, _, _) = Create(answer);

            Assert.Equal(GatewayErrors.Unavailable, (await gateway.RegisterAsync(Order(), CancellationToken.None)).ErrorCode);
            var status = await gateway.GetStatusAsync("abc", CancellationToken.None);
            Assert.Equal((GatewayOrderState.Unknown, GatewayErrors.Unavailable), (status.State, status.ErrorCode));
            Assert.Equal(GatewayErrors.Unavailable, (await gateway.RefundAsync("abc", 4000, CancellationToken.None)).ErrorCode);
        }
    }

    [Fact]
    public async Task A_timeout_or_a_network_error_is_gateway_unavailable_not_an_exception()
    {
        var (timeout, _, _) = Create((_, _) => throw new TaskCanceledException("timed out"));
        var (network, _, _) = Create((_, _) => throw new HttpRequestException("no route"));

        Assert.Equal(GatewayErrors.Unavailable, (await timeout.RegisterAsync(Order(), CancellationToken.None)).ErrorCode);
        Assert.Equal(GatewayErrors.Unavailable, (await network.RegisterAsync(Order(), CancellationToken.None)).ErrorCode);
        Assert.Equal(GatewayErrors.Unavailable, (await network.RefundAsync("abc", 4000, CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task The_merchant_credentials_are_never_logged()
    {
        var (gateway, _, log) = Create((_, _) => Json("""{"errorCode":"1","errorMessage":"nope"}"""));
        var (broken, _, brokenLog) = Create((_, _) => throw new HttpRequestException("failed for " + UserName));

        await gateway.RegisterAsync(Order(), CancellationToken.None);
        await gateway.GetStatusAsync("abc", CancellationToken.None);
        await gateway.RefundAsync("abc", 4000, CancellationToken.None);
        await broken.RegisterAsync(Order(), CancellationToken.None);

        Assert.NotEmpty(log.Lines);
        Assert.DoesNotContain(log.Lines.Concat(brokenLog.Lines), l => l.Contains(Password) || l.Contains(UserName));
    }
}
