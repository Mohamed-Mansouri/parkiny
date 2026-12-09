using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Bff;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.Core.Vehicles;

namespace Parkiny.Api.Modules.Core;

/// <summary>Registers the shared core: data, authentication, authorization and its endpoints.</summary>
public static class CoreModule
{
    public static IServiceCollection AddCore(this IServiceCollection services, IConfiguration config, IHostEnvironment environment)
    {
        var connection = config.GetConnectionString("Parkiny")
            ?? throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:Parkiny' is missing. Set it in appsettings.json "
                + "(SQL Server Express, .\\SQLEXPRESS; see quickstart.md).");

        services.AddDbContext<CoreDbContext>(o => o.UseSqlServer(
            connection,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", CoreDbContext.Schema)));

        services.AddParkinyAuthentication(config, environment);
        services.AddParkinyAuthorization();
        services.AddHttpContextAccessor();
        services.AddScoped<IClaimsTransformation, CoreClaimsTransformation>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<ICoreUserService, CoreUserService>();
        services.AddScoped<ISignInHandler, SignInHandler>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<IVehicleService, VehicleService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddSingleton<IModuleEndpoints, CoreEndpoints>();
        return services;
    }

    /// <summary>Authentication → CSRF check → suspension check (tasks.md T023). Call before UseAuthorization.</summary>
    public static IApplicationBuilder UseCore(this IApplicationBuilder app)
    {
        app.UseAuthentication();
        app.UseMiddleware<CsrfHeaderMiddleware>();
        app.UseMiddleware<SuspensionMiddleware>();
        return app;
    }

    /// <summary>Maps every module's endpoints (Core now, M1–M4 later).</summary>
    public static IEndpointRouteBuilder MapModuleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        foreach (var module in endpoints.ServiceProvider.GetServices<IModuleEndpoints>())
        {
            module.Map(endpoints);
        }

        return endpoints;
    }

    /// <summary>Core endpoints; the user stories (US1–US5) add theirs here.</summary>
    private sealed class CoreEndpoints : IModuleEndpoints
    {
        public void Map(IEndpointRouteBuilder endpoints) => MapCoreEndpoints(endpoints);
    }

    public static IEndpointRouteBuilder MapCoreEndpoints(IEndpointRouteBuilder endpoints)
    {
        // US1: BFF + onboarding. US3: profile. US4: vehicles. US5: administration.
        endpoints.MapBffEndpoints();
        endpoints.MapOnboardingEndpoints();
        endpoints.MapProfileEndpoints();
        endpoints.MapVehicleEndpoints();
        endpoints.MapAdminEndpoints();
        return endpoints;
    }
}
