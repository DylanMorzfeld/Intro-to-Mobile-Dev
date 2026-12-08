using FitTrack.Api.DTOs;
using FitTrack.Api.Models;

namespace FitTrack.Tests;

public static class TestData
{
    public static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };
    public static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4 };
    public static readonly byte[] NotAnImage = System.Text.Encoding.UTF8.GetBytes("this is plain text, not a picture");

    public static WorkoutRequest Request(
        DateOnly? date = null,
        WorkoutType type = WorkoutType.Running,
        int duration = 30) => new()
    {
        Date = date ?? new DateOnly(2031, 1, 15),
        Type = type,
        DurationMinutes = duration,
        CaloriesBurned = 300,
        Intensity = IntensityLevel.Moderate,
        Notes = "unit test"
    };
}
