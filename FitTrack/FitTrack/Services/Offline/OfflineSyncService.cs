using FitTrack.Models;
using FitTrack.Services.Api;
using FitTrack.Services.Interfaces;

namespace FitTrack.Services.Offline;

public enum SaveOutcome
{
    /// <summary>The API has the workout (and its photo, if any).</summary>
    Saved,

    /// <summary>The API could not be reached; the workout is kept on this device until it is synced.</summary>
    Queued,

    /// <summary>The API answered and refused it (validation, duplicate). Nothing was queued; the form shows the reason.</summary>
    Rejected,

    /// <summary>The token is missing or expired. Nothing was saved or queued; log in and save again.</summary>
    Unauthorized,

    /// <summary>The API answered with a server error. Nothing was queued.</summary>
    ServerProblem
}

public record SaveResult(SaveOutcome Outcome, string? Message = null);

public enum SyncStop
{
    None,

    /// <summary>The API could not be reached, so the run stopped. Items stay queued.</summary>
    Unreachable,

    /// <summary>The token is missing or expired, so the run stopped. Log in, then retry.</summary>
    NeedsLogin
}

/// <param name="Synced">Items fully sent and removed from the queue.</param>
/// <param name="Remaining">Items still in the queue afterwards.</param>
public record SyncSummary(int Synced, int Remaining, SyncStop Stopped);

/// <summary>
/// The offline workflow in one place, with no UI and no MAUI types:
///  1. CreateAsync: try the API; if it cannot be reached, keep the workout (and a copy of its photo) in the queue.
///  2. SyncAllAsync / SyncOneAsync: the user's explicit "Retry". Creates each workout through the API, then uploads its photo.
///  3. DiscardAsync: the user gives up on a queued item.
/// Each queued item remembers how far it got (ServerId), so a retry never creates a workout twice.
/// </summary>
public class OfflineSyncService
{
    private readonly IWorkoutApiClient _api;
    private readonly IPendingStore _store;
    private readonly IPendingPhotoFiles _files;

    public OfflineSyncService(IWorkoutApiClient api, IPendingStore store, IPendingPhotoFiles files)
    {
        _api = api;
        _store = store;
        _files = files;
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken = default) =>
        _store.CountAsync(cancellationToken);

    public Task<List<PendingWorkout>> GetPendingAsync(CancellationToken cancellationToken = default) =>
        _store.GetAllAsync(cancellationToken);

    /// <summary>Saves a NEW workout through the API, or queues it when the API cannot be reached.</summary>
    public async Task<SaveResult> CreateAsync(Workout workout, string? photoPath, CancellationToken cancellationToken = default)
    {
        var created = await _api.CreateAsync(workout, cancellationToken);

        if (created.IsNetworkError)
        {
            await EnqueueAsync(workout, photoPath, serverId: null, cancellationToken);
            return new SaveResult(
                SaveOutcome.Queued,
                "The API can't be reached, so this workout was saved on this device. Open Pending sync to send it when the API is back.");
        }

        if (created.IsUnauthorized)
            return new SaveResult(SaveOutcome.Unauthorized, created.ErrorMessage);

        if (!created.Success)
        {
            return new SaveResult(
                created.StatusCode >= 500 ? SaveOutcome.ServerProblem : SaveOutcome.Rejected,
                created.ErrorMessage);
        }

        if (string.IsNullOrEmpty(photoPath))
            return new SaveResult(SaveOutcome.Saved);

        // The workout exists now. From here on, never create it again: only the photo may be pending.
        var serverId = created.Value!.Id;
        var upload = await _api.UploadPhotoAsync(serverId, photoPath, cancellationToken);

        if (upload.Success)
            return new SaveResult(SaveOutcome.Saved);

        if (upload.IsNetworkError || upload.IsUnauthorized)
        {
            await EnqueueAsync(workout, photoPath, serverId, cancellationToken);
            return new SaveResult(
                SaveOutcome.Queued,
                "The workout was saved, but its photo could not be uploaded yet. Open Pending sync to send the photo.");
        }

        // The API looked at the photo and refused it (wrong type, too large): keep the workout, drop the photo.
        return new SaveResult(
            SaveOutcome.Saved,
            "The workout was saved, but the photo was not accepted: " + (upload.Problem?.Detail ?? upload.ErrorMessage));
    }

    /// <summary>Retry everything in the queue, oldest first. Stops at the first sign that the API is down or the login ended.</summary>
    public async Task<SyncSummary> SyncAllAsync(CancellationToken cancellationToken = default)
    {
        var synced = 0;
        var stopped = SyncStop.None;

        foreach (var item in (await _store.GetAllAsync(cancellationToken)).OrderBy(i => i.Id))
        {
            var result = await SyncItemAsync(item, cancellationToken);

            if (result == ItemResult.Synced)
                synced++;

            if (result == ItemResult.Unreachable)
            {
                stopped = SyncStop.Unreachable;
                break;
            }

            if (result == ItemResult.NeedsLogin)
            {
                stopped = SyncStop.NeedsLogin;
                break;
            }
        }

        return new SyncSummary(synced, await _store.CountAsync(cancellationToken), stopped);
    }

    /// <summary>Retry one queued item.</summary>
    public async Task<SyncSummary> SyncOneAsync(int id, CancellationToken cancellationToken = default)
    {
        var item = await _store.GetAsync(id, cancellationToken);
        var synced = 0;
        var stopped = SyncStop.None;

        if (item is not null)
        {
            var result = await SyncItemAsync(item, cancellationToken);
            if (result == ItemResult.Synced) synced = 1;
            if (result == ItemResult.Unreachable) stopped = SyncStop.Unreachable;
            if (result == ItemResult.NeedsLogin) stopped = SyncStop.NeedsLogin;
        }

        return new SyncSummary(synced, await _store.CountAsync(cancellationToken), stopped);
    }

    /// <summary>The user gives up on a queued workout: it and its photo copy are deleted.</summary>
    public async Task DiscardAsync(int id, CancellationToken cancellationToken = default)
    {
        var item = await _store.GetAsync(id, cancellationToken);
        if (item is null)
            return;

        if (!string.IsNullOrEmpty(item.PhotoPath))
            _files.Delete(item.PhotoPath);

        await _store.RemoveAsync(id, cancellationToken);
    }

    private enum ItemResult { Synced, Waiting, Rejected, Unreachable, NeedsLogin }

    private async Task EnqueueAsync(Workout workout, string? photoPath, int? serverId, CancellationToken cancellationToken)
    {
        var keptPhoto = string.IsNullOrEmpty(photoPath)
            ? null
            : await _files.CopyIntoQueueAsync(photoPath, cancellationToken);

        await _store.AddAsync(PendingWorkout.From(workout, keptPhoto, serverId), cancellationToken);
    }

    private async Task<ItemResult> SyncItemAsync(PendingWorkout item, CancellationToken cancellationToken)
    {
        item.Attempts++;

        // Step 1: the workout itself (skipped when an earlier attempt already created it).
        if (item.ServerId is null)
        {
            var created = await _api.CreateAsync(item.ToWorkout(), cancellationToken);

            if (created.IsNetworkError)
                return ItemResult.Unreachable;

            if (created.IsUnauthorized)
                return ItemResult.NeedsLogin;

            if (!created.Success)
            {
                // 4xx (except "too many requests"): the API looked at it and said no. 5xx and 429: try again later.
                var refused = created.StatusCode is >= 400 and < 500 and not 429;
                item.Status = refused ? PendingStatus.Rejected : PendingStatus.Waiting;
                item.LastError = created.ErrorMessage;
                await _store.UpdateAsync(item, cancellationToken);
                return refused ? ItemResult.Rejected : ItemResult.Waiting;
            }

            item.ServerId = created.Value!.Id;
            item.Status = PendingStatus.Waiting;
            item.LastError = null;
            await _store.UpdateAsync(item, cancellationToken);
        }

        // Step 2: the photo, if there is one.
        var photoPath = item.PhotoPath;
        if (!string.IsNullOrEmpty(photoPath) && _files.Exists(photoPath))
        {
            var upload = await _api.UploadPhotoAsync(item.ServerId!.Value, photoPath, cancellationToken);

            if (upload.IsNetworkError)
                return ItemResult.Unreachable;

            if (upload.IsUnauthorized)
                return ItemResult.NeedsLogin;

            if (!upload.Success && (upload.StatusCode == 429 || upload.StatusCode >= 500))
            {
                item.Status = PendingStatus.Waiting;
                item.LastError = upload.ErrorMessage;
                await _store.UpdateAsync(item, cancellationToken);
                return ItemResult.Waiting;
            }

            // Success, or the API refused the photo for good (wrong type, too large). Either way the
            // workout is saved, so the item is finished.
        }

        await _store.RemoveAsync(item.Id, cancellationToken);
        if (!string.IsNullOrEmpty(photoPath))
            _files.Delete(photoPath);

        return ItemResult.Synced;
    }
}
