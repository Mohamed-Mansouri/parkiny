using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Vehicles;

/// <summary>What happened to a create or update.</summary>
public enum VehicleOutcome
{
    Saved,
    Invalid,
    DuplicatePlate,
    NotFound,
}

/// <summary>Result of a create or update: the saved vehicle, or why it was refused.</summary>
public sealed record VehicleResult(VehicleOutcome Outcome, VehicleDto? Vehicle = null, IReadOnlyDictionary<string, string[]>? Errors = null);

/// <summary>
/// A Driver's vehicles (US4, FR-020–FR-024). Every method works on one user's own vehicles: a vehicle of
/// another user is reported as not found. Access (Driver role, active account) is checked by the
/// endpoints' policy; vehicles are kept when the Driver role is removed (spec edge cases).
/// </summary>
public interface IVehicleService
{
    /// <summary>A Driver's vehicles, oldest first. For other modules (e.g. M2 booking), in-process.</summary>
    Task<IReadOnlyList<VehicleDto>> GetForDriverAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<VehicleResult> CreateAsync(Guid userId, SaveVehicleRequest request, CancellationToken cancellationToken = default);

    Task<VehicleResult> UpdateAsync(Guid userId, Guid vehicleId, SaveVehicleRequest request, CancellationToken cancellationToken = default);

    /// <summary>False when the user has no vehicle with this id.</summary>
    Task<bool> DeleteAsync(Guid userId, Guid vehicleId, CancellationToken cancellationToken = default);
}

public sealed class VehicleService(CoreDbContext db) : IVehicleService
{
    public async Task<IReadOnlyList<VehicleDto>> GetForDriverAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await db.Vehicles
            .AsNoTracking()
            .Where(v => v.UserId == userId)
            .OrderBy(v => v.CreatedAt)
            .ThenBy(v => v.Plate)
            .Select(v => new VehicleDto(v.Id, v.Plate, v.Type))
            .ToListAsync(cancellationToken);

    public async Task<VehicleResult> CreateAsync(Guid userId, SaveVehicleRequest request, CancellationToken cancellationToken = default)
    {
        if (Invalid(request) is { } invalid)
        {
            return invalid;
        }

        var vehicle = new Vehicle
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Plate = PlateNormalizer.Normalize(request.Plate),
            Type = VehicleValidator.TypeOf(request),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Vehicles.Add(vehicle);
        return await SaveAsync(vehicle, cancellationToken);
    }

    public async Task<VehicleResult> UpdateAsync(Guid userId, Guid vehicleId, SaveVehicleRequest request, CancellationToken cancellationToken = default)
    {
        if (Invalid(request) is { } invalid)
        {
            return invalid;
        }

        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == vehicleId && v.UserId == userId, cancellationToken);
        if (vehicle is null)
        {
            return new VehicleResult(VehicleOutcome.NotFound);
        }

        vehicle.Plate = PlateNormalizer.Normalize(request.Plate);
        vehicle.Type = VehicleValidator.TypeOf(request);
        return await SaveAsync(vehicle, cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.Vehicles.Where(v => v.Id == vehicleId && v.UserId == userId).ExecuteDeleteAsync(cancellationToken) > 0;

    private static VehicleResult? Invalid(SaveVehicleRequest request)
    {
        var errors = VehicleValidator.Validate(request);
        return errors.Count == 0 ? null : new VehicleResult(VehicleOutcome.Invalid, Errors: errors);
    }

    /// <summary>The unique index (UserId, Plate) is the duplicate check, so two tabs can't both win.</summary>
    private async Task<VehicleResult> SaveAsync(Vehicle vehicle, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.Vehicles.AnyAsync(v => v.UserId == vehicle.UserId && v.Plate == vehicle.Plate && v.Id != vehicle.Id, cancellationToken))
            {
                return new VehicleResult(VehicleOutcome.DuplicatePlate);
            }

            throw;
        }

        return new VehicleResult(VehicleOutcome.Saved, new VehicleDto(vehicle.Id, vehicle.Plate, vehicle.Type));
    }
}
