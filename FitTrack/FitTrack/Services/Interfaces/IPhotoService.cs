namespace FitTrack.Services.Interfaces;

public enum PhotoError { None, Cancelled, PermissionDenied, NoCamera, Failed }

/// <summary>Either the path of a photo copied into the app's cache, or the reason there is none.</summary>
public record PhotoPickResult(string? Path, PhotoError Error = PhotoError.None, string? Message = null)
{
    public static PhotoPickResult Picked(string path) => new(path);

    public static PhotoPickResult Failure(PhotoError error, string message) => new(null, error, message);

    public static PhotoPickResult Cancelled => new(null, PhotoError.Cancelled);
}

/// <summary>The camera and the gallery behind an interface, so view models do not touch MediaPicker directly.</summary>
public interface IPhotoService
{
    Task<PhotoPickResult> TakePhotoAsync();

    Task<PhotoPickResult> PickPhotoAsync();
}
