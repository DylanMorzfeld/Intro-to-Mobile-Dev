using System.Net;
using FitTrack.Models;
using FitTrack.Services.Api;
using FitTrack.Services.Interfaces;
using FitTrack.Services.Offline;

namespace FitTrack.Tests;

// These tests run the app's real offline code (OfflineSyncService) against fakes:
// a scripted API, an in-memory queue, and a fake photo folder. No device, no network.

internal class FakeApi : IWorkoutApiClient
{
    public Func<ApiResult<Workout>> OnCreate = () => ApiResult<Workout>.Ok(HttpStatusCode.Created, new Workout { Id = 100 });
    public Func<ApiResult> OnUpload = () => ApiResult.Ok(HttpStatusCode.NoContent);

    public int CreateCalls;
    public int UploadCalls;
    public List<int> UploadedTo = new();

    public Task<ApiResult<Workout>> CreateAsync(Workout workout, CancellationToken cancellationToken = default)
    {
        CreateCalls++;
        return Task.FromResult(OnCreate());
    }

    public Task<ApiResult> UploadPhotoAsync(int workoutId, string filePath, CancellationToken cancellationToken = default)
    {
        UploadCalls++;
        UploadedTo.Add(workoutId);
        return Task.FromResult(OnUpload());
    }

    public static ApiResult<Workout> CreateFailure(int status) =>
        status == 0 ? ApiResult<Workout>.NetworkFailure() : ApiResult<Workout>.Fail((HttpStatusCode)status, null);

    public static ApiResult UploadFailure(int status) =>
        status == 0 ? ApiResult.NetworkFailure() : ApiResult.Fail((HttpStatusCode)status, null);

    public Task<ApiResult<List<Workout>>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<ApiResult<Workout>> GetByIdAsync(int id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<ApiResult> UpdateAsync(Workout workout, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<ApiResult> DeleteAsync(int id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<ApiResult<byte[]>> GetPhotoAsync(int workoutId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<ApiResult> DeletePhotoAsync(int workoutId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

internal class FakePendingStore : IPendingStore
{
    private readonly List<PendingWorkout> _items = new();
    private int _nextId = 1;

    public IReadOnlyList<PendingWorkout> Items => _items;

    public Task<List<PendingWorkout>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.ToList());

    public Task<PendingWorkout?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(i => i.Id == id));

    public Task<int> AddAsync(PendingWorkout item, CancellationToken cancellationToken = default)
    {
        item.Id = _nextId++;
        _items.Add(item);
        return Task.FromResult(item.Id);
    }

    public Task UpdateAsync(PendingWorkout item, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RemoveAsync(int id, CancellationToken cancellationToken = default)
    {
        _items.RemoveAll(i => i.Id == id);
        return Task.CompletedTask;
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(_items.Count);
}

internal class FakePhotoFiles : IPendingPhotoFiles
{
    public HashSet<string> Files { get; } = new();
    private int _n;

    public Task<string> CopyIntoQueueAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        var path = $"queue/{++_n}.jpg";
        Files.Add(path);
        return Task.FromResult(path);
    }

    public bool Exists(string path) => Files.Contains(path);

    public void Delete(string path) => Files.Remove(path);
}

public class OfflineSyncTests
{
    private readonly FakeApi _api = new();
    private readonly FakePendingStore _store = new();
    private readonly FakePhotoFiles _files = new();
    private readonly OfflineSyncService _sut;

    public OfflineSyncTests()
    {
        _sut = new OfflineSyncService(_api, _store, _files);
    }

    private static Workout NewWorkout() => new()
    {
        ActivityType = ActivityType.Running,
        DateLogged = new DateTime(2030, 1, 15),
        DurationMinutes = 30,
        CaloriesBurned = 200,
        Notes = "morning run"
    };

    // ---- saving

    [Fact]
    public async Task Online_save_goes_to_the_api_and_queues_nothing()
    {
        var result = await _sut.CreateAsync(NewWorkout(), null);

        Assert.Equal(SaveOutcome.Saved, result.Outcome);
        Assert.Equal(0, await _sut.CountPendingAsync());
    }

    [Fact]
    public async Task Online_save_with_photo_uploads_it_to_the_new_workout()
    {
        var result = await _sut.CreateAsync(NewWorkout(), "cache/p.jpg");

        Assert.Equal(SaveOutcome.Saved, result.Outcome);
        Assert.Equal(new[] { 100 }, _api.UploadedTo);
        Assert.Equal(0, await _sut.CountPendingAsync());
    }

    [Fact]
    public async Task Offline_save_is_queued_with_a_private_copy_of_the_photo()
    {
        _api.OnCreate = () => FakeApi.CreateFailure(0);

        var result = await _sut.CreateAsync(NewWorkout(), "cache/p.jpg");

        Assert.Equal(SaveOutcome.Queued, result.Outcome);
        var item = Assert.Single(_store.Items);
        Assert.Equal(PendingStatus.Waiting, item.Status);
        Assert.Null(item.ServerId);
        Assert.NotNull(item.PhotoPath);
        Assert.NotEqual("cache/p.jpg", item.PhotoPath);
        Assert.Contains(item.PhotoPath!, _files.Files);
        Assert.Equal(0, _api.UploadCalls);
    }

    [Fact]
    public async Task Validation_error_is_shown_not_queued()
    {
        _api.OnCreate = () => FakeApi.CreateFailure(400);

        var result = await _sut.CreateAsync(NewWorkout(), null);

        Assert.Equal(SaveOutcome.Rejected, result.Outcome);
        Assert.Equal(0, await _sut.CountPendingAsync());
    }

    [Fact]
    public async Task Duplicate_is_shown_not_queued()
    {
        _api.OnCreate = () => FakeApi.CreateFailure(409);

        var result = await _sut.CreateAsync(NewWorkout(), null);

        Assert.Equal(SaveOutcome.Rejected, result.Outcome);
        Assert.Equal(0, await _sut.CountPendingAsync());
    }

    [Fact]
    public async Task Expired_login_is_reported_and_nothing_is_queued()
    {
        _api.OnCreate = () => FakeApi.CreateFailure(401);

        var result = await _sut.CreateAsync(NewWorkout(), null);

        Assert.Equal(SaveOutcome.Unauthorized, result.Outcome);
        Assert.Equal(0, await _sut.CountPendingAsync());
    }

    [Fact]
    public async Task Server_error_is_reported_and_nothing_is_queued()
    {
        _api.OnCreate = () => FakeApi.CreateFailure(500);

        var result = await _sut.CreateAsync(NewWorkout(), null);

        Assert.Equal(SaveOutcome.ServerProblem, result.Outcome);
        Assert.Equal(0, await _sut.CountPendingAsync());
    }

    [Fact]
    public async Task Workout_saved_but_photo_upload_unreachable_queues_only_the_photo()
    {
        _api.OnUpload = () => FakeApi.UploadFailure(0);

        var result = await _sut.CreateAsync(NewWorkout(), "cache/p.jpg");

        Assert.Equal(SaveOutcome.Queued, result.Outcome);
        var item = Assert.Single(_store.Items);
        Assert.Equal(100, item.ServerId);
    }

    [Fact]
    public async Task Photo_the_api_refuses_does_not_lose_the_workout()
    {
        _api.OnUpload = () => FakeApi.UploadFailure(415);

        var result = await _sut.CreateAsync(NewWorkout(), "cache/p.jpg");

        Assert.Equal(SaveOutcome.Saved, result.Outcome);
        Assert.False(string.IsNullOrEmpty(result.Message));
        Assert.Equal(0, await _sut.CountPendingAsync());
    }

    // ---- syncing

    private async Task QueueOneOffline(string? photo = "cache/p.jpg")
    {
        _api.OnCreate = () => FakeApi.CreateFailure(0);
        await _sut.CreateAsync(NewWorkout(), photo);
        _api.CreateCalls = 0;
        _api.OnCreate = () => ApiResult<Workout>.Ok(HttpStatusCode.Created, new Workout { Id = 100 });
    }

    [Fact]
    public async Task Sync_sends_the_workout_then_the_photo_and_cleans_up()
    {
        await QueueOneOffline();
        var queuedPhoto = _store.Items[0].PhotoPath!;

        var summary = await _sut.SyncAllAsync();

        Assert.Equal(1, summary.Synced);
        Assert.Equal(0, summary.Remaining);
        Assert.Equal(SyncStop.None, summary.Stopped);
        Assert.Equal(1, _api.CreateCalls);
        Assert.Equal(new[] { 100 }, _api.UploadedTo);
        Assert.DoesNotContain(queuedPhoto, _files.Files);
    }

    [Fact]
    public async Task Sync_while_still_offline_keeps_everything()
    {
        await QueueOneOffline();
        _api.OnCreate = () => FakeApi.CreateFailure(0);

        var summary = await _sut.SyncAllAsync();

        Assert.Equal(0, summary.Synced);
        Assert.Equal(1, summary.Remaining);
        Assert.Equal(SyncStop.Unreachable, summary.Stopped);
        Assert.Single(_files.Files);
    }

    [Fact]
    public async Task Sync_with_expired_login_stops_and_keeps_items()
    {
        await QueueOneOffline();
        _api.OnCreate = () => FakeApi.CreateFailure(401);

        var summary = await _sut.SyncAllAsync();

        Assert.Equal(SyncStop.NeedsLogin, summary.Stopped);
        Assert.Equal(1, summary.Remaining);
    }

    [Fact]
    public async Task Rejected_item_stays_with_the_reason_until_discarded()
    {
        await QueueOneOffline();
        _api.OnCreate = () => FakeApi.CreateFailure(409);

        var summary = await _sut.SyncAllAsync();

        Assert.Equal(0, summary.Synced);
        Assert.Equal(1, summary.Remaining);
        var item = Assert.Single(_store.Items);
        Assert.Equal(PendingStatus.Rejected, item.Status);
        Assert.False(string.IsNullOrEmpty(item.LastError));
        Assert.Single(_files.Files); // photo kept, so Retry still has it

        await _sut.DiscardAsync(item.Id);

        Assert.Empty(_store.Items);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task Server_error_leaves_the_item_waiting_not_rejected()
    {
        await QueueOneOffline();
        _api.OnCreate = () => FakeApi.CreateFailure(503);

        await _sut.SyncAllAsync();

        Assert.Equal(PendingStatus.Waiting, _store.Items[0].Status);
    }

    [Fact]
    public async Task Retry_after_photo_failure_never_creates_the_workout_twice()
    {
        await QueueOneOffline();

        // First sync: the workout is created, then the connection drops during the photo upload.
        _api.OnUpload = () => FakeApi.UploadFailure(0);
        var first = await _sut.SyncAllAsync();
        Assert.Equal(0, first.Synced);
        Assert.Equal(100, _store.Items[0].ServerId);

        // Second sync: only the photo is sent.
        _api.OnUpload = () => ApiResult.Ok(HttpStatusCode.NoContent);
        var second = await _sut.SyncAllAsync();

        Assert.Equal(1, second.Synced);
        Assert.Equal(1, _api.CreateCalls);
        Assert.Equal(0, second.Remaining);
    }

    [Fact]
    public async Task Item_without_a_photo_syncs_with_one_call()
    {
        await QueueOneOffline(photo: null);

        var summary = await _sut.SyncAllAsync();

        Assert.Equal(1, summary.Synced);
        Assert.Equal(0, _api.UploadCalls);
    }

    [Fact]
    public async Task Discard_removes_the_item_and_its_photo()
    {
        await QueueOneOffline();

        await _sut.DiscardAsync(_store.Items[0].Id);

        Assert.Empty(_store.Items);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task Retry_one_only_touches_that_item()
    {
        await QueueOneOffline(photo: null);
        _api.OnCreate = () => FakeApi.CreateFailure(0);
        await _sut.CreateAsync(NewWorkout(), null);
        _api.OnCreate = () => ApiResult<Workout>.Ok(HttpStatusCode.Created, new Workout { Id = 100 });
        var firstId = _store.Items[0].Id;

        var summary = await _sut.SyncOneAsync(firstId);

        Assert.Equal(1, summary.Synced);
        Assert.Equal(1, summary.Remaining);
    }
}
