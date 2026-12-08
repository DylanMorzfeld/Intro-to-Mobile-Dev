namespace FitTrack.Api.Photos;

/// <summary>Stores photos as files in one folder (Data/photos by default; the folder is git-ignored).</summary>
public class FilePhotoStorage : IPhotoStorage
{
    private readonly string _directory;

    public FilePhotoStorage(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(_directory);
    }

    public async Task<string> SaveAsync(byte[] data, string extension, CancellationToken cancellationToken)
    {
        // A generated name means a client can never choose a path or overwrite another file.
        var fileName = Guid.NewGuid().ToString("N") + extension;
        var finalPath = Path.Combine(_directory, fileName);
        var tempPath = finalPath + ".tmp";

        // Write to a temp file, then move it: a crash never leaves a half-written photo.
        await File.WriteAllBytesAsync(tempPath, data, cancellationToken);
        File.Move(tempPath, finalPath);
        return fileName;
    }

    public async Task<byte[]?> ReadAsync(string fileName, CancellationToken cancellationToken)
    {
        var path = SafePath(fileName);
        if (path is null || !File.Exists(path))
            return null;

        return await File.ReadAllBytesAsync(path, cancellationToken);
    }

    public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default)
    {
        var path = SafePath(fileName);
        if (path is not null && File.Exists(path))
            File.Delete(path);

        return Task.CompletedTask;
    }

    // Only plain file names inside the photo folder are allowed (no "..", no folders).
    private string? SafePath(string fileName) =>
        string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName)
            ? null
            : Path.Combine(_directory, fileName);
}
