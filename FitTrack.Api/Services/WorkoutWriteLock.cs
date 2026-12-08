namespace FitTrack.Api.Services;

/// <summary>
/// The one critical section for every change to a workout (create, update, delete, photo).
/// Each of those reads the current record and then writes it back; sharing one lock means two
/// requests can never interleave and lose each other's change, and the duplicate-per-day check
/// and its write always happen together. static because services are created per request.
/// </summary>
public static class WorkoutWriteLock
{
    public static readonly SemaphoreSlim Instance = new(1, 1);
}
