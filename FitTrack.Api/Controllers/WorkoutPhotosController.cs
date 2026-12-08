using FitTrack.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FitTrack.Api.Controllers;

/// <summary>
/// One photo per workout. Like the workouts themselves: the GET is public, and PUT and DELETE use
/// the WorkoutWrite policy (a valid token when authentication is on). Thin on purpose: all rules
/// (size, image type, replacing the old file) live in WorkoutPhotoService.
/// </summary>
[ApiController]
[Route("api/workouts/{id:int}/photo")]
public class WorkoutPhotosController : ControllerBase
{
    private readonly IWorkoutPhotoService _photos;

    public WorkoutPhotosController(IWorkoutPhotoService photos)
    {
        _photos = photos;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var photo = await _photos.GetAsync(id, cancellationToken);
        if (photo is null)
            return NotFound();

        // A replaced photo has new bytes under the same address, so never serve a stale copy.
        Response.Headers.CacheControl = "no-cache";
        return File(photo.Data, photo.ContentType);
    }

    /// <summary>Upload or replace the photo. Send multipart/form-data with a "file" part (JPEG or PNG, up to 5 MB).</summary>
    [HttpPut]
    [Authorize(Policy = "WorkoutWrite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> Put(int id, IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        var outcome = await _photos.SetAsync(id, stream, file.Length, cancellationToken);

        return outcome switch
        {
            PhotoOutcome.Success => NoContent(),
            PhotoOutcome.NotFound => NotFound(),
            PhotoOutcome.Empty => Problem(
                title: "Empty photo", detail: "The uploaded file is empty.", statusCode: StatusCodes.Status400BadRequest),
            PhotoOutcome.TooLarge => Problem(
                title: "Photo too large", detail: "Photos can be at most 5 MB.", statusCode: StatusCodes.Status413PayloadTooLarge),
            PhotoOutcome.UnsupportedType => Problem(
                title: "Unsupported photo type", detail: "Only JPEG and PNG photos are accepted.", statusCode: StatusCodes.Status415UnsupportedMediaType),
            _ => throw new InvalidOperationException($"Unexpected outcome: {outcome}")
        };
    }

    [HttpDelete]
    [Authorize(Policy = "WorkoutWrite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var outcome = await _photos.DeleteAsync(id, cancellationToken);

        return outcome switch
        {
            PhotoOutcome.Success => NoContent(),
            PhotoOutcome.NotFound => NotFound(),
            _ => throw new InvalidOperationException($"Unexpected outcome: {outcome}")
        };
    }
}
