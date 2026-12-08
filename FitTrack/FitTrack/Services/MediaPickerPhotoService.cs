using FitTrack.Services.Interfaces;

namespace FitTrack.Services;

/// <summary>
/// Takes a photo with the camera or picks one from the gallery (MAUI MediaPicker). Every failure
/// becomes a result with a message the user can act on: no camera, permission denied, anything else.
/// </summary>
public class MediaPickerPhotoService : IPhotoService
{
    public async Task<PhotoPickResult> TakePhotoAsync()
    {
        if (!MediaPicker.Default.IsCaptureSupported)
        {
            return PhotoPickResult.Failure(
                PhotoError.NoCamera, "This device has no camera available. Choose a photo from the gallery instead.");
        }

        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.Camera>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.Camera>();

            if (status != PermissionStatus.Granted)
            {
                return PhotoPickResult.Failure(
                    PhotoError.PermissionDenied,
                    "Camera permission was denied. Allow it in Settings, or choose a photo from the gallery.");
            }

            return await CopyToCacheAsync(await MediaPicker.Default.CapturePhotoAsync());
        }
        catch (FeatureNotSupportedException)
        {
            return PhotoPickResult.Failure(PhotoError.NoCamera, "This device has no camera available.");
        }
        catch (PermissionException)
        {
            return PhotoPickResult.Failure(PhotoError.PermissionDenied, "Camera permission was denied.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Taking a photo failed: {ex}");
            return PhotoPickResult.Failure(PhotoError.Failed, "Couldn't take the photo. Try again.");
        }
    }

    public async Task<PhotoPickResult> PickPhotoAsync()
    {
        try
        {
            return await CopyToCacheAsync(await MediaPicker.Default.PickPhotoAsync());
        }
        catch (PermissionException)
        {
            return PhotoPickResult.Failure(PhotoError.PermissionDenied, "Photo access was denied. Allow it in Settings.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Picking a photo failed: {ex}");
            return PhotoPickResult.Failure(PhotoError.Failed, "Couldn't open that photo. Try another one.");
        }
    }

    // null means the user backed out of the camera or gallery: not an error.
    private static async Task<PhotoPickResult> CopyToCacheAsync(FileResult? file)
    {
        if (file is null)
            return PhotoPickResult.Cancelled;

        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrEmpty(extension))
            extension = ".jpg";

        var target = Path.Combine(FileSystem.CacheDirectory, $"photo-{Guid.NewGuid():N}{extension}");

        await using var source = await file.OpenReadAsync();
        await using var destination = File.Create(target);
        await source.CopyToAsync(destination);

        return PhotoPickResult.Picked(target);
    }
}
