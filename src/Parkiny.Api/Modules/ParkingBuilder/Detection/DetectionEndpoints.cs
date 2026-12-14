using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Images;
using Parkiny.Api.Modules.ParkingBuilder.Parkings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>
/// The 2 detection endpoints (003 contracts/api.md "Detection"; US2). Policy <c>ParkingOwner</c> comes from the
/// group. Nothing is stored (FR-020): the copy goes to the detector and the rectangles go back to the client.
/// </summary>
public static class DetectionEndpoints
{
    public const string InfoPath = "/detection";

    public const string DetectPath = LevelImageEndpoints.Path + "/detect";

    /// <summary>Request body limit of a detection: a 2 MB copy plus room for the multipart overhead.</summary>
    public const long DetectRequestLimit = 3 * 1024 * 1024;

    public const string WidthField = "width";
    public const string HeightField = "height";

    public static RouteGroupBuilder MapDetectionEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet(InfoPath, (ISpaceDetector detector) => Results.Ok(new DetectionInfo(detector.IsAvailable, detector.SendsImageOutside)));
        group.MapPost(DetectPath, DetectAsync).WithMetadata(new RequestSizeLimitAttribute(DetectRequestLimit));
        return group;
    }

    private static async Task<IResult> DetectAsync(
        Guid id,
        Guid levelId,
        HttpRequest request,
        LevelImageService images,
        ISpaceDetector detector,
        DetectionGate gate,
        ICurrentUser user,
        IOptions<DetectionOptions> options,
        ILoggerFactory loggers,
        CancellationToken ct)
    {
        // The level must be the caller's and have an image (FR-006).
        if ((await images.InfoAsync(id, levelId, ct)).Outcome != ImageOutcome.Done || user.UserId is not { } ownerId)
        {
            return ParkingAccess.NotFound();
        }

        var (copy, problem) = await ReadCopyAsync(request, ct);
        if (problem is not null)
        {
            return problem;
        }

        if (!detector.IsAvailable)
        {
            return Problem(StatusCodes.Status503ServiceUnavailable, BuilderProblemTypes.DetectionUnavailable);
        }

        var (lease, refusal) = gate.TryEnter(ownerId);
        if (lease is null)
        {
            return refusal == GateRefusal.OwnerBusy
                ? Problem(StatusCodes.Status409Conflict, BuilderProblemTypes.DetectionRunning)
                : Problem(StatusCodes.Status503ServiceUnavailable, BuilderProblemTypes.DetectionUnavailable);
        }

        using (lease)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
            try
            {
                var rects = await detector.DetectAsync(copy!, limit.Token);
                return Results.Ok(new DetectionResult(Keep(rects, copy!.PixelWidth, copy.PixelHeight)));
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return Problem(StatusCodes.Status504GatewayTimeout, BuilderProblemTypes.DetectionTimeout);
            }
            catch (DetectionUnavailableException e)
            {
                loggers.CreateLogger(typeof(DetectionEndpoints)).LogWarning("Detection unavailable: {Reason}", e.Message);
                return Problem(StatusCodes.Status503ServiceUnavailable, BuilderProblemTypes.DetectionUnavailable);
            }
        }
    }

    /// <summary>Reads part <c>copy</c> (a JPEG, ≤ 2 MB) and fields <c>width</c>/<c>height</c>, or the validation problem.</summary>
    private static async Task<(DetectionImage? Copy, IResult? Problem)> ReadCopyAsync(HttpRequest request, CancellationToken ct)
    {
        try
        {
            if (!request.HasFormContentType)
            {
                return (null, Invalid(ImageErrors.CopyField, ImageErrors.ImageType));
            }

            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile(ImageErrors.CopyField);
            if (file is null || file.Length == 0)
            {
                return (null, Invalid(ImageErrors.CopyField, ImageErrors.ImageType));
            }

            if (file.Length > LevelImageRules.MaxCopyBytes)
            {
                return (null, Invalid(ImageErrors.CopyField, ImageErrors.ImageTooLarge));
            }

            using var memory = new MemoryStream((int)file.Length);
            await file.CopyToAsync(memory, ct);
            var bytes = memory.ToArray();
            if (LevelImageRules.SniffType(bytes) != LevelImageRules.Jpeg)
            {
                return (null, Invalid(ImageErrors.CopyField, ImageErrors.ImageType));
            }

            if (Size(form[WidthField]) is not { } width)
            {
                return (null, Invalid(WidthField, ImageErrors.ImageType));
            }

            if (Size(form[HeightField]) is not { } height)
            {
                return (null, Invalid(HeightField, ImageErrors.ImageType));
            }

            return (new DetectionImage(bytes, width, height), null);
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, Invalid(ImageErrors.CopyField, ImageErrors.ImageTooLarge));
        }
        catch (InvalidDataException)
        {
            return (null, Invalid(ImageErrors.CopyField, ImageErrors.ImageType));
        }
    }

    /// <summary>A copy side: a whole number of pixels, 1 to the copy's long-side limit.</summary>
    private static int? Size(string? value) =>
        int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
        && n is >= 1 and <= LevelImageRules.CopyLongSide ? n : null;

    /// <summary>Drops rectangles with a side that isn't positive or that lie wholly outside the copy.</summary>
    public static IReadOnlyList<PixelRectDto> Keep(IEnumerable<PixelRect> rects, int width, int height) =>
        rects.Where(r => double.IsFinite(r.X) && double.IsFinite(r.Y) && double.IsFinite(r.Rotation)
                && double.IsFinite(r.Width) && double.IsFinite(r.Length) && r.Width > 0 && r.Length > 0)
            .Where(r =>
            {
                var (minX, minY, maxX, maxY) = new Shape(r.X, r.Y, r.Width, r.Length, r.Rotation).Bounds();
                return maxX > 0 && maxY > 0 && minX < width && minY < height;
            })
            .Select(r => new PixelRectDto(r.X, r.Y, r.Width, r.Length, r.Rotation))
            .ToList();

    private static IResult Invalid(string field, string code) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [code] }, type: ProblemTypes.Validation);

    private static IResult Problem(int status, string type) => Results.Problem(statusCode: status, type: type);
}
