using FitTrack.Models;
using SQLite;

namespace FitTrack.Services.Offline;

public enum PendingStatus
{
    /// <summary>Waiting for the API to be reachable.</summary>
    Waiting,

    /// <summary>The API answered and refused it (for example a duplicate). Stays until retried or discarded.</summary>
    Rejected
}

/// <summary>
/// A workout saved on this device because the API could not be reached when the user pressed Save.
/// ServerId is set once the API has created the workout, so a retry never creates it twice.
/// PhotoPath points to a private copy of the photo inside the app's data folder.
/// </summary>
public class PendingWorkout
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    public DateTime QueuedLocal { get; set; } = DateTime.Now;

    public ActivityType ActivityType { get; set; }
    public DateTime DateLogged { get; set; }
    public int DurationMinutes { get; set; }
    public int CaloriesBurned { get; set; }
    public IntensityLevel Intensity { get; set; }
    public string? Notes { get; set; }
    public bool IsRecurring { get; set; }
    public bool IsCompleted { get; set; }

    public string? PhotoPath { get; set; }

    public int? ServerId { get; set; }

    public PendingStatus Status { get; set; } = PendingStatus.Waiting;

    public string? LastError { get; set; }

    public int Attempts { get; set; }

    public static PendingWorkout From(Workout workout, string? photoPath, int? serverId) => new()
    {
        ActivityType = workout.ActivityType,
        DateLogged = workout.DateLogged,
        DurationMinutes = workout.DurationMinutes,
        CaloriesBurned = workout.CaloriesBurned,
        Intensity = workout.Intensity,
        Notes = workout.Notes,
        IsRecurring = workout.IsRecurring,
        IsCompleted = workout.IsCompleted,
        PhotoPath = photoPath,
        ServerId = serverId
    };

    public Workout ToWorkout() => new()
    {
        ActivityType = ActivityType,
        DateLogged = DateLogged,
        DurationMinutes = DurationMinutes,
        CaloriesBurned = CaloriesBurned,
        Intensity = Intensity,
        Notes = Notes,
        IsRecurring = IsRecurring,
        IsCompleted = IsCompleted
    };
}
