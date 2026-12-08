using FitTrack.Api.Models;
using FitTrack.Api.Photos;
using FitTrack.Api.Repositories;

namespace FitTrack.Tests;

/// <summary>
/// In-memory stand-in for the JSON/SQL repositories. Every method yields to the scheduler first
/// (Task.Yield), which is what makes a race between "check for a duplicate" and "save" actually
/// happen in a test, if the service does not protect it.
/// </summary>
public class InMemoryWorkoutRepository : IWorkoutRepository
{
    private readonly object _gate = new();
    private readonly List<Workout> _items = new();
    private int _nextId = 1;

    /// <summary>When true, AddAsync behaves like the SQL unique index rejecting a duplicate.</summary>
    public bool ThrowDuplicateOnAdd { get; set; }

    public int Count { get { lock (_gate) return _items.Count; } }

    public async Task<IReadOnlyList<Workout>> GetAllAsync(CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_gate) return _items.Select(w => w.Clone()).ToList();
    }

    public async Task<Workout?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_gate) return _items.FirstOrDefault(w => w.Id == id)?.Clone();
    }

    public async Task<Workout> AddAsync(Workout workout, CancellationToken cancellationToken)
    {
        await Task.Yield();
        if (ThrowDuplicateOnAdd)
            throw new DuplicateWorkoutException();

        lock (_gate)
        {
            var stored = workout.Clone();
            stored.Id = _nextId++;
            _items.Add(stored);
            return stored.Clone();
        }
    }

    public async Task<bool> UpdateAsync(Workout workout, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_gate)
        {
            var index = _items.FindIndex(w => w.Id == workout.Id);
            if (index < 0)
                return false;

            _items[index] = workout.Clone();
            return true;
        }
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_gate) return _items.RemoveAll(w => w.Id == id) > 0;
    }
}

public class InMemoryPhotoStorage : IPhotoStorage
{
    private readonly object _gate = new();
    private readonly Dictionary<string, byte[]> _files = new();

    public int Count { get { lock (_gate) return _files.Count; } }

    public bool Contains(string fileName) { lock (_gate) return _files.ContainsKey(fileName); }

    public Task<string> SaveAsync(byte[] data, string extension, CancellationToken cancellationToken)
    {
        var name = Guid.NewGuid().ToString("N") + extension;
        lock (_gate) _files[name] = data;
        return Task.FromResult(name);
    }

    public Task<byte[]?> ReadAsync(string fileName, CancellationToken cancellationToken)
    {
        lock (_gate) return Task.FromResult(_files.TryGetValue(fileName, out var data) ? data : null);
    }

    public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default)
    {
        lock (_gate) _files.Remove(fileName);
        return Task.CompletedTask;
    }
}
