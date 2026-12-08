namespace FitTrack.Services.Offline;

/// <summary>Private copies of queued photos. The camera's cache can be cleared by the system, so queued photos live in the app's data folder.</summary>
public interface IPendingPhotoFiles
{
    /// <summary>Copies the photo into the queue's folder and returns the new path.</summary>
    Task<string> CopyIntoQueueAsync(string sourcePath, CancellationToken cancellationToken = default);

    bool Exists(string path);

    void Delete(string path);
}
