using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FitTrack.Services.Interfaces;
using FitTrack.Services.Offline;

namespace FitTrack.ViewModels;

/// <summary>One row of the Pending sync screen.</summary>
public class PendingItemViewModel
{
    public PendingItemViewModel(PendingWorkout item)
    {
        Id = item.Id;
        Title = $"{item.ActivityType} - {item.DateLogged:MMM d, yyyy}";
        Detail = $"{item.DurationMinutes} min, {item.CaloriesBurned} cal"
            + (item.PhotoPath is null ? "" : ", with photo")
            + (item.ServerId is null ? "" : " (workout already sent, photo left)");
        IsRejected = item.Status == PendingStatus.Rejected;
        StatusText = IsRejected ? "Rejected" : item.Attempts == 0 ? "Waiting" : $"Waiting, tried {item.Attempts}x";
        Error = item.LastError;
    }

    public int Id { get; }
    public string Title { get; }
    public string Detail { get; }
    public string StatusText { get; }
    public bool IsRejected { get; }
    public string? Error { get; }
    public bool HasError => !string.IsNullOrEmpty(Error);
}

/// <summary>
/// Backs PendingSyncPage: the workouts saved on this device because the API was unreachable.
/// Nothing syncs by itself; the user decides when to retry, and can discard an item.
/// </summary>
public partial class PendingSyncViewModel : ObservableObject
{
    private readonly OfflineSyncService _offline;
    private readonly ITokenStore _tokens;
    private readonly IAppNavigator _navigator;

    public ObservableCollection<PendingItemViewModel> Items { get; } = new();

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string? statusMessage;

    public PendingSyncViewModel(OfflineSyncService offline, ITokenStore tokens, IAppNavigator navigator)
    {
        _offline = offline;
        _tokens = tokens;
        _navigator = navigator;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var pending = await _offline.GetPendingAsync();
            Items.Clear();
            foreach (var item in pending)
                Items.Add(new PendingItemViewModel(item));

            if (Items.Count == 0 && StatusMessage is null)
                StatusMessage = "Nothing is waiting to sync.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load pending items: {ex}");
            StatusMessage = "Couldn't read the waiting workouts.";
        }
    }

    [RelayCommand]
    private Task RetryAllAsync() => RunAsync(() => _offline.SyncAllAsync());

    [RelayCommand]
    private Task RetryAsync(PendingItemViewModel? item) =>
        item is null ? Task.CompletedTask : RunAsync(() => _offline.SyncOneAsync(item.Id));

    [RelayCommand]
    private async Task DiscardAsync(PendingItemViewModel? item)
    {
        if (item is null)
            return;

        var confirmed = await _navigator.ConfirmAsync(
            "Discard workout",
            $"Delete \"{item.Title}\" from this device? It will never be sent.",
            "Discard",
            "Keep");

        if (!confirmed)
            return;

        await _offline.DiscardAsync(item.Id);
        StatusMessage = null;
        await LoadAsync();
    }

    [RelayCommand]
    private Task CloseAsync() => _navigator.GoBackAsync();

    private async Task RunAsync(Func<Task<SyncSummary>> sync)
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            StatusMessage = null;

            var summary = await sync();
            await LoadAsync();

            if (summary.Stopped == SyncStop.NeedsLogin)
            {
                await _tokens.ClearAsync();
                await _navigator.GoToAsync(nameof(Views.LoginPage),
                    new Dictionary<string, object> { { "Message", "Please log in, then retry the sync." } });
                return;
            }

            StatusMessage = summary.Stopped == SyncStop.Unreachable
                ? $"Can't reach the API. Sent {summary.Synced}; {summary.Remaining} still waiting."
                : summary.Remaining == 0
                    ? $"All done. Sent {summary.Synced}."
                    : $"Sent {summary.Synced}; {summary.Remaining} still waiting (see the reasons below).";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Sync failed: {ex}");
            StatusMessage = "Sync failed. Try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
