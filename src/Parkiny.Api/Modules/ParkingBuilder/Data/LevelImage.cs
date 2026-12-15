namespace Parkiny.Api.Modules.ParkingBuilder.Data;

/// <summary>
/// The background photo or plan of a level (003 data-model.md LevelImage, table <c>builder.LevelImages</c>):
/// at most one per level, deleted physically with its level. Only the builder reads it, never drivers
/// (<see cref="Contracts.IParkingDirectory"/> doesn't carry it, FR-005).
/// </summary>
public sealed class LevelImage
{
    public Guid Id { get; set; }

    /// <summary>Unique: one image per level.</summary>
    public Guid LevelId { get; set; }

    /// <summary><c>image/png</c> or <c>image/jpeg</c>, from the first bytes.</summary>
    public required string ContentType { get; set; }

    /// <summary>1 B – 10 485 760 B.</summary>
    public required byte[] Bytes { get; set; }

    /// <summary>Read from the header, after the JPEG EXIF orientation.</summary>
    public int PixelWidth { get; set; }

    public int PixelHeight { get; set; }

    /// <summary>Centre on the board, in canvas units.</summary>
    public double X { get; set; }

    public double Y { get; set; }

    /// <summary>Canvas units per image pixel, &gt; 0.</summary>
    public double Scale { get; set; }

    /// <summary>Degrees, 0 ≤ r &lt; 360.</summary>
    public double Rotation { get; set; }

    public bool Hidden { get; set; }

    /// <summary>+1 on every replace; in the image URL so the browser never shows an old image.</summary>
    public int Version { get; set; }

    public DateTimeOffset UploadedAt { get; set; }
}
