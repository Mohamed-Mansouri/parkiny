using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Parkiny.Api.Modules.Core.Data;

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

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
        await ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public CoreDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CoreDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", CoreDbContext.Schema))
            .Options);

    /// <summary>Empties the core tables.</summary>
    public async Task ResetAsync()
    {
        await using var db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM core.AccountActions; DELETE FROM core.Vehicles; DELETE FROM core.UserRoles; DELETE FROM core.Users;");
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
