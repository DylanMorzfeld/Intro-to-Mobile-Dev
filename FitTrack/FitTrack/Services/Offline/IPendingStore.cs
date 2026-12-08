namespace FitTrack.Services.Offline;

/// <summary>Where queued workouts are kept between app runs (SQLite on the device).</summary>
public interface IPendingStore
{
    Task<List<PendingWorkout>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<PendingWorkout?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Saves a new item and returns its Id.</summary>
    Task<int> AddAsync(PendingWorkout item, CancellationToken cancellationToken = default);

    Task UpdateAsync(PendingWorkout item, CancellationToken cancellationToken = default);

    Task RemoveAsync(int id, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}
