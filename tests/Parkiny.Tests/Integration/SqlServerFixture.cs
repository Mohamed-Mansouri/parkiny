using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Parkiny.Api.Modules.Core.Data;
using Testcontainers.MsSql;

namespace Parkiny.Tests.Integration;

/// <summary>
/// One SQL Server for the whole test run (research.md R11). <c>ConnectionStrings:ParkinyTests</c>
/// comes from the test project's <c>appsettings.json</c> (empty in git), user-secrets or the
/// environment variable <c>ConnectionStrings__ParkinyTests</c>. When it is set and the server answers,
/// that database is used; otherwise a Testcontainers SQL Server (needs Docker). Migrations run once.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string ConnectionStringName = "ParkinyTests";

    /// <summary>Same value as <c>UserSecretsId</c> in Parkiny.Tests.csproj.</summary>
    public const string UserSecretsId = "parkiny-tests-6f1c2b9e-4d3a-4f7e-9a51-0c8d2e7b1a43";

    private MsSqlContainer? _container;

    public string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var configured = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddUserSecrets(UserSecretsId)
            .AddEnvironmentVariables()
            .Build()
            .GetConnectionString(ConnectionStringName);
        if (!string.IsNullOrWhiteSpace(configured) && await ServerAnswersAsync(configured))
        {
            ConnectionString = configured;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(configured))
            {
                Console.Error.WriteLine(
                    $"ConnectionStrings:{ConnectionStringName} is set but the server does not answer; using Testcontainers.");
            }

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

    /// <summary>True when the server accepts a connection (to <c>master</c>: the test database may not exist yet).</summary>
    private static async Task<bool> ServerAnswersAsync(string connectionString)
    {
        var probe = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master", ConnectTimeout = 5 };
        try
        {
            await using var connection = new SqlConnection(probe.ConnectionString);
            await connection.OpenAsync();
            return true;
        }
        catch (SqlException)
        {
            return false;
        }
    }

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
