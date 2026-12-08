using FitTrack.Services.Offline;

namespace FitTrack.Services.Local;

/// <summary>Keeps queued photos in the app's private data folder (not the cache, which the system may clear).</summary>
public class AppDataPendingPhotoFiles : IPendingPhotoFiles
{
    private static string Folder => Path.Combine(FileSystem.AppDataDirectory, "pending-photos");

    public async Task<string> CopyIntoQueueAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Folder);
        var target = Path.Combine(Folder, Guid.NewGuid().ToString("N") + Path.GetExtension(sourcePath));

        await using var source = File.OpenRead(sourcePath);
        await using var destination = File.Create(target);
        await source.CopyToAsync(destination, cancellationToken);

        return target;
    }

    public bool Exists(string path) => File.Exists(path);

    public void Delete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // A leftover file in the app's own folder is harmless; never fail a sync over it.
        }
    }
}
