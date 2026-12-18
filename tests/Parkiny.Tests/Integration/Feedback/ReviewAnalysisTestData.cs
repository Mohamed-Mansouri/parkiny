using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Parkiny.Api.Bff;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Unit.Feedback.Analysis;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>An Owner, their parking and its commented reviews, for the 009 tests (Now is Monday 14 December 2026).</summary>
public sealed record AnalysisScene(Guid Owner, TestParking Parking, HttpClient Client, IReadOnlyList<Parkiny.Api.Modules.Reviews.Data.Review> Reviews);

public static class ReviewAnalysisTestData
{
    public static string Url(Guid parkingId) => $"/api/feedback/owner/parkings/{parkingId}/analysis";

    /// <summary>A valid model answer for <paramref name="count"/> reviews; <paramref name="flagged"/> are 1-based positions to flag as insulting.</summary>
    public static string Answer(int count, params int[] flagged)
    {
        var node = ReviewAnswerParserTests.Valid(count);
        node["flags"] = new JsonArray(flagged.Select(n => (JsonNode)new JsonObject
        {
            ["n"] = n,
            ["code"] = "insulting",
            ["reasonFr"] = "Propos injurieux envers le gérant.",
            ["reasonEn"] = "Insulting words about the manager.",
        }).ToArray());
        return node.ToJsonString();
    }

    /// <summary>Seeds an Owner, a published parking and <paramref name="commented"/> commented reviews (newest first by index), plus <paramref name="starsOnly"/> without comment.</summary>
    public static async Task<AnalysisScene> ArrangeAsync(
        this ParkinyApiFactory api, int commented = 6, int starsOnly = 0, string? firstComment = null, ParkingStatus status = ParkingStatus.Published)
    {
        var owner = await api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await api.SeedBookingParkingAsync(owner, status, name: "Parking Secret Lac");
        var reviews = new List<Parkiny.Api.Modules.Reviews.Data.Review>();
        for (var i = 0; i < commented; i++)
        {
            var text = i == 0 && firstComment is not null ? firstComment : $"Commentaire numéro {i + 1}, service correct.";
            reviews.Add(await api.SeedReviewForParkingAsync(parking.Id, 1 + (i % 5), text, createdAt: BookingTestData.Now.AddHours(-i - 1)));
        }

        for (var i = 0; i < starsOnly; i++)
        {
            await api.SeedReviewForParkingAsync(parking.Id, 4, null, createdAt: BookingTestData.Now.AddMinutes(-i - 1));
        }

        api.Assistant.IsAvailable = true;
        api.Assistant.Fails = false;
        api.Assistant.Delay = TimeSpan.Zero;
        api.Assistant.Answer = Answer(commented);
        return new AnalysisScene(owner, parking, api.CreateUserClient(owner), reviews);
    }

    public static async Task<ReviewAnalysisStateDto> RunAsync(this HttpClient client, Guid parkingId)
    {
        var response = await client.PostAsync(Url(parkingId), null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReviewAnalysisStateDto>())!;
    }

    public static async Task<ReviewAnalysisStateDto> GetStateAsync(this HttpClient client, Guid parkingId)
    {
        var response = await client.GetAsync(Url(parkingId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReviewAnalysisStateDto>())!;
    }

    /// <summary>A client of a derived host (extra services or logging) signed in as <paramref name="userId"/>; the factory is disposed with the list.</summary>
    public static HttpClient ClientWith(this ParkinyApiFactory api, List<WebApplicationFactory<Program>> factories, Guid userId, Action<ILoggingBuilder>? logging = null)
    {
        var factory = api.WithWebHostBuilder(b =>
        {
            if (logging is not null)
            {
                b.ConfigureServices(s => s.AddLogging(logging));
            }
        });
        factories.Add(factory);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, userId.ToString());
        return client;
    }

    public static async Task<Parkiny.Api.Modules.Reviews.Data.ReviewAnalysis?> StoredAsync(this SqlServerFixture sql, Guid parkingId)
    {
        await using var db = sql.CreateFeedbackDbContext();
        return await db.ReviewAnalyses.AsNoTracking().SingleOrDefaultAsync(a => a.ParkingId == parkingId);
    }
}

/// <summary>Keeps every log message and exception text of a test host.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly List<string> messages = [];

    public IReadOnlyList<string> Messages
    {
        get
        {
            lock (messages)
            {
                return [.. messages];
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new Capture(this);

    public void Dispose()
    {
    }

    private sealed class Capture(CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (owner.messages)
            {
                owner.messages.Add(formatter(state, exception) + " " + exception);
            }
        }
    }
}
