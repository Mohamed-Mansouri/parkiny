using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Reviews.Data;

namespace Parkiny.Tests.Integration;

/// <summary>
/// One SQL Server database for the whole test run (research.md R11): <c>ConnectionStrings:ParkinyTests</c>
/// from the test project's <c>appsettings.json</c> (local SQL Server Express, <c>.\SQLEXPRESS</c>).
/// Migrations run once.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string ConnectionStringName = "ParkinyTests";

    public string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var configured = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build()
            .GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new InvalidOperationException(
                $"Connection string 'ConnectionStrings:{ConnectionStringName}' is missing in tests/Parkiny.Tests/appsettings.json.");
        }

        ConnectionString = configured;

        await using (var db = CreateDbContext())
        {
            await db.Database.MigrateAsync();
        }

        // M1 Parking Builder: schema `builder`, its own migrations (002 research.md B1, B16).
        await using (var builderDb = CreateBuilderDbContext())
        {
            await builderDb.Database.MigrateAsync();
        }

        // M2 Réservations: schema `bookings`, its own migrations (004 T011, T019).
        await using (var bookingsDb = CreateBookingsDbContext())
        {
            await bookingsDb.Database.MigrateAsync();
        }

        // M3 Paiement & Tarification: schema `payments`, its own migrations (005 T003, T012).
        await using (var paymentsDb = CreatePaymentsDbContext())
        {
            await paymentsDb.Database.MigrateAsync();
        }

        // M4 Avis & Réclamations: schema `feedback`, its own migrations (006 T003, T004).
        await using (var feedbackDb = CreateFeedbackDbContext())
        {
            await feedbackDb.Database.MigrateAsync();
        }

        await ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// Command timeout of the fixture's own contexts (migrations, <see cref="ResetAsync"/>, the seed and check helpers
    /// of the tests). SqlClient's default is 30 s, which a busy shared database goes past (P-0157, P-0159). The
    /// app under test keeps its own connection string and timeout.
    /// </summary>
    public const int CommandTimeoutSeconds = 180;

    public CoreDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CoreDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.CommandTimeout(CommandTimeoutSeconds).MigrationsHistoryTable("__EFMigrationsHistory", CoreDbContext.Schema))
            .Options);

    public ParkingBuilderDbContext CreateBuilderDbContext() =>
        new(new DbContextOptionsBuilder<ParkingBuilderDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.CommandTimeout(CommandTimeoutSeconds).MigrationsHistoryTable("__EFMigrationsHistory", ParkingBuilderDbContext.Schema))
            .Options);

    public BookingsDbContext CreateBookingsDbContext() =>
        new(new DbContextOptionsBuilder<BookingsDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.CommandTimeout(CommandTimeoutSeconds).MigrationsHistoryTable("__EFMigrationsHistory", BookingsDbContext.Schema))
            .Options);

    public PaymentsDbContext CreatePaymentsDbContext() =>
        new(new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.CommandTimeout(CommandTimeoutSeconds).MigrationsHistoryTable("__EFMigrationsHistory", PaymentsDbContext.Schema))
            .Options);

    public FeedbackDbContext CreateFeedbackDbContext() =>
        new(new DbContextOptionsBuilder<FeedbackDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.CommandTimeout(CommandTimeoutSeconds).MigrationsHistoryTable("__EFMigrationsHistory", FeedbackDbContext.Schema))
            .Options);

    /// <summary>Empties the feedback, payments, bookings, builder and core tables.</summary>
    public async Task ResetAsync()
    {
        // The deletes are idempotent, so a timeout or a deadlock victim on a loaded SQL Server Express is retried (P-0182).
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ResetOnceAsync();
                return;
            }
            catch (Microsoft.Data.SqlClient.SqlException ex) when (attempt < 3 && (ex.Number is -2 or 1205 || ex.InnerException is TimeoutException))
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
            }
        }
    }

    private async Task ResetOnceAsync()
    {
        await using var db = CreateDbContext();
        // M4 first: it points at bookings, parkings and users by id only, but its rows are the newest (messages before complaints,
        // replies and moderations before reviews).
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM feedback.ReviewTags; DELETE FROM feedback.ReviewAnalyses; DELETE FROM feedback.ComplaintMessages; DELETE FROM feedback.Complaints; DELETE FROM feedback.ReviewModerations; "
            + "DELETE FROM feedback.ReviewReplies; DELETE FROM feedback.Reviews;");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM payments.PriceSuggestions; DELETE FROM payments.Payments; DELETE FROM payments.BookingCharges; DELETE FROM payments.Rates;");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM bookings.Bookings;");
        // Builder first, children before parents (Spaces → Zones is NO ACTION, so spaces go before zones).
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM builder.LevelImages; DELETE FROM builder.Spaces; DELETE FROM builder.Zones; DELETE FROM builder.Aisles; DELETE FROM builder.Entrances; "
            + "DELETE FROM builder.Levels; DELETE FROM builder.OpeningPeriods; DELETE FROM builder.Parkings;");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM core.AccountActions; DELETE FROM core.Vehicles; DELETE FROM core.UserRoles; DELETE FROM core.Users;");
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
