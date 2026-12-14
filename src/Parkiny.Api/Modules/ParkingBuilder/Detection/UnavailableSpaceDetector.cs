namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>The default detector when <c>Detection:Provider</c> is <c>None</c>: never available, sends nothing.</summary>
public sealed class UnavailableSpaceDetector : ISpaceDetector
{
    public bool SendsImageOutside => false;

    public bool IsAvailable => false;

    public Task<IReadOnlyList<PixelRect>> DetectAsync(DetectionImage image, CancellationToken cancellationToken) =>
        throw new DetectionUnavailableException("No space detector is configured (Detection:Provider is None).");
}
