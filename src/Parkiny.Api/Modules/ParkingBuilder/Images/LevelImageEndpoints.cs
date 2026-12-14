using Microsoft.AspNetCore.Mvc;
using Parkiny.Api.Modules.ParkingBuilder.Parkings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Images;

/// <summary>
/// The 5 level image endpoints (003 contracts/api.md "Level image"; US1). The group requires policy
/// <c>ParkingOwner</c>; another Owner's or an archived parking, a removed level, or a level without an
/// image is <c>404 not_found</c>. The upload is read by hand from the form (part <c>file</c>): the API
/// protects changes with the <c>X-CSRF</c> header, not with antiforgery tokens.
/// </summary>
public static class LevelImageEndpoints
{
    public const string Path = LevelEndpoints.Path + "/{levelId:guid}/image";

    /// <summary>Request body limit of the upload: 10 MB of image plus room for the multipart overhead.</summary>
    public const long UploadRequestLimit = 11 * 1024 * 1024;

    public static RouteGroupBuilder MapLevelImageEndpoints(this RouteGroupBuilder group)
    {
        group.MapPut(Path, UploadAsync).WithMetadata(new RequestSizeLimitAttribute(UploadRequestLimit));
        group.MapGet(Path, GetAsync);
        group.MapGet(Path + "/info", InfoAsync);
        group.MapPut(Path + "/placement", PlacementAsync);
        group.MapDelete(Path, DeleteAsync);
        return group;
    }

    private static async Task<IResult> UploadAsync(Guid id, Guid levelId, HttpRequest request, LevelImageService images, CancellationToken ct)
    {
        byte[] bytes;
        try
        {
            if (!request.HasFormContentType)
            {
                return Invalid(ImageErrors.ImageType);
            }

            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile(ImageErrors.FileField);
            if (file is null || file.Length == 0)
            {
                return Invalid(ImageErrors.ImageType);
            }

            if (file.Length > LevelImageRules.MaxBytes)
            {
                return Invalid(ImageErrors.ImageTooLarge);
            }

            using var memory = new MemoryStream((int)file.Length);
            await file.CopyToAsync(memory, ct);
            bytes = memory.ToArray();
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Invalid(ImageErrors.ImageTooLarge); // over the 11 MB request limit
        }
        catch (InvalidDataException)
        {
            return Invalid(ImageErrors.ImageType); // a form that can't be read
        }

        return ToResult(await images.UploadAsync(id, levelId, bytes, ct));
    }

    private static async Task<IResult> GetAsync(Guid id, Guid levelId, HttpContext context, LevelImageService images, CancellationToken ct)
    {
        if (await images.GetBytesAsync(id, levelId, ct) is not { } image)
        {
            return ParkingAccess.NotFound();
        }

        context.Response.Headers.CacheControl = "private, no-store";
        return Results.File(image.Bytes, image.ContentType);
    }

    private static async Task<IResult> InfoAsync(Guid id, Guid levelId, LevelImageService images, CancellationToken ct) =>
        ToResult(await images.InfoAsync(id, levelId, ct));

    private static async Task<IResult> PlacementAsync(Guid id, Guid levelId, ImagePlacementDto placement, LevelImageService images, CancellationToken ct) =>
        ToResult(await images.SavePlacementAsync(id, levelId, placement, ct));

    private static async Task<IResult> DeleteAsync(Guid id, Guid levelId, LevelImageService images, CancellationToken ct) =>
        await images.DeleteAsync(id, levelId, ct) ? Results.NoContent() : ParkingAccess.NotFound();

    private static IResult Invalid(string code) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [ImageErrors.FileField] = [code] }, type: ProblemTypes.Validation);

    private static IResult ToResult(ImageResult result) => result.Outcome switch
    {
        ImageOutcome.Done => Results.Ok(result.Info),
        ImageOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
        _ => ParkingAccess.NotFound(),
    };
}
