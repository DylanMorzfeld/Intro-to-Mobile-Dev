using FitTrack.Api.Photos;
using FitTrack.Api.Repositories;

namespace FitTrack.Api.Services;

/// <summary>
/// Photo rules: JPEG or PNG only (checked by content, not by name), at most 5 MB, one photo per
/// workout. Replacing a photo deletes the old file. Shares WorkoutWriteLock with WorkoutService so a
/// photo change and a workout edit can never overwrite each other.
/// </summary>
public class WorkoutPhotoService : IWorkoutPhotoService
{
    private readonly IWorkoutRepository _repository;
    private readonly IPhotoStorage _storage;
    private readonly ILogger<WorkoutPhotoService> _logger;

    public WorkoutPhotoService(IWorkoutRepository repository, IPhotoStorage storage, ILogger<WorkoutPhotoService> logger)
    {
        _repository = repository;
        _storage = storage;
        _logger = logger;
    }

    public async Task<PhotoOutcome> SetAsync(int workoutId, Stream content, long length, CancellationToken cancellationToken)
    {
        if (length <= 0)
            return PhotoOutcome.Empty;

        if (length > PhotoValidator.MaxBytes)
            return PhotoOutcome.TooLarge;

        // Never trust the declared length: read at most MaxBytes + 1 and stop.
        var data = await ReadLimitedAsync(content, PhotoValidator.MaxBytes, cancellationToken);
        if (data is null)
            return PhotoOutcome.TooLarge;

        if (data.Length == 0)
            return PhotoOutcome.Empty;

        var kind = PhotoValidator.Detect(data);
        if (kind is null)
        {
            _logger.LogWarning("Photo rejected for workout {WorkoutId}: not a JPEG or PNG", workoutId);
            return PhotoOutcome.UnsupportedType;
        }

        await WorkoutWriteLock.Instance.WaitAsync(cancellationToken);
        try
        {
            var current = await _repository.GetByIdAsync(workoutId, cancellationToken);
            if (current is null)
            {
                _logger.LogWarning("Photo upload failed: workout {WorkoutId} was not found", workoutId);
                return PhotoOutcome.NotFound;
            }

            var newName = await _storage.SaveAsync(data, kind.Extension, cancellationToken);

            var updated = current.Clone();
            updated.PhotoFileName = newName;

            bool saved;
            try
            {
                saved = await _repository.UpdateAsync(updated, cancellationToken);
            }
            catch
            {
                await _storage.DeleteAsync(newName, CancellationToken.None); // do not leave an orphan file
                throw;
            }

            if (!saved)
            {
                await _storage.DeleteAsync(newName, CancellationToken.None);
                return PhotoOutcome.NotFound;
            }

            if (current.PhotoFileName is { } oldName)
                await _storage.DeleteAsync(oldName, CancellationToken.None);

            _logger.LogInformation("Saved photo for workout {WorkoutId} ({Bytes} bytes)", workoutId, data.Length);
            return PhotoOutcome.Success;
        }
        finally
        {
            WorkoutWriteLock.Instance.Release();
        }
    }

    public async Task<PhotoContent?> GetAsync(int workoutId, CancellationToken cancellationToken)
    {
        var workout = await _repository.GetByIdAsync(workoutId, cancellationToken);
        if (workout?.PhotoFileName is not { } fileName)
            return null;

        var data = await _storage.ReadAsync(fileName, cancellationToken);
        return data is null ? null : new PhotoContent(data, PhotoValidator.ContentTypeFor(fileName));
    }

    public async Task<PhotoOutcome> DeleteAsync(int workoutId, CancellationToken cancellationToken)
    {
        await WorkoutWriteLock.Instance.WaitAsync(cancellationToken);
        try
        {
            var current = await _repository.GetByIdAsync(workoutId, cancellationToken);
            if (current?.PhotoFileName is not { } fileName)
            {
                _logger.LogWarning("Photo delete failed: workout {WorkoutId} has no photo", workoutId);
                return PhotoOutcome.NotFound;
            }

            var updated = current.Clone();
            updated.PhotoFileName = null;

            if (!await _repository.UpdateAsync(updated, cancellationToken))
                return PhotoOutcome.NotFound;

            await _storage.DeleteAsync(fileName, CancellationToken.None);
            _logger.LogInformation("Deleted photo for workout {WorkoutId}", workoutId);
            return PhotoOutcome.Success;
        }
        finally
        {
            WorkoutWriteLock.Instance.Release();
        }
    }

    // Returns null when the stream holds more than maxBytes.
    private static async Task<byte[]?> ReadLimitedAsync(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;

        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > maxBytes)
                return null;
        }

        return buffer.ToArray();
    }
}
