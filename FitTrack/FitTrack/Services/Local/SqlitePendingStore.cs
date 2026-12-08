using FitTrack.Services.Offline;
using SQLite;

namespace FitTrack.Services.Local;

/// <summary>The queue of unsynced workouts, in the same SQLite file the other local repositories use.</summary>
public class SqlitePendingStore : IPendingStore
{
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private SQLiteAsyncConnection? _database;

    private async Task<SQLiteAsyncConnection> GetDatabaseAsync()
    {
        if (_database is not null)
            return _database;

        await _initGate.WaitAsync();
        try
        {
            if (_database is null)
            {
                var connection = new SQLiteAsyncConnection(Path.Combine(FileSystem.AppDataDirectory, "fittrack.db3"));
                await connection.CreateTableAsync<PendingWorkout>();
                _database = connection;
            }

            return _database;
        }
        finally
        {
            _initGate.Release();
        }
    }

    public async Task<List<PendingWorkout>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync();
        return await db.Table<PendingWorkout>().OrderBy(p => p.Id).ToListAsync();
    }

    public async Task<PendingWorkout?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync();
        return await db.Table<PendingWorkout>().Where(p => p.Id == id).FirstOrDefaultAsync();
    }

    public async Task<int> AddAsync(PendingWorkout item, CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync();
        await db.InsertAsync(item); // fills item.Id
        return item.Id;
    }

    public async Task UpdateAsync(PendingWorkout item, CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync();
        await db.UpdateAsync(item);
    }

    public async Task RemoveAsync(int id, CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync();
        await db.DeleteAsync<PendingWorkout>(id);
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync();
        return await db.Table<PendingWorkout>().CountAsync();
    }
}
