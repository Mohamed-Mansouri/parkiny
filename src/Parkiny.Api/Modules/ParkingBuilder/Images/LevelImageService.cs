using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Api.Modules.ParkingBuilder.Parkings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Images;

public enum ImageOutcome
{
    Done,
    NotFound,
    Invalid,
}

/// <summary>Result of an image action: the info on success, else why not.</summary>
public sealed record ImageResult(ImageOutcome Outcome, LevelImageInfo? Info = null, IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public static readonly ImageResult NotFound = new(ImageOutcome.NotFound);

    public static ImageResult Invalid(string field, string code) => new(ImageOutcome.Invalid, Errors: new Dictionary<string, string[]> { [field] = [code] });
}

/// <summary>
/// The level image (003 US1; contracts/api.md "Level image", data-model.md LevelImage). Only the caller's
/// own levels that aren't removed, on parkings that aren't archived, are found (<see cref="ParkingAccess"/>).
/// The bytes are read only by <see cref="GetBytesAsync"/>; every other call works on the other columns.
/// </summary>
public sealed class LevelImageService(ParkingBuilderDbContext db, ParkingAccess access)
{
    /// <summary>Stores a new image for the level, or replaces it (placement reset, version + 1).</summary>
    public async Task<ImageResult> UploadAsync(Guid parkingId, Guid levelId, byte[] bytes, CancellationToken ct)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is null)
        {
            return ImageResult.NotFound;
        }

        var check = LevelImageRules.Check(bytes);
        if (!check.IsValid)
        {
            return ImageResult.Invalid(ImageErrors.FileField, check.Error!);
        }

        var placement = ImagePlacement.Fit(check.PixelWidth, check.PixelHeight);
        var now = DateTimeOffset.UtcNow;
        var existing = await db.LevelImages.Where(i => i.LevelId == levelId).Select(i => new { i.Id, i.Version }).FirstOrDefaultAsync(ct);
        if (existing is null)
        {
            db.LevelImages.Add(new LevelImage
            {
                Id = Guid.NewGuid(),
                LevelId = levelId,
                ContentType = check.ContentType!,
                Bytes = bytes,
                PixelWidth = check.PixelWidth,
                PixelHeight = check.PixelHeight,
                X = placement.X,
                Y = placement.Y,
                Scale = placement.Scale,
                Rotation = 0,
                Hidden = false,
                Version = 1,
                UploadedAt = now,
            });
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await db.LevelImages.Where(i => i.Id == existing.Id).ExecuteUpdateAsync(
                s => s.SetProperty(i => i.ContentType, check.ContentType!)
                    .SetProperty(i => i.Bytes, bytes)
                    .SetProperty(i => i.PixelWidth, check.PixelWidth)
                    .SetProperty(i => i.PixelHeight, check.PixelHeight)
                    .SetProperty(i => i.X, placement.X)
                    .SetProperty(i => i.Y, placement.Y)
                    .SetProperty(i => i.Scale, placement.Scale)
                    .SetProperty(i => i.Rotation, 0d)
                    .SetProperty(i => i.Hidden, false)
                    .SetProperty(i => i.Version, i => i.Version + 1)
                    .SetProperty(i => i.UploadedAt, now),
                ct);
        }

        return await InfoAsync(parkingId, levelId, ct);
    }

    /// <summary>The stored bytes and their content type, or null.</summary>
    public async Task<(byte[] Bytes, string ContentType)?> GetBytesAsync(Guid parkingId, Guid levelId, CancellationToken ct)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is null)
        {
            return null;
        }

        var image = await db.LevelImages.AsNoTracking().Where(i => i.LevelId == levelId)
            .Select(i => new { i.Bytes, i.ContentType }).FirstOrDefaultAsync(ct);
        return image is null ? null : (image.Bytes, image.ContentType);
    }

    /// <summary>The image's type, size and placement (no bytes).</summary>
    public async Task<ImageResult> InfoAsync(Guid parkingId, Guid levelId, CancellationToken ct)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is null)
        {
            return ImageResult.NotFound;
        }

        var info = await db.LevelImages.AsNoTracking().Where(i => i.LevelId == levelId)
            .Select(i => new LevelImageInfo(
                i.ContentType, i.PixelWidth, i.PixelHeight, i.Bytes.Length, i.Version, i.X, i.Y, i.Scale, i.Rotation, i.Hidden))
            .FirstOrDefaultAsync(ct);
        return info is null ? ImageResult.NotFound : new ImageResult(ImageOutcome.Done, info);
    }

    /// <summary>Saves the placement and the hidden flag (the builder's debounced autosave).</summary>
    public async Task<ImageResult> SavePlacementAsync(Guid parkingId, Guid levelId, ImagePlacementDto placement, CancellationToken ct)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is null)
        {
            return ImageResult.NotFound;
        }

        var errors = ImagePlacement.Validate(placement);
        if (errors.Count > 0)
        {
            return new ImageResult(ImageOutcome.Invalid, Errors: errors);
        }

        var rotation = ImagePlacement.NormalizeAngle(placement.Rotation); // 360 is stored as 0
        var changed = await db.LevelImages.Where(i => i.LevelId == levelId).ExecuteUpdateAsync(
            s => s.SetProperty(i => i.X, placement.X)
                .SetProperty(i => i.Y, placement.Y)
                .SetProperty(i => i.Scale, placement.Scale)
                .SetProperty(i => i.Rotation, rotation)
                .SetProperty(i => i.Hidden, placement.Hidden),
            ct);
        return changed == 0 ? ImageResult.NotFound : await InfoAsync(parkingId, levelId, ct);
    }

    /// <summary>Removes the level's image; false when there is none (or the level isn't found).</summary>
    public async Task<bool> DeleteAsync(Guid parkingId, Guid levelId, CancellationToken ct)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is null)
        {
            return false;
        }

        return await db.LevelImages.Where(i => i.LevelId == levelId).ExecuteDeleteAsync(ct) > 0;
    }
}
