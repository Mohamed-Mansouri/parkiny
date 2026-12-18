using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Api.Modules.Reviews.Demo;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// 006 demo data: <c>seed-feedback-demo</c>. It refuses outside Development and on bad arguments, an unknown parking or
/// Driver; it creates 3 Ended, 1 NoShow and 1 Cancelled past bookings for the Driver, never twice, never a review or a
/// complaint; those bookings follow the real review rules; <c>--remove</c> deletes them and what hangs on them. The
/// host under test is "Testing", so the real refusal is the real code path; the rest runs on a small provider with a
/// Development environment over the fixture's databases. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FeedbackDemoCommandTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public FeedbackDemoCommandTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private ServiceProvider Development() =>
        new ServiceCollection()
            .AddSingleton<IHostEnvironment>(new FakeHostEnvironment("Development"))
            .AddScoped<IParkingDirectory>(_ => new ParkingDirectory(_sql.CreateBuilderDbContext()))
            .AddScoped<IDemoBookingSeeder>(sp => new DemoBookingSeeder(
                _sql.CreateBookingsDbContext(), sp.GetRequiredService<IParkingDirectory>(), sp.GetRequiredService<IHostEnvironment>(), _api.Clock))
            .AddScoped<ICoreUserService>(_ => new CoreUserService(_sql.CreateDbContext()))
            .AddScoped(_ => _sql.CreateFeedbackDbContext())
            .BuildServiceProvider();

    private async Task<(Guid Parking, Guid Driver)> ArrangeAsync() => (await ArrangeFullAsync()) is var a ? (a.Parking.Id, a.Driver.Id) : default;

    private async Task<(TestParking Parking, SeededDriver Driver)> ArrangeFullAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        return (await _api.SeedBookingParkingAsync(actors.Owner), actors.Driver);
    }

    private async Task<List<Parkiny.Api.Modules.Bookings.Data.Booking>> SamplesAsync(Guid driver)
    {
        await using var db = _sql.CreateBookingsDbContext();
        return await db.Bookings.Where(b => b.DriverId == driver).OrderBy(b => b.Plate).ToListAsync();
    }

    private static Task<int> RunAsync(IServiceProvider services, StringWriter output, StringWriter error, params string[] args) =>
        FeedbackDemoCommand.RunAsync(services, args, output, error);

    [Fact]
    public void Only_the_exact_first_argument_asks_for_the_command()
    {
        Assert.True(FeedbackDemoCommand.IsRequested(["seed-feedback-demo", "a", "b"]));
        Assert.False(FeedbackDemoCommand.IsRequested([]));
        Assert.False(FeedbackDemoCommand.IsRequested(["seed-pricing-demo"]));
        Assert.False(FeedbackDemoCommand.IsRequested(["SEED-FEEDBACK-DEMO"]));
    }

    [Fact]
    public async Task Outside_Development_it_refuses_and_changes_nothing()
    {
        var (parking, driver) = await ArrangeAsync();
        var output = new StringWriter();
        var error = new StringWriter();

        var code = await FeedbackDemoCommand.RunAsync(_api.Services, ["seed-feedback-demo", parking.ToString(), driver.ToString()], output, error);

        Assert.Equal(FeedbackDemoCommand.Refused, code);
        Assert.Contains("Development", error.ToString());
        Assert.Equal(string.Empty, output.ToString());
        Assert.Empty(await SamplesAsync(driver));
    }

    [Theory]
    [InlineData("seed-feedback-demo")]
    [InlineData("seed-feedback-demo;not-a-guid;11111111-1111-1111-1111-111111111111")]
    [InlineData("seed-feedback-demo;11111111-1111-1111-1111-111111111111")]
    [InlineData("seed-feedback-demo;11111111-1111-1111-1111-111111111111;00000000-0000-0000-0000-000000000000")]
    [InlineData("seed-feedback-demo;11111111-1111-1111-1111-111111111111;22222222-2222-2222-2222-222222222222;--other")]
    public async Task Bad_arguments_get_the_usage(string joined)
    {
        await using var services = Development();
        var error = new StringWriter();

        var code = await RunAsync(services, new StringWriter(), error, joined.Split(';'));

        Assert.Equal(FeedbackDemoCommand.Failed, code);
        Assert.Contains("Usage", error.ToString());
    }

    [Fact]
    public async Task An_unknown_parking_or_driver_is_refused_with_a_message()
    {
        var (parking, driver) = await ArrangeAsync();
        await using var services = Development();
        var error = new StringWriter();

        var noParking = await RunAsync(services, new StringWriter(), error, "seed-feedback-demo", Guid.NewGuid().ToString(), driver.ToString());
        var noDriver = await RunAsync(services, new StringWriter(), error, "seed-feedback-demo", parking.ToString(), Guid.NewGuid().ToString());

        Assert.Equal(FeedbackDemoCommand.Failed, noParking);
        Assert.Equal(FeedbackDemoCommand.Failed, noDriver);
        Assert.Contains("Parking", error.ToString());
        Assert.Contains("User", error.ToString());
        Assert.Empty(await SamplesAsync(driver));
    }

    [Fact]
    public async Task It_creates_three_ended_one_no_show_and_one_cancelled_and_a_second_run_adds_nothing()
    {
        var (parking, driver) = await ArrangeAsync();
        await using var services = Development();
        var output = new StringWriter();

        var first = await RunAsync(services, output, new StringWriter(), "seed-feedback-demo", parking.ToString(), driver.ToString());
        var ids = (await SamplesAsync(driver)).Select(b => b.Id).ToList();
        var second = await RunAsync(services, output, new StringWriter(), "seed-feedback-demo", parking.ToString(), driver.ToString());

        Assert.Equal(FeedbackDemoCommand.Done, first);
        Assert.Equal(FeedbackDemoCommand.Done, second);
        var rows = await SamplesAsync(driver);
        Assert.Equal(ids, rows.Select(b => b.Id).ToList()); // same five, none duplicated
        Assert.Equal(5, rows.Count);
        Assert.All(rows, b => Assert.StartsWith("AVIS-", b.Plate));
        var now = BookingTestData.Now.UtcDateTime;
        var statuses = rows.Select(b => BookingRules.StatusAt(b.Status, b.StartUtc, b.EndUtc, now)).ToList();
        Assert.Equal(3, statuses.Count(s => s == BookingStatus.Ended));
        Assert.Single(statuses, BookingStatus.NoShow);
        Assert.Single(statuses, BookingStatus.Cancelled);
        Assert.Contains("5 created, 0 already there", output.ToString());
        Assert.Contains("0 created, 5 already there", output.ToString());
        foreach (var id in ids)
        {
            Assert.Contains(id.ToString(), output.ToString());
        }

        await using var feedback = _sql.CreateFeedbackDbContext();
        Assert.Equal(0, await feedback.Reviews.CountAsync() + await feedback.Complaints.CountAsync()); // never creates one
    }

    [Fact]
    public async Task The_sample_bookings_follow_the_real_review_rules()
    {
        var (parking, driver) = await ArrangeAsync();
        await using var services = Development();
        await RunAsync(services, new StringWriter(), new StringWriter(), "seed-feedback-demo", parking.ToString(), driver.ToString());
        var rows = await SamplesAsync(driver);
        var now = BookingTestData.Now.UtcDateTime;
        using var client = _api.CreateUserClient(driver);

        foreach (var b in rows)
        {
            var response = await client.PostAsJsonAsync($"/api/feedback/driver/bookings/{b.Id}/review", new ReviewRequest(5, "Très bien"));
            var expected = BookingRules.StatusAt(b.Status, b.StartUtc, b.EndUtc, now) == BookingStatus.Ended ? HttpStatusCode.Created : HttpStatusCode.Conflict;
            Assert.Equal(expected, response.StatusCode);
        }
    }

    [Fact]
    public async Task Remove_deletes_the_samples_and_what_hangs_on_them_and_keeps_real_bookings()
    {
        var (testParking, seededDriver) = await ArrangeFullAsync();
        var (parking, driver) = (testParking.Id, seededDriver.Id);
        await using var services = Development();
        await RunAsync(services, new StringWriter(), new StringWriter(), "seed-feedback-demo", parking.ToString(), driver.ToString());
        var sample = (await SamplesAsync(driver)).First(b => b.Status == BookingState.CheckedIn);
        var review = await _api.SeedReviewAsync(sample);
        await _api.SeedComplaintAsync(sample);
        var start = BookingTestData.Now.UtcDateTime.AddDays(-9);
        var real = await _api.SeedBookingAsync(testParking, testParking.Spaces[0], seededDriver, start, start.AddHours(2), BookingState.CheckedIn);
        var output = new StringWriter();

        var code = await RunAsync(services, output, new StringWriter(), "seed-feedback-demo", parking.ToString(), driver.ToString(), "--remove");

        Assert.Equal(FeedbackDemoCommand.Done, code);
        Assert.Contains("5 removed", output.ToString());
        var left = await SamplesAsync(driver);
        Assert.Equal([real.Id], left.Select(b => b.Id));
        await using var feedback = _sql.CreateFeedbackDbContext();
        Assert.Equal(0, await feedback.Reviews.CountAsync(r => r.Id == review.Id));
        Assert.Equal(0, await feedback.Complaints.CountAsync());
        Assert.Equal(0, await feedback.ComplaintMessages.CountAsync());
    }
}
