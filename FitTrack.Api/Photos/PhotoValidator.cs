namespace FitTrack.Api.Photos;

/// <summary>What kind of image a byte array really is (decided by its first bytes, not by the file name or content type the client claims).</summary>
public record PhotoKind(string Extension, string ContentType);

public static class PhotoValidator
{
    /// <summary>Largest photo the API accepts: 5 MB.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    private static ReadOnlySpan<byte> PngSignature => new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>Returns the kind for a JPEG or PNG, or null for anything else.</summary>
    public static PhotoKind? Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return new PhotoKind(".jpg", "image/jpeg");

        if (data.Length >= 8 && data[..8].SequenceEqual(PngSignature))
            return new PhotoKind(".png", "image/png");

        return null;
    }

    /// <summary>The content type to send back for a stored file name.</summary>
    public static string ContentTypeFor(string fileName) =>
        fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
}
