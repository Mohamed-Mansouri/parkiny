using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Parkiny.Api.Bff;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 008 US1 (T023, T024): the four calls of contracts/api.md on the AI path with the scripted <see cref="FakeAssistant"/>.
/// The parking has 6 standard spaces in service, 2 PMR and 1 electric; Standard and PMR have a rate of 2.000 TND, the
/// electric type has none; 12 confirmed bookings in the last 30 days (clock fixed on <see cref="Now"/>).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PriceSuggestionEndpointsTests : IAsyncDisposable
{
    private readonly ParkinyApiFactory _api;
    private readonly List<WebApplicationFactory<Program>> _extra = [];

    public PriceSuggestionEndpointsTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var f in _extra)
        {
            await f.DisposeAsync();
        }

        await _api.DisposeAsync();
    }

    private static string Url(Guid parkingId) => $"/api/payments/owner/parkings/{parkingId}/price-suggestions";

    private static string DecisionUrl(Guid id, string action) => $"/api/payments/owner/price-suggestions/{id}/{action}";

    private static string AnswerJson(string standard = "2.200", string pmr = "1.800") =>
        $$"""
        {"suggestions": [
          {"type": "standard", "rateTnd": {{standard}}, "reasonFr": "Forte occupation, on peut monter.", "reasonEn": "High occupancy, the rate can go up.", "confidence": "high"},
          {"type": "pmr", "rateTnd": {{pmr}}, "reasonFr": "Peu utilisé.", "reasonEn": "Little used.", "confidence": "low"}]}
        """;

    private sealed record Arranged(Guid Owner, TestParking Parking, HttpClient Client);

    private async Task<Arranged> ArrangeAsync(int bookings = 12, bool withRates = true, ParkingStatus status = ParkingStatus.Published)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, status, name: "Parking Secret Lac", withRates: false);
        if (withRates)
        {
            await _api.SetRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 2000));
        }

        if (bookings > 0)
        {
            var driver = await _api.SeedDriverAsync(displayName: "Samia Ben Salah", plates: "123TU4567");
            await _api.SeedPastBookingsAsync(parking, driver, "A01", Utc(-1, 10), bookings);
        }

        _api.Assistant.Answer = AnswerJson();
        _api.Assistant.IsAvailable = true;
        return new Arranged(owner, parking, _api.CreateUserClient(owner));
    }

    private static async Task<PriceSuggestionRunDto> RunAsync(HttpClient client, Guid parkingId)
    {
        var response = await client.PostAsync(Url(parkingId), null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PriceSuggestionRunDto>())!;
    }

    private async Task<Dictionary<SpaceType, int>> RatesAsync(Guid parkingId)
    {
        await using var db = _api.Sql.CreatePaymentsDbContext();
        return await db.Rates.Where(r => r.ParkingId == parkingId).ToDictionaryAsync(r => r.SpaceType, r => r.HourlyMillimes);
    }

    private async Task SetRateAsync(Guid parkingId, SpaceType type, int? millimes)
    {
        await using var db = _api.Sql.CreatePaymentsDbContext();
        await db.Rates.Where(r => r.ParkingId == parkingId && r.SpaceType == type).ExecuteDeleteAsync();
        if (millimes is { } value)
        {
            db.Rates.Add(new Rate { ParkingId = parkingId, SpaceType = type, HourlyMillimes = value, UpdatedAt = Now, UpdatedBy = Guid.NewGuid() });
            await db.SaveChangesAsync();
        }
    }

    private HttpClient ClientWith(Guid userId, Action<IServiceCollection>? services = null, Action<ILoggingBuilder>? logging = null)
    {
        var factory = _api.WithWebHostBuilder(b =>
        {
            if (services is not null)
            {
                b.ConfigureTestServices(services);
            }

            if (logging is not null)
            {
                b.ConfigureServices(s => s.AddLogging(logging));
            }
        });
        _extra.Add(factory);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, userId.ToString());
        return client;
    }

    [Fact]
    public async Task A_run_gives_an_ai_row_per_type_with_a_rate_and_changes_no_rate()
    {
        var a = await ArrangeAsync();

        var run = await RunAsync(a.Client, a.Parking.Id);

        Assert.Null(run.AiNote);
        Assert.False(run.InsufficientData);
        Assert.Equal([SpaceType.Electric], run.WithoutRate);
        Assert.Equal([SpaceType.Standard, SpaceType.Pmr], run.Suggestions.Select(s => s.SpaceType));
        var standard = run.Suggestions[0];
        Assert.Equal((PriceSource.Ai, PriceConfidence.High, 2000, 2200, PriceLimit.None), (standard.Source, standard.Confidence, standard.OldMillimes, standard.SuggestedMillimes, standard.Limited));
        Assert.Equal("High occupancy, the rate can go up.", standard.ReasonEn);
        Assert.All(run.Suggestions, s => Assert.Equal(PriceDecision.None, s.Decision));
        Assert.Equal(1, _api.Assistant.Calls);
        Assert.Equal(2000, (await RatesAsync(a.Parking.Id))[SpaceType.Standard]);
        Assert.Equal(2000, (await RatesAsync(a.Parking.Id))[SpaceType.Pmr]);

        var page = (await a.Client.GetFromJsonAsync<PriceSuggestionsDto>(Url(a.Parking.Id)))!;
        Assert.Equal("Parking Secret Lac", page.ParkingName);
        Assert.True(page.CanSuggest);
        Assert.Equal(2, page.Pending.Count);
        Assert.Empty(page.History);
    }

    [Fact]
    public async Task The_model_receives_only_the_numbers()
    {
        var a = await ArrangeAsync();

        await RunAsync(a.Client, a.Parking.Id);

        var prompt = _api.Assistant.LastPrompt!;
        Assert.Contains("\"bookings\": 12", prompt);
        Assert.Contains("\"type\": \"standard\", \"spaces\": 6, \"currentRateTnd\": 2.000", prompt);
        foreach (var forbidden in new[] { "Parking Secret", "Rue du Lac", "123TU4567", "Samia", "example.com", a.Parking.Id.ToString(), a.Owner.ToString() })
        {
            Assert.DoesNotContain(forbidden, prompt);
        }
    }

    [Fact]
    public async Task An_answer_beyond_30_percent_is_stored_clamped_and_marked()
    {
        var a = await ArrangeAsync();
        _api.Assistant.Answer = AnswerJson(standard: "3.000", pmr: "1.800");

        var run = await RunAsync(a.Client, a.Parking.Id);

        Assert.Equal((2600, PriceLimit.Percent), (run.Suggestions[0].SuggestedMillimes, run.Suggestions[0].Limited));
        await using var db = _api.Sql.CreatePaymentsDbContext();
        var stored = await db.PriceSuggestions.SingleAsync(s => s.ParkingId == a.Parking.Id && s.SpaceType == SpaceType.Standard);
        Assert.Equal((2600, PriceLimit.Percent), (stored.SuggestedMillimes, stored.Limited));
    }

    [Fact]
    public async Task Apply_changes_the_rate_through_the_rate_service_and_keeps_the_other_types_and_booked_prices()
    {
        var a = await ArrangeAsync();
        var charge = new Parkiny.Api.Modules.Payments.Data.BookingCharge
        {
            BookingId = Guid.NewGuid(), DriverId = Guid.NewGuid(), ParkingId = a.Parking.Id, SpaceType = SpaceType.Standard,
            HourlyMillimes = 2000, Quarters = 4, AmountMillimes = 2000, CreatedAt = Now,
        };
        await using (var seed = _api.Sql.CreatePaymentsDbContext())
        {
            seed.BookingCharges.Add(charge);
            await seed.SaveChangesAsync();
        }

        var run = await RunAsync(a.Client, a.Parking.Id);
        _api.Clock.Advance(TimeSpan.FromMinutes(5));
        var response = await a.Client.PostAsync(DecisionUrl(run.Suggestions[0].Id, "apply"), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var decided = (await response.Content.ReadFromJsonAsync<PriceSuggestionDto>())!;
        Assert.Equal(PriceDecision.Applied, decided.Decision);
        Assert.NotNull(decided.DecidedAt);
        await using var db = _api.Sql.CreatePaymentsDbContext();
        var standard = await db.Rates.SingleAsync(r => r.ParkingId == a.Parking.Id && r.SpaceType == SpaceType.Standard);
        Assert.Equal((2200, a.Owner, Now.AddMinutes(5)), (standard.HourlyMillimes, standard.UpdatedBy, standard.UpdatedAt));
        var pmr = await db.Rates.SingleAsync(r => r.ParkingId == a.Parking.Id && r.SpaceType == SpaceType.Pmr);
        Assert.Equal(2000, pmr.HourlyMillimes);
        Assert.Equal(2000, (await db.BookingCharges.SingleAsync(c => c.BookingId == charge.BookingId)).AmountMillimes);
        var page = (await a.Client.GetFromJsonAsync<PriceSuggestionsDto>(Url(a.Parking.Id)))!;
        Assert.Single(page.Pending);
        Assert.Equal(PriceDecision.Applied, Assert.Single(page.History).Decision);
    }

    [Fact]
    public async Task Ignore_records_the_decision_and_changes_no_rate()
    {
        var a = await ArrangeAsync();
        var run = await RunAsync(a.Client, a.Parking.Id);

        var response = await a.Client.PostAsync(DecisionUrl(run.Suggestions[1].Id, "ignore"), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PriceDecision.Ignored, (await response.Content.ReadFromJsonAsync<PriceSuggestionDto>())!.Decision);
        Assert.Equal(2000, (await RatesAsync(a.Parking.Id))[SpaceType.Pmr]);
    }

    [Fact]
    public async Task Apply_after_a_hand_edit_or_a_removed_rate_is_rate_changed_and_nothing_is_written()
    {
        var a = await ArrangeAsync();
        var run = await RunAsync(a.Client, a.Parking.Id);
        await SetRateAsync(a.Parking.Id, SpaceType.Standard, 2500); // edited by hand
        await SetRateAsync(a.Parking.Id, SpaceType.Pmr, null); // removed

        foreach (var row in run.Suggestions)
        {
            await AssertProblemAsync(await a.Client.PostAsync(DecisionUrl(row.Id, "apply"), null), HttpStatusCode.Conflict, PaymentProblemTypes.RateChanged);
        }

        var rates = await RatesAsync(a.Parking.Id);
        Assert.Equal(2500, rates[SpaceType.Standard]);
        Assert.False(rates.ContainsKey(SpaceType.Pmr));
        var page = (await a.Client.GetFromJsonAsync<PriceSuggestionsDto>(Url(a.Parking.Id)))!;
        Assert.All(page.Pending, p => Assert.Equal(PriceDecision.None, p.Decision));
    }

    [Fact]
    public async Task A_second_apply_or_ignore_is_already_decided()
    {
        var a = await ArrangeAsync();
        var run = await RunAsync(a.Client, a.Parking.Id);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PostAsync(DecisionUrl(run.Suggestions[0].Id, "apply"), null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PostAsync(DecisionUrl(run.Suggestions[1].Id, "ignore"), null)).StatusCode);

        foreach (var (row, action) in new[] { (run.Suggestions[0], "apply"), (run.Suggestions[0], "ignore"), (run.Suggestions[1], "apply"), (run.Suggestions[1], "ignore") })
        {
            await AssertProblemAsync(await a.Client.PostAsync(DecisionUrl(row.Id, action), null), HttpStatusCode.Conflict, PaymentProblemTypes.AlreadyDecided);
        }
    }

    [Fact]
    public async Task A_suggestion_equal_to_the_current_rate_is_unchanged()
    {
        var a = await ArrangeAsync();
        _api.Assistant.Answer = AnswerJson(standard: "2.000");
        var run = await RunAsync(a.Client, a.Parking.Id);

        await AssertProblemAsync(
            await a.Client.PostAsync(DecisionUrl(run.Suggestions[0].Id, "apply"), null), HttpStatusCode.UnprocessableEntity, PaymentProblemTypes.Unchanged);
        Assert.Equal(PriceDecision.None, (await a.Client.GetFromJsonAsync<PriceSuggestionsDto>(Url(a.Parking.Id)))!.Pending[0].Decision);
    }

    [Fact]
    public async Task A_parking_without_any_rate_is_no_rate_and_nothing_is_stored()
    {
        var a = await ArrangeAsync(withRates: false);

        await AssertProblemAsync(await a.Client.PostAsync(Url(a.Parking.Id), null), HttpStatusCode.UnprocessableEntity, PaymentProblemTypes.NoRate);

        Assert.Equal(0, _api.Assistant.Calls);
        await using var db = _api.Sql.CreatePaymentsDbContext();
        Assert.False(await db.PriceSuggestions.AnyAsync(s => s.ParkingId == a.Parking.Id));
        var page = (await a.Client.GetFromJsonAsync<PriceSuggestionsDto>(Url(a.Parking.Id)))!;
        Assert.False(page.CanSuggest);
    }

    [Fact]
    public async Task A_second_concurrent_ai_run_of_the_same_owner_is_pricing_running()
    {
        var a = await ArrangeAsync();
        _api.Assistant.Delay = TimeSpan.FromSeconds(2);
        var first = a.Client.PostAsync(Url(a.Parking.Id), null);
        for (var i = 0; i < 100 && _api.Assistant.Calls == 0; i++)
        {
            await Task.Delay(50);
        }

        Assert.Equal(1, _api.Assistant.Calls);
        await AssertProblemAsync(await a.Client.PostAsync(Url(a.Parking.Id), null), HttpStatusCode.Conflict, PaymentProblemTypes.PricingRunning);

        Assert.Equal(HttpStatusCode.OK, (await first).StatusCode);
        Assert.Equal(1, _api.Assistant.Calls); // the refused run never reached the runner
    }

    [Fact]
    public async Task A_new_run_replaces_the_undecided_rows_and_keeps_the_decided_ones()
    {
        var a = await ArrangeAsync();
        var first = await RunAsync(a.Client, a.Parking.Id);
        await a.Client.PostAsync(DecisionUrl(first.Suggestions[1].Id, "ignore"), null);

        var second = await RunAsync(a.Client, a.Parking.Id);

        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rows = await db.PriceSuggestions.Where(s => s.ParkingId == a.Parking.Id).ToListAsync();
        Assert.Equal(3, rows.Count); // 2 new undecided + the ignored one
        Assert.DoesNotContain(rows, r => r.Id == first.Suggestions[0].Id); // the undecided row of the first run is gone
        Assert.Contains(rows, r => r.Id == first.Suggestions[1].Id && r.Decision == PriceDecision.Ignored);
        Assert.Equal(second.Suggestions.Select(s => s.Id).Order(), rows.Where(r => r.Decision == PriceDecision.None).Select(r => r.Id).Order());
    }

    private sealed class ThrowingStatistics : IBookingStatistics
    {
        public Task<BookingStatisticsResult> GetAsync(Guid parkingId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
            throw new InvalidOperationException("M2 is down.");
    }

    [Fact]
    public async Task A_statistics_failure_is_stats_unavailable_and_stores_nothing()
    {
        var a = await ArrangeAsync();
        var client = ClientWith(a.Owner, s => { s.RemoveAll<IBookingStatistics>(); s.AddScoped<IBookingStatistics, ThrowingStatistics>(); });

        await AssertProblemAsync(await client.PostAsync(Url(a.Parking.Id), null), HttpStatusCode.ServiceUnavailable, PaymentProblemTypes.StatsUnavailable);

        Assert.Equal(0, _api.Assistant.Calls);
        await using var db = _api.Sql.CreatePaymentsDbContext();
        Assert.False(await db.PriceSuggestions.AnyAsync(s => s.ParkingId == a.Parking.Id));
    }

    private sealed class CaptureProvider : ILoggerProvider
    {
        public List<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this);

        public void Dispose()
        {
        }

        private sealed class CaptureLogger(CaptureProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (owner.Lines)
                {
                    owner.Lines.Add(formatter(state, exception) + " " + exception);
                }
            }
        }
    }

    [Fact]
    public async Task Nothing_of_the_prompt_the_numbers_or_the_answer_is_logged_and_the_rows_hold_only_validated_fields()
    {
        var a = await ArrangeAsync();
        var capture = new CaptureProvider();
        var client = ClientWith(a.Owner, logging: l => l.AddProvider(capture).SetMinimumLevel(LogLevel.Trace));
        _api.Assistant.Answer = AnswerJson() + "\n"; // the raw answer, with its exact text

        var run = await RunAsync(client, a.Parking.Id);

        string[] lines;
        lock (capture.Lines)
        {
            lines = capture.Lines.ToArray();
        }

        Assert.NotEmpty(lines);
        foreach (var line in lines)
        {
            foreach (var secret in new[] { "windowDays", "occupancyByHourPercent", "currentRateTnd", "Forte occupation", "High occupancy", "rateTnd", "Numbers:" })
            {
                Assert.DoesNotContain(secret, line);
            }
        }

        await using var db = _api.Sql.CreatePaymentsDbContext();
        var rows = await db.PriceSuggestions.Where(s => s.ParkingId == a.Parking.Id).ToListAsync();
        Assert.All(rows, r =>
        {
            Assert.Equal(PriceSource.Ai, r.Source);
            Assert.Null(r.AiNote);
            Assert.Null(r.ReasonCode);
            Assert.InRange(r.ReasonFr!.Length, 1, PricingRules.MaxReasonLength);
            Assert.DoesNotContain("{", r.ReasonFr + r.ReasonEn); // no JSON fragment of the raw answer
        });
        Assert.Equal(2, run.Suggestions.Count);
    }

    // ---- T024: ownership and access -------------------------------------------------------------------------------

    [Fact]
    public async Task Another_owner_gets_404_for_the_parking_and_for_a_suggestion_id()
    {
        var a = await ArrangeAsync();
        var run = await RunAsync(a.Client, a.Parking.Id);
        var other = _api.CreateUserClient(await _api.SeedOwnerAsync());

        await AssertProblemAsync(await other.GetAsync(Url(a.Parking.Id)), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.PostAsync(Url(a.Parking.Id), null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.PostAsync(DecisionUrl(run.Suggestions[0].Id, "apply"), null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.PostAsync(DecisionUrl(run.Suggestions[0].Id, "ignore"), null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        Assert.Equal(2000, (await RatesAsync(a.Parking.Id))[SpaceType.Standard]);
        Assert.Equal(1, _api.Assistant.Calls);
    }

    [Fact]
    public async Task An_archived_parking_is_404()
    {
        var a = await ArrangeAsync(status: ParkingStatus.Archived);

        await AssertProblemAsync(await a.Client.GetAsync(Url(a.Parking.Id)), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await a.Client.PostAsync(Url(a.Parking.Id), null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
    }

    [Fact]
    public async Task Anonymous_a_driver_and_a_suspended_owner_are_refused_on_all_four_calls()
    {
        var a = await ArrangeAsync();
        var run = await RunAsync(a.Client, a.Parking.Id);
        var driver = _api.CreateUserClient((await _api.SeedDriverAsync()).Id);
        var suspendedOwner = await _api.SeedUserAsync([Role.ParkingOwner], UserStatus.Suspended);
        var suspended = _api.CreateUserClient(suspendedOwner);
        var anonymous = _api.CreateAnonymousClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url(a.Parking.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(Url(a.Parking.Id), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(DecisionUrl(run.Suggestions[0].Id, "apply"), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(DecisionUrl(run.Suggestions[0].Id, "ignore"), null)).StatusCode);

        foreach (var (client, status, type) in new[]
        {
            (driver, HttpStatusCode.Forbidden, ProblemTypes.Forbidden),
            (suspended, HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended),
        })
        {
            await AssertProblemAsync(await client.GetAsync(Url(a.Parking.Id)), status, type);
            await AssertProblemAsync(await client.PostAsync(Url(a.Parking.Id), null), status, type);
            await AssertProblemAsync(await client.PostAsync(DecisionUrl(run.Suggestions[0].Id, "apply"), null), status, type);
            await AssertProblemAsync(await client.PostAsync(DecisionUrl(run.Suggestions[0].Id, "ignore"), null), status, type);
        }

        Assert.Equal(1, _api.Assistant.Calls);
    }

    [Fact]
    public async Task A_post_without_the_csrf_header_is_403()
    {
        var a = await ArrangeAsync();
        var run = await RunAsync(a.Client, a.Parking.Id);
        var noCsrf = _api.CreateUserClient(a.Owner, csrf: false);

        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.PostAsync(Url(a.Parking.Id), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.PostAsync(DecisionUrl(run.Suggestions[0].Id, "apply"), null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.PostAsync(DecisionUrl(run.Suggestions[0].Id, "ignore"), null)).StatusCode);
        Assert.Equal(2000, (await RatesAsync(a.Parking.Id))[SpaceType.Standard]);
    }

    [Fact]
    public async Task The_sixth_run_of_the_same_owner_inside_a_minute_is_429()
    {
        var a = await ArrangeAsync(bookings: 0); // no AI path: nothing reaches the runner
        for (var i = 0; i < PaymentsModuleLimit; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await a.Client.PostAsync(Url(a.Parking.Id), null)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await a.Client.PostAsync(Url(a.Parking.Id), null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.GetAsync(Url(a.Parking.Id))).StatusCode); // reading is not limited
        Assert.Equal(0, _api.Assistant.Calls);
    }

    private const int PaymentsModuleLimit = Parkiny.Api.Modules.Payments.PaymentsModule.SuggestPermitsPerMinute;

    private static Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type) =>
        BookingTestData.AssertProblemAsync(response, status, type);
}
