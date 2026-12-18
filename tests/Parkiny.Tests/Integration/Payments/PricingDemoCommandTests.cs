using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Payments.Pricing.Demo;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 008 US5 (T043): <c>seed-pricing-demo</c>. It refuses on a bad or missing id and outside Development, leaving the
/// database unchanged, and it never runs by itself: starting the host without the argument creates no demo row.
/// The host under test runs in the "Testing" environment, so the real refusal is the real code path; the success
/// path runs on a small provider with a Development environment and a recording seeder.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PricingDemoCommandTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public PricingDemoCommandTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    /// <summary>The demo rows of one parking, or of every parking (other tests of the shared database may have seeded some).</summary>
    private async Task<int> DemoRowsAsync(Guid? parkingId = null)
    {
        await using var db = _sql.CreateBookingsDbContext();
        return await db.Bookings.CountAsync(b => b.DriverId == DemoBookings.DriverId && (parkingId == null || b.ParkingId == parkingId));
    }

    private sealed class RecordingSeeder : IDemoBookingSeeder
    {
        public List<Guid> Seeded { get; } = [];

        // 006 members: not used by the pricing command.
        public Task<IReadOnlyList<PastDemoBooking>> SeedPastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> ListPastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<int> RemovePastForDriverAsync(Guid parkingId, Guid driverId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<DemoSeedResult> SeedAsync(Guid parkingId, CancellationToken ct = default)
        {
            Seeded.Add(parkingId);
            return parkingId == Guid.Parse("00000000-0000-0000-0000-00000000dead")
                ? throw new InvalidOperationException("The parking is not published.")
                : Task.FromResult(new DemoSeedResult(2, 5));
        }
    }

    private static ServiceProvider Development(RecordingSeeder seeder) =>
        new ServiceCollection()
            .AddSingleton<IHostEnvironment>(new FakeHostEnvironment("Development"))
            .AddScoped<IDemoBookingSeeder>(_ => seeder)
            .BuildServiceProvider();

    [Fact]
    public void Only_the_exact_first_argument_asks_for_the_command()
    {
        Assert.True(PricingDemoCommand.IsRequested(["seed-pricing-demo", Guid.NewGuid().ToString()]));
        Assert.False(PricingDemoCommand.IsRequested([]));
        Assert.False(PricingDemoCommand.IsRequested(["--urls", "http://localhost"]));
        Assert.False(PricingDemoCommand.IsRequested(["SEED-PRICING-DEMO"]));
        Assert.False(PricingDemoCommand.IsRequested(["run", "seed-pricing-demo"]));
    }

    [Fact]
    public async Task Outside_Development_it_refuses_with_a_message_and_changes_nothing()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, withRates: false);
        var output = new StringWriter();
        var error = new StringWriter();
        var before = await DemoRowsAsync(parking.Id);

        var code = await PricingDemoCommand.RunAsync(_api.Services, ["seed-pricing-demo", parking.Id.ToString()], output, error);

        Assert.Equal(PricingDemoCommand.Refused, code);
        Assert.NotEqual(0, code);
        Assert.Contains("Development", error.ToString());
        Assert.Equal(string.Empty, output.ToString());
        Assert.Equal(before, await DemoRowsAsync(parking.Id));
        Assert.Equal(0, await DemoRowsAsync(parking.Id));
    }

    [Theory]
    [InlineData("seed-pricing-demo")]
    [InlineData("seed-pricing-demo;not-a-guid")]
    [InlineData("seed-pricing-demo;00000000-0000-0000-0000-000000000000")]
    [InlineData("seed-pricing-demo;11111111-1111-1111-1111-111111111111;extra")]
    public async Task A_missing_or_bad_id_is_refused_with_the_usage_and_nothing_is_seeded(string joinedArgs)
    {
        var args = joinedArgs.Split(';');
        var seeder = new RecordingSeeder();
        await using var services = Development(seeder);
        var error = new StringWriter();

        var code = await PricingDemoCommand.RunAsync(services, args, new StringWriter(), error);

        Assert.Equal(PricingDemoCommand.Failed, code);
        Assert.Contains("Usage", error.ToString());
        Assert.Empty(seeder.Seeded);
    }

    [Fact]
    public async Task A_good_id_in_Development_seeds_once_and_reports_the_counts()
    {
        var seeder = new RecordingSeeder();
        var id = Guid.NewGuid();
        await using var services = Development(seeder);
        var output = new StringWriter();

        var code = await PricingDemoCommand.RunAsync(services, ["seed-pricing-demo", id.ToString()], output, new StringWriter());

        Assert.Equal(PricingDemoCommand.Done, code);
        Assert.Equal([id], seeder.Seeded);
        Assert.Contains("2 removed, 5 created", output.ToString());
    }

    [Fact]
    public async Task A_refusal_of_the_seeder_gives_a_non_zero_exit_and_a_message()
    {
        var seeder = new RecordingSeeder();
        await using var services = Development(seeder);
        var error = new StringWriter();

        var code = await PricingDemoCommand.RunAsync(services, ["seed-pricing-demo", "00000000-0000-0000-0000-00000000dead"], new StringWriter(), error);

        Assert.Equal(PricingDemoCommand.Failed, code);
        Assert.Contains("not published", error.ToString());
        Assert.Contains("Nothing was changed", error.ToString());
    }

    [Fact]
    public async Task Starting_the_host_without_the_argument_creates_no_demo_row()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, withRates: false);
        var before = await DemoRowsAsync();

        using var client = _api.CreateUserClient(owner); // starts the host the way every test does
        await client.GetAsync("/api/payments/owner/rates");

        Assert.Equal(before, await DemoRowsAsync()); // no row added by starting the host
        Assert.Equal(0, await DemoRowsAsync(parking.Id));
    }
}
