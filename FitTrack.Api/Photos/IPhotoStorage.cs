namespace FitTrack.Api.Photos;

/// <summary>
/// Where photo bytes are kept. The service only knows this interface, so the files could move to
/// cloud storage later without changing any business rule.
/// </summary>
public interface IPhotoStorage
{
    /// <summary>Saves the bytes under a new generated name and returns that name.</summary>
    Task<string> SaveAsync(byte[] data, string extension, CancellationToken cancellationToken);

    /// <summary>The stored bytes, or null if there is no such file.</summary>
    Task<byte[]?> ReadAsync(string fileName, CancellationToken cancellationToken);

    /// <summary>Removes the file. Missing files are ignored.</summary>
    Task DeleteAsync(string fileName, CancellationToken cancellationToken = default);
}
