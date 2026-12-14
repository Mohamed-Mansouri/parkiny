namespace Parkiny.Shared.ParkingBuilder;

// Bodies and replies added by 003 (specs/003-ai-space-detection/contracts/api.md).

/// <summary>
/// A level's background image as stored (<c>GET …/image/info</c>, reply of the upload and placement calls).
/// <see cref="Version"/> grows on every replace and goes in the image URL (<c>?v=</c>).
/// <see cref="X"/>, <see cref="Y"/>: centre on the board; <see cref="Scale"/>: board units per image pixel;
/// <see cref="Rotation"/>: degrees, clockwise.
/// </summary>
public sealed record LevelImageInfo(
    string ContentType,
    int PixelWidth,
    int PixelHeight,
    long SizeBytes,
    int Version,
    double X,
    double Y,
    double Scale,
    double Rotation,
    bool Hidden)
{
    /// <summary>The placement part of the info.</summary>
    public ImagePlacementDto Placement => new(X, Y, Scale, Rotation, Hidden);
}

/// <summary>Body of <c>PUT …/image/placement</c>: <c>scale</c> &gt; 0, <c>rotation</c> 0–360.</summary>
public sealed record ImagePlacementDto(double X, double Y, double Scale, double Rotation, bool Hidden);

/// <summary>
/// <c>GET /api/builder/detection</c>: whether a detector is configured, and whether it sends the image to
/// an outside service (then the FR-023 notice is shown above "Détecter").
/// </summary>
public sealed record DetectionInfo(bool Available, bool SendsImageOutside);

/// <summary>A rotated rectangle in pixels of the detection copy (centre, sides, degrees clockwise).</summary>
public sealed record PixelRectDto(double X, double Y, double Width, double Length, double Rotation);

/// <summary>Reply of <c>POST …/image/detect</c>; an empty list means no space was found.</summary>
public sealed record DetectionResult(IReadOnlyList<PixelRectDto> Spaces);
