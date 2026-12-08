using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FitTrack.Models;
using FitTrack.Services.Api;
using FitTrack.Services.Interfaces;
using FitTrack.Services.Offline;

namespace FitTrack.ViewModels;

/// <summary>
/// Backs WorkoutDetailPage, used for both creating a new workout and editing an existing one.
/// Which mode it is in depends on whether a WorkoutId was passed in via navigation.
///
/// New workouts go through OfflineSyncService: saved by the API, or kept on this device when the
/// API cannot be reached. Edits go straight to the API. A photo can be taken or chosen in both modes;
/// every way that can fail (no camera, permission denied, upload refused) shows a message here.
/// </summary>
[QueryProperty(nameof(WorkoutId), "WorkoutId")]
public partial class WorkoutDetailViewModel : ObservableObject
{
    private readonly IWorkoutApiClient _api;
    private readonly OfflineSyncService _offline;
    private readonly IPhotoService _photos;
    private readonly ITokenStore _tokens;
    private readonly IAppNavigator _navigator;

    private Workout _workout = new();

    // A photo chosen on this screen that has not been sent yet.
    private string? _newPhotoPath;

    // True when the user removed the photo the API already has.
    private bool _removeServerPhoto;

    [ObservableProperty]
    private int workoutId;

    [ObservableProperty]
    private string pageTitle = "Log Workout";

    [ObservableProperty]
    private ActivityType selectedActivityType = ActivityType.Running;

    [ObservableProperty]
    private IntensityLevel selectedIntensity = IntensityLevel.Moderate;

    [ObservableProperty]
    private int durationMinutes;

    [ObservableProperty]
    private int caloriesBurned;

    [ObservableProperty]
    private DateTime dateLogged = DateTime.Now;

    [ObservableProperty]
    private string? notes;

    [ObservableProperty]
    private bool isRecurring;

    [ObservableProperty]
    private string? validationMessage;

    [ObservableProperty]
    private bool isSaving;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhotoPreview))]
    private ImageSource? photoSource;

    /// <summary>Camera, gallery and upload problems, shown under the photo.</summary>
    [ObservableProperty]
    private string? photoMessage;

    public bool HasPhotoPreview => PhotoSource is not null;

    public List<ActivityType> ActivityTypes { get; } = Enum.GetValues<ActivityType>().ToList();
    public List<IntensityLevel> IntensityLevels { get; } = Enum.GetValues<IntensityLevel>().ToList();

    public WorkoutDetailViewModel(
        IWorkoutApiClient api,
        OfflineSyncService offline,
        IPhotoService photos,
        ITokenStore tokens,
        IAppNavigator navigator)
    {
        _api = api;
        _offline = offline;
        _photos = photos;
        _tokens = tokens;
        _navigator = navigator;
    }

    // Shell sets WorkoutId from the navigation parameter. 0 or never set = new workout.
    partial void OnWorkoutIdChanged(int value) => _ = LoadWorkoutAsync(value);

    // Not async void: any failure is caught here and shown on the form.
    private async Task LoadWorkoutAsync(int id)
    {
        if (id == 0)
        {
            PageTitle = "Log Workout";
            return;
        }

        try
        {
            var result = await _api.GetByIdAsync(id);

            if (result.IsNotFound)
            {
                // Deleted elsewhere since the list loaded: leave the form; the list refreshes on return.
                await _navigator.GoBackAsync();
                return;
            }

            if (!result.Success)
            {
                ValidationMessage = result.ErrorMessage;
                return;
            }

            var existing = result.Value!;
            _workout = existing;
            PageTitle = "Edit Workout";
            SelectedActivityType = existing.ActivityType;
            SelectedIntensity = existing.Intensity;
            DurationMinutes = existing.DurationMinutes;
            CaloriesBurned = existing.CaloriesBurned;
            DateLogged = existing.DateLogged;
            Notes = existing.Notes;
            IsRecurring = existing.IsRecurring;

            if (existing.HasPhoto)
                await ShowServerPhotoAsync(existing.Id);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load workout: {ex}");
            ValidationMessage = "Couldn't load that workout.";
        }
    }

    private async Task ShowServerPhotoAsync(int id)
    {
        var photo = await _api.GetPhotoAsync(id);
        if (photo.Success && photo.Value is { Length: > 0 } bytes)
            PhotoSource = ImageSource.FromStream(() => new MemoryStream(bytes));
        else if (!photo.IsNotFound)
            PhotoMessage = "The photo couldn't be loaded.";
    }

    [RelayCommand]
    private async Task TakePhotoAsync() => UsePhoto(await _photos.TakePhotoAsync());

    [RelayCommand]
    private async Task ChoosePhotoAsync() => UsePhoto(await _photos.PickPhotoAsync());

    [RelayCommand]
    private void RemovePhoto()
    {
        _newPhotoPath = null;
        _removeServerPhoto = _workout.Id != 0 && _workout.HasPhoto;
        PhotoSource = null;
        PhotoMessage = null;
    }

    private void UsePhoto(PhotoPickResult result)
    {
        if (result.Path is null)
        {
            // Backing out of the camera is not an error; everything else says why there is no photo.
            PhotoMessage = result.Error == PhotoError.Cancelled ? null : result.Message;
            return;
        }

        _newPhotoPath = result.Path;
        _removeServerPhoto = false;
        PhotoMessage = null;
        PhotoSource = ImageSource.FromFile(result.Path);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
            return;

        // Quick checks that need no network. The API checks everything again; its answers are shown below.
        if (DurationMinutes <= 0)
        {
            ValidationMessage = "Duration must be greater than 0 minutes.";
            return;
        }

        if (CaloriesBurned < 0)
        {
            ValidationMessage = "Calories burned can't be negative.";
            return;
        }

        ValidationMessage = null;

        _workout.ActivityType = SelectedActivityType;
        _workout.Intensity = SelectedIntensity;
        _workout.DurationMinutes = DurationMinutes;
        _workout.CaloriesBurned = CaloriesBurned;
        _workout.DateLogged = DateLogged;
        _workout.Notes = Notes;
        _workout.IsRecurring = IsRecurring;

        try
        {
            IsSaving = true;

            if (_workout.Id == 0)
                await SaveNewAsync();
            else
                await SaveExistingAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save workout: {ex}");
            ValidationMessage = "Couldn't save that workout. Try again.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task SaveNewAsync()
    {
        var result = await _offline.CreateAsync(_workout, _newPhotoPath);

        switch (result.Outcome)
        {
            case SaveOutcome.Saved:
                if (!string.IsNullOrEmpty(result.Message))
                    await _navigator.AlertAsync("Saved", result.Message);
                await _navigator.GoBackAsync();
                break;

            case SaveOutcome.Queued:
                await _navigator.AlertAsync("Saved on this device", result.Message ?? "Waiting to sync.");
                await _navigator.GoBackAsync();
                break;

            case SaveOutcome.Unauthorized:
                await SendToLoginAsync();
                break;

            default: // Rejected (400, 409) or ServerProblem (5xx)
                ValidationMessage = result.Message;
                break;
        }
    }

    private async Task SaveExistingAsync()
    {
        var result = await _api.UpdateAsync(_workout);

        if (result.IsUnauthorized)
        {
            await SendToLoginAsync();
            return;
        }

        if (result.IsNotFound)
        {
            await _navigator.GoBackAsync();
            return;
        }

        if (!result.Success)
        {
            // 400 (field errors), 409 (duplicate), 429, 5xx, and no connection all land here.
            ValidationMessage = result.ErrorMessage;
            return;
        }

        // The workout is saved. Now the photo, if the user changed it.
        ApiResult? photoResult = null;
        if (_newPhotoPath is not null)
            photoResult = await _api.UploadPhotoAsync(_workout.Id, _newPhotoPath);
        else if (_removeServerPhoto)
            photoResult = await _api.DeletePhotoAsync(_workout.Id);

        if (photoResult is { Success: false, IsNotFound: false })
        {
            if (photoResult.IsUnauthorized)
            {
                await SendToLoginAsync();
                return;
            }

            // Stay on the form: pressing Save again retries only the photo (the workout is unchanged).
            ValidationMessage = "The workout was saved, but the photo wasn't: "
                + (photoResult.Problem?.Detail ?? photoResult.ErrorMessage);
            return;
        }

        await _navigator.GoBackAsync();
    }

    private async Task SendToLoginAsync()
    {
        // Token expired or rejected. The form stays as it is, underneath the login page.
        await _tokens.ClearAsync();
        await _navigator.GoToAsync(nameof(Views.LoginPage),
            new Dictionary<string, object> { { "Message", "Your session ended. Please log in to save." } });
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        await _navigator.GoBackAsync();
    }
}
