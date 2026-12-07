using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Parkiny.Api.Modules.Core.Data;

/// <summary>
/// Used only by <c>dotnet ef</c> to build migrations without starting the app (no Google settings
/// needed). Reads <c>ConnectionStrings:Parkiny</c> from user-secrets or environment variables,
/// else uses a LocalDB default.
/// </summary>
public sealed class CoreDbContextDesignFactory : IDesignTimeDbContextFactory<CoreDbContext>
{
    public CoreDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(CoreDbContext).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();
        var connection = config.GetConnectionString("Parkiny")
            ?? @"Server=(localdb)\MSSQLLocalDB;Database=Parkiny;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", CoreDbContext.Schema))
            .Options;
        return new CoreDbContext(options);
    }
}
