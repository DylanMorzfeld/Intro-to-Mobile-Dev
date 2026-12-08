namespace FitTrack.Api.Services;

public enum PhotoOutcome { Success, NotFound, Empty, TooLarge, UnsupportedType }

/// <summary>A stored photo ready to send back.</summary>
public record PhotoContent(byte[] Data, string ContentType);

public interface IWorkoutPhotoService
{
    /// <summary>Stores (or replaces) the photo of a workout after validating size and image type.</summary>
    Task<PhotoOutcome> SetAsync(int workoutId, Stream content, long length, CancellationToken cancellationToken);

    /// <summary>The photo, or null if the workout or its photo does not exist.</summary>
    Task<PhotoContent?> GetAsync(int workoutId, CancellationToken cancellationToken);

    /// <summary>Removes the photo. NotFound when the workout has none.</summary>
    Task<PhotoOutcome> DeleteAsync(int workoutId, CancellationToken cancellationToken);
}
