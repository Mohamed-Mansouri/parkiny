using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Api.Modules.ParkingBuilder.Detection;
using Parkiny.Api.Modules.ParkingBuilder.Images;
using Parkiny.Api.Modules.ParkingBuilder.Layouts;
using Parkiny.Api.Modules.ParkingBuilder.Parkings;

namespace Parkiny.Api.Modules.ParkingBuilder;

/// <summary>
/// Registers M1 Parking Builder: its own context on schema <c>builder</c> (research.md B1), its services,
/// and its endpoints under <c>/api/builder</c>.
/// </summary>
public static class ParkingBuilderModule
{
    public const string BasePath = "/api/builder";

    public static IServiceCollection AddParkingBuilder(this IServiceCollection services, IConfiguration config)
    {
        var connection = config.GetConnectionString("Parkiny")
            ?? throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:Parkiny' is missing. Set it in appsettings.json "
                + "(SQL Server Express, .\\SQLEXPRESS; see quickstart.md).");

        services.AddDbContext<ParkingBuilderDbContext>(o => o.UseSqlServer(
            connection,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", ParkingBuilderDbContext.Schema)));

        // Until M2 exists no space has a future booking; M2 registers its own implementation after this one.
        services.AddScoped<IFutureBookings, NoFutureBookings>();
        services.AddScoped<IParkingDirectory, ParkingDirectory>(); // US6: what M2 reads (contracts/services.md)
        services.AddScoped<ParkingAccess>();
        services.AddScoped<ParkingService>();
        services.AddScoped<LayoutService>();
        services.AddScoped<LevelService>();
        services.AddScoped<LevelImageService>(); // 003 US1

        // 003 detection seam (contracts/detector.md): nothing is sent anywhere unless Provider says so.
        var detection = config.GetSection(DetectionOptions.Section);
        services.Configure<DetectionOptions>(detection);
        services.AddSingleton<DetectionGate>(); // one detection per Owner, a global cap (D4)
        if (string.Equals(detection[nameof(DetectionOptions.Provider)], DetectionOptions.ClaudeCli, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<ISpaceDetector, ClaudeCliRowDetector>(); // the developer's signed-in claude -p (R10)
        }
        else
        {
            services.AddSingleton<ISpaceDetector, UnavailableSpaceDetector>();
        }

        services.AddSingleton<IModuleEndpoints, ParkingBuilderEndpoints>();
        return services;
    }

    /// <summary>
    /// The <c>/api/builder</c> group. Every endpoint requires policy <c>ParkingOwner</c>: a signed-in,
    /// active user with the Parking Owner role (contracts/api.md "Access", B15). Ownership is checked by
    /// <see cref="ParkingAccess"/>.
    /// </summary>
    public static RouteGroupBuilder MapParkingBuilderGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup(BasePath).RequireAuthorization(Policies.ParkingOwner);

    /// <summary>M1 endpoints; the user stories (US1–US8) add theirs to the group.</summary>
    private sealed class ParkingBuilderEndpoints : IModuleEndpoints
    {
        public void Map(IEndpointRouteBuilder endpoints) =>
            endpoints.MapParkingBuilderGroup()
                .MapParkingEndpoints() // US1, US2
                .MapLayoutEndpoints() // US3
                .MapLevelEndpoints() // US5
                .MapLevelImageEndpoints() // 003 US1
                .MapDetectionEndpoints(); // 003 US2
    }
}
