using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Parkiny.Api.Modules.Core.Data;
using Testcontainers.MsSql;

namespace Parkiny.Tests.Integration;

/// <summary>
/// One SQL Server for the whole test run (research.md R11): the database in the test project's
/// <c>appsettings.json</c> (<c>ConnectionStrings:ParkinyTests</c>, the local SQL Server Express), or a
/// Testcontainers SQL Server when that value is empty. Migrations run once.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string ConnectionStringName = "ParkinyTests";

    private MsSqlContainer? _container;

    public string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var configured = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .Build()
            .GetConnectionString(ConnectionStringName);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            ConnectionString = configured;
        }
        else
        {
            _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
            await _container.StartAsync();
            ConnectionString = _container.GetConnectionString();
        }

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
        await ResetAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    public CoreDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CoreDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", CoreDbContext.Schema))
            .Options);

    /// <summary>Empties the core tables.</summary>
    public async Task ResetAsync()
    {
        await using var db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM core.AccountActions; DELETE FROM core.UserRoles; DELETE FROM core.Users;");
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
