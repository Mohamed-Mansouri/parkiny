using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Gateways;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 Setup &amp; Foundation (T003, T004, T011): M3's schema and its rules in the database, the simulator
/// gateway, and the provider choice at startup.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PaymentsFoundationTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static Payment NewPayment(Guid bookingId, PaymentState state, RefundState refund = RefundState.None, SimulatedOutcome? outcome = null)
    {
        var id = Guid.NewGuid();
        return new Payment
        {
            Id = id,
            Reference = "PK-" + id.ToString("N")[..9].ToUpperInvariant(),
            BookingId = bookingId,
            DriverId = Guid.NewGuid(),
            ParkingId = Guid.NewGuid(),
            AmountMillimes = 3500,
            Provider = "Simulator",
            GatewayOrderId = ClicToPaySimulator.OrderIdOf(id),
            State = state,
            StartedAt = DateTimeOffset.UtcNow,
            RefundState = refund,
            SimulatedOutcome = outcome,
        };
    }

    private async Task SaveAsync(params Payment[] payments)
    {
        await using var db = sql.CreatePaymentsDbContext();
        db.Payments.AddRange(payments);
        await db.SaveChangesAsync();
    }

    private async Task<T> WithGatewayAsync<T>(Func<IPaymentGateway, Task<T>> use)
    {
        using var scope = _api.Services.CreateScope();
        return await use(scope.ServiceProvider.GetRequiredService<IPaymentGateway>());
    }

    [Fact]
    public async Task A_booking_has_at_most_one_live_successful_payment()
    {
        var booking = Guid.NewGuid();
        await SaveAsync(NewPayment(booking, PaymentState.Succeeded), NewPayment(booking, PaymentState.Declined));

        // A second success can only be stored together with its refund request (P-0126 H1).
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(NewPayment(booking, PaymentState.Succeeded)));
        await SaveAsync(NewPayment(booking, PaymentState.Succeeded, RefundState.Requested));

        await using var db = sql.CreatePaymentsDbContext();
        Assert.Equal(3, await db.Payments.CountAsync(p => p.BookingId == booking));
    }

    [Fact]
    public async Task Rates_and_charges_are_kept_within_their_ranges()
    {
        await using var db = sql.CreatePaymentsDbContext();
        db.Rates.Add(new Rate { ParkingId = Guid.NewGuid(), SpaceType = SpaceType.Pmr, HourlyMillimes = RateRules.MinMillimes - 1, UpdatedAt = DateTimeOffset.UtcNow });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        db.BookingCharges.Add(new BookingCharge { BookingId = Guid.NewGuid(), SpaceType = SpaceType.Standard, HourlyMillimes = 2000, Quarters = 97, AmountMillimes = 48_500 });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        var parking = Guid.NewGuid();
        db.Rates.Add(new Rate { ParkingId = parking, SpaceType = SpaceType.Electric, HourlyMillimes = RateRules.MaxMillimes, UpdatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        Assert.Equal(SpaceType.Electric, (await db.Rates.AsNoTracking().SingleAsync(r => r.ParkingId == parking)).SpaceType);
    }

    [Fact]
    public async Task The_simulator_is_the_default_gateway_and_registers_its_own_page()
    {
        var paymentId = Guid.NewGuid();
        var order = new GatewayOrder(paymentId, 3500, new Uri("https://localhost/r"), new Uri("https://localhost/f"), "fr");

        var registration = await WithGatewayAsync(g => g.RegisterAsync(order, default));
        var provider = await WithGatewayAsync(g => Task.FromResult(g.Provider));

        Assert.Equal("Simulator", provider);
        Assert.True(registration.Ok);
        Assert.Equal("SIM-" + paymentId.ToString("N"), registration.OrderId);
        Assert.Equal("/paiement/simulateur/SIM-" + paymentId.ToString("N"), registration.FormUrl!.ToString());
    }

    [Fact]
    public async Task The_simulator_reports_what_its_page_decided()
    {
        var notYet = NewPayment(Guid.NewGuid(), PaymentState.Started);
        var paid = NewPayment(Guid.NewGuid(), PaymentState.Started, outcome: SimulatedOutcome.Paid);
        var declined = NewPayment(Guid.NewGuid(), PaymentState.Started, outcome: SimulatedOutcome.Declined);
        var refunded = NewPayment(Guid.NewGuid(), PaymentState.Succeeded, RefundState.Refunded, SimulatedOutcome.Paid);
        await SaveAsync(notYet, paid, declined, refunded);

        Assert.Equal(new GatewayStatus(GatewayOrderState.NotPaid, 3500, null), await WithGatewayAsync(g => g.GetStatusAsync(notYet.GatewayOrderId!, default)));
        Assert.Equal(new GatewayStatus(GatewayOrderState.Paid, 3500, null), await WithGatewayAsync(g => g.GetStatusAsync(paid.GatewayOrderId!, default)));
        Assert.Equal(new GatewayStatus(GatewayOrderState.Declined, 3500, null), await WithGatewayAsync(g => g.GetStatusAsync(declined.GatewayOrderId!, default)));
        Assert.Equal(new GatewayStatus(GatewayOrderState.Refunded, 3500, null), await WithGatewayAsync(g => g.GetStatusAsync(refunded.GatewayOrderId!, default)));
        Assert.Equal(
            new GatewayStatus(GatewayOrderState.Unknown, null, GatewayErrors.UnknownOrder),
            await WithGatewayAsync(g => g.GetStatusAsync("SIM-unknown", default)));
    }

    [Fact]
    public async Task Simulated_refunds_succeed_unless_told_to_fail()
    {
        Assert.Equal(new GatewayRefund(true, null), await WithGatewayAsync(g => g.RefundAsync("SIM-x", 3500, default)));

        using var failing = _api.WithWebHostBuilder(b => b.UseSetting("Payments:Simulator:FailRefunds", "true"));
        using var scope = failing.Services.CreateScope();
        var gateway = scope.ServiceProvider.GetRequiredService<IPaymentGateway>();

        Assert.Equal(new GatewayRefund(false, GatewayErrors.SimulatedRefundFailure), await gateway.RefundAsync("SIM-x", 3500, default));
    }

    [Fact]
    public void ClicToPay_without_credentials_stops_the_app_naming_the_missing_settings()
    {
        using var clicToPay = _api.WithWebHostBuilder(b => b.UseSetting("Payments:Provider", "ClicToPay"));

        var error = Assert.ThrowsAny<Exception>(() => clicToPay.Services);

        var message = error.ToString();
        Assert.Contains("Payments:ClicToPay:UserName", message);
        Assert.Contains("Payments:ClicToPay:Password", message);
    }

    [Fact]
    public void An_unknown_provider_stops_the_app()
    {
        using var unknown = _api.WithWebHostBuilder(b => b.UseSetting("Payments:Provider", "PayPal"));

        Assert.Contains("Payments:Provider 'PayPal' is unknown", Assert.ThrowsAny<Exception>(() => unknown.Services).ToString());
    }
}
