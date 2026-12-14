namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>
/// The only seam between the builder and the detection technique (003 contracts/detector.md, research.md R2).
/// The endpoints, storage, geometry and UI depend on this interface alone.
/// </summary>
public interface ISpaceDetector
{
    /// <summary>True when the image is sent to a service outside Parkiny (FR-023 notice).</summary>
    bool SendsImageOutside { get; }

    /// <summary>False when nothing is configured: the endpoint answers <c>detection_unavailable</c> without calling it.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Rotated rectangles in pixels of the detection copy (EXIF orientation already applied by the browser).
    /// Throws <see cref="DetectionUnavailableException"/> when the detector can't be used or its answer can't
    /// be read; honours the token (the endpoint's 55 s limit and the client's cancel).
    /// </summary>
    Task<IReadOnlyList<PixelRect>> DetectAsync(DetectionImage image, CancellationToken cancellationToken);
}

/// <summary>The JPEG detection copy and its size in pixels.</summary>
public sealed record DetectionImage(ReadOnlyMemory<byte> Bytes, int PixelWidth, int PixelHeight);

/// <summary>A rotated rectangle in pixels of the copy: centre, sides, degrees clockwise.</summary>
public sealed record PixelRect(double X, double Y, double Width, double Length, double Rotation);

/// <summary>The detector can't be used, or its answer can't be read (<c>detection_unavailable</c>, 503).</summary>
public sealed class DetectionUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
