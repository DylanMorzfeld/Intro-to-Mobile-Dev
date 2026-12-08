using FitTrack.Models;
using FitTrack.Services.Api;

namespace FitTrack.Services.Interfaces;

/// <summary>
/// Every workout read and write goes through the API with this interface. The app never opens
/// a SQL connection itself; the API is the only thing that talks to SQL Server.
/// </summary>
public interface IWorkoutApiClient
{
    Task<ApiResult<List<Workout>>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ApiResult<Workout>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<ApiResult<Workout>> CreateAsync(Workout workout, CancellationToken cancellationToken = default);
    Task<ApiResult> UpdateAsync(Workout workout, CancellationToken cancellationToken = default);
    Task<ApiResult> DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Uploads (or replaces) the workout's photo from a file on this device.</summary>
    Task<ApiResult> UploadPhotoAsync(int workoutId, string filePath, CancellationToken cancellationToken = default);

    /// <summary>Downloads the workout's photo bytes. 404 when it has none.</summary>
    Task<ApiResult<byte[]>> GetPhotoAsync(int workoutId, CancellationToken cancellationToken = default);

    Task<ApiResult> DeletePhotoAsync(int workoutId, CancellationToken cancellationToken = default);
}
