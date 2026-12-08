using FitTrack.Api.Models;
using FitTrack.Api.Repositories;
using FitTrack.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace FitTrack.Tests;

/// <summary>Business rules of WorkoutService, with the storage replaced by in-memory fakes.</summary>
public class WorkoutServiceTests
{
    private readonly InMemoryWorkoutRepository _repository = new();
    private readonly InMemoryPhotoStorage _storage = new();
    private readonly WorkoutService _service;
    private readonly WorkoutPhotoService _photos;

    public WorkoutServiceTests()
    {
        _service = new WorkoutService(_repository, _storage, NullLogger<WorkoutService>.Instance);
        _photos = new WorkoutPhotoService(_repository, _storage, NullLogger<WorkoutPhotoService>.Instance);
    }

    [Fact]
    public async Task Create_ValidRequest_ReturnsSuccessWithServerAssignedFields()
    {
        var result = await _service.CreateAsync(TestData.Request(), default);

        Assert.Equal(ServiceOutcome.Success, result.Outcome);
        Assert.NotNull(result.Workout);
        Assert.True(result.Workout!.Id > 0);
        Assert.True(result.Workout.CreatedUtc > DateTime.UtcNow.AddMinutes(-1));
        Assert.False(result.Workout.HasPhoto);
    }

    [Fact]
    public async Task Create_SameTypeOnSameDate_IsDuplicate()
    {
        await _service.CreateAsync(TestData.Request(), default);

        var second = await _service.CreateAsync(TestData.Request(duration: 99), default);

        Assert.Equal(ServiceOutcome.Duplicate, second.Outcome);
        Assert.Equal(1, _repository.Count);
    }

    [Fact]
    public async Task Create_DifferentTypeOnSameDate_IsAllowed()
    {
        await _service.CreateAsync(TestData.Request(type: WorkoutType.Running), default);

        var second = await _service.CreateAsync(TestData.Request(type: WorkoutType.Yoga), default);

        Assert.Equal(ServiceOutcome.Success, second.Outcome);
    }

    [Fact]
    public async Task Create_SameTypeOnDifferentDate_IsAllowed()
    {
        await _service.CreateAsync(TestData.Request(date: new DateOnly(2031, 1, 15)), default);

        var second = await _service.CreateAsync(TestData.Request(date: new DateOnly(2031, 1, 16)), default);

        Assert.Equal(ServiceOutcome.Success, second.Outcome);
    }

    [Fact]
    public async Task Create_WhenTheDatabaseRejectsTheDuplicate_ReturnsDuplicateInsteadOfFailing()
    {
        // The SQL unique index is the backstop. Its error must become the normal 409 outcome.
        _repository.ThrowDuplicateOnAdd = true;

        var result = await _service.CreateAsync(TestData.Request(), default);

        Assert.Equal(ServiceOutcome.Duplicate, result.Outcome);
    }

    [Fact]
    public async Task Create_ManySimultaneousIdenticalRequests_OnlyOneSucceeds()
    {
        // The bug an earlier review found: 60 identical POSTs at once created several duplicates,
        // because "check for a duplicate" and "save" were separate steps. The shared lock fixes it.
        var attempts = Enumerable.Range(0, 50)
            .Select(_ => Task.Run(() => _service.CreateAsync(TestData.Request(), default)))
            .ToArray();

        var results = await Task.WhenAll(attempts);

        Assert.Equal(1, results.Count(r => r.Outcome == ServiceOutcome.Success));
        Assert.Equal(49, results.Count(r => r.Outcome == ServiceOutcome.Duplicate));
        Assert.Equal(1, _repository.Count);
    }

    [Fact]
    public async Task Update_ToItsOwnDateAndType_IsAllowed()
    {
        var created = (await _service.CreateAsync(TestData.Request(), default)).Workout!;

        var result = await _service.UpdateAsync(created.Id, TestData.Request(duration: 45), default);

        Assert.Equal(ServiceOutcome.Success, result.Outcome);
        Assert.Equal(45, (await _service.GetByIdAsync(created.Id, default))!.DurationMinutes);
    }

    [Fact]
    public async Task Update_ToAnotherWorkoutsDateAndType_IsDuplicate()
    {
        await _service.CreateAsync(TestData.Request(type: WorkoutType.Running), default);
        var other = (await _service.CreateAsync(TestData.Request(type: WorkoutType.Walking), default)).Workout!;

        var result = await _service.UpdateAsync(other.Id, TestData.Request(type: WorkoutType.Running), default);

        Assert.Equal(ServiceOutcome.Duplicate, result.Outcome);
    }

    [Fact]
    public async Task Update_UnknownId_IsNotFound()
    {
        var result = await _service.UpdateAsync(12345, TestData.Request(), default);

        Assert.Equal(ServiceOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task Update_KeepsTheExistingPhoto()
    {
        var created = (await _service.CreateAsync(TestData.Request(), default)).Workout!;
        await _photos.SetAsync(created.Id, new MemoryStream(TestData.Png), TestData.Png.Length, default);

        await _service.UpdateAsync(created.Id, TestData.Request(duration: 50), default);

        Assert.True((await _service.GetByIdAsync(created.Id, default))!.HasPhoto);
    }

    [Fact]
    public async Task Delete_RemovesTheWorkoutAndItsPhotoFile()
    {
        var created = (await _service.CreateAsync(TestData.Request(), default)).Workout!;
        await _photos.SetAsync(created.Id, new MemoryStream(TestData.Png), TestData.Png.Length, default);
        Assert.Equal(1, _storage.Count);

        var outcome = await _service.DeleteAsync(created.Id, default);

        Assert.Equal(ServiceOutcome.Success, outcome);
        Assert.Equal(0, _repository.Count);
        Assert.Equal(0, _storage.Count);
    }

    [Fact]
    public async Task Delete_UnknownId_IsNotFound()
    {
        Assert.Equal(ServiceOutcome.NotFound, await _service.DeleteAsync(777, default));
    }

    [Fact]
    public async Task GetAll_FilterByType_ReturnsOnlyThatType()
    {
        await _service.CreateAsync(TestData.Request(type: WorkoutType.Running), default);
        await _service.CreateAsync(TestData.Request(type: WorkoutType.Yoga), default);

        var running = await _service.GetAllAsync(WorkoutType.Running, default);

        Assert.Single(running);
        Assert.All(running, w => Assert.Equal(WorkoutType.Running, w.Type));
    }
}
