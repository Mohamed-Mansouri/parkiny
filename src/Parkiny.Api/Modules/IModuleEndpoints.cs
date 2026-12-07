namespace Parkiny.Api.Modules;

/// <summary>
/// Implemented once per module (Core, M1–M4) to map its endpoints. Program.cs maps every
/// registered implementation, so a module plugs in by registering itself in DI.
/// </summary>
public interface IModuleEndpoints
{
    void Map(IEndpointRouteBuilder endpoints);
}
