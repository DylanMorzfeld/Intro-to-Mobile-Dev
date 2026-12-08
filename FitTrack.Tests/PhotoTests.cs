using FitTrack.Api.Photos;
using FitTrack.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace FitTrack.Tests;

public class PhotoValidatorTests
{
    [Fact]
    public void Detect_Jpeg_IsRecognizedByItsFirstBytes()
    {
        var kind = PhotoValidator.Detect(TestData.Jpeg);

        Assert.NotNull(kind);
        Assert.Equal(".jpg", kind!.Extension);
        Assert.Equal("image/jpeg", kind.ContentType);
    }

    [Fact]
    public void Detect_Png_IsRecognizedByItsSignature()
    {
        var kind = PhotoValidator.Detect(TestData.Png);

        Assert.NotNull(kind);
        Assert.Equal(".png", kind!.Extension);
        Assert.Equal("image/png", kind.ContentType);
    }

    [Fact]
    public void Detect_PlainText_IsRejected()
    {
        Assert.Null(PhotoValidator.Detect(TestData.NotAnImage));
    }

    [Fact]
    public void Detect_TooShortOrEmpty_IsRejected()
    {
        Assert.Null(PhotoValidator.Detect(Array.Empty<byte>()));
        Assert.Null(PhotoValidator.Detect(new byte[] { 0xFF, 0xD8 }));
    }

    [Fact]
    public void Detect_Gif_IsRejected()
    {
        var gif = System.Text.Encoding.ASCII.GetBytes("GIF89a....");
        Assert.Null(PhotoValidator.Detect(gif));
    }

    [Theory]
    [InlineData("abc.png", "image/png")]
    [InlineData("abc.PNG", "image/png")]
    [InlineData("abc.jpg", "image/jpeg")]
    public void ContentTypeFor_UsesTheStoredExtension(string fileName, string expected)
    {
        Assert.Equal(expected, PhotoValidator.ContentTypeFor(fileName));
    }
}

public class WorkoutPhotoServiceTests
{
    private readonly InMemoryWorkoutRepository _repository = new();
    private readonly InMemoryPhotoStorage _storage = new();
    private readonly WorkoutService _workouts;
    private readonly WorkoutPhotoService _photos;

    public WorkoutPhotoServiceTests()
    {
        _workouts = new WorkoutService(_repository, _storage, NullLogger<WorkoutService>.Instance);
        _photos = new WorkoutPhotoService(_repository, _storage, NullLogger<WorkoutPhotoService>.Instance);
    }

    private async Task<int> NewWorkoutAsync() =>
        (await _workouts.CreateAsync(TestData.Request(), default)).Workout!.Id;

    private static MemoryStream Stream(byte[] bytes) => new(bytes);

    [Fact]
    public async Task Set_ValidPng_IsStoredAndFlaggedOnTheWorkout()
    {
        var id = await NewWorkoutAsync();

        var outcome = await _photos.SetAsync(id, Stream(TestData.Png), TestData.Png.Length, default);

        Assert.Equal(PhotoOutcome.Success, outcome);
        Assert.True((await _workouts.GetByIdAsync(id, default))!.HasPhoto);
        var photo = await _photos.GetAsync(id, default);
        Assert.NotNull(photo);
        Assert.Equal("image/png", photo!.ContentType);
        Assert.Equal(TestData.Png, photo.Data);
    }

    [Fact]
    public async Task Set_Replacement_DeletesTheOldFile()
    {
        var id = await NewWorkoutAsync();
        await _photos.SetAsync(id, Stream(TestData.Png), TestData.Png.Length, default);

        await _photos.SetAsync(id, Stream(TestData.Jpeg), TestData.Jpeg.Length, default);

        Assert.Equal(1, _storage.Count);
        Assert.Equal("image/jpeg", (await _photos.GetAsync(id, default))!.ContentType);
    }

    [Fact]
    public async Task Set_NotAnImage_IsRejectedAndNothingIsStored()
    {
        var id = await NewWorkoutAsync();

        var outcome = await _photos.SetAsync(id, Stream(TestData.NotAnImage), TestData.NotAnImage.Length, default);

        Assert.Equal(PhotoOutcome.UnsupportedType, outcome);
        Assert.Equal(0, _storage.Count);
        Assert.False((await _workouts.GetByIdAsync(id, default))!.HasPhoto);
    }

    [Fact]
    public async Task Set_EmptyFile_IsRejected()
    {
        var id = await NewWorkoutAsync();

        Assert.Equal(PhotoOutcome.Empty, await _photos.SetAsync(id, Stream(Array.Empty<byte>()), 0, default));
    }

    [Fact]
    public async Task Set_DeclaredLengthOverTheLimit_IsTooLarge()
    {
        var id = await NewWorkoutAsync();

        var outcome = await _photos.SetAsync(id, Stream(TestData.Png), PhotoValidator.MaxBytes + 1, default);

        Assert.Equal(PhotoOutcome.TooLarge, outcome);
    }

    [Fact]
    public async Task Set_StreamLongerThanItsDeclaredLength_IsStillTooLarge()
    {
        // A client can lie about the length. The service counts the bytes it actually reads.
        var id = await NewWorkoutAsync();
        var big = new byte[PhotoValidator.MaxBytes + 10];
        Array.Copy(TestData.Png, big, TestData.Png.Length);

        var outcome = await _photos.SetAsync(id, Stream(big), declaredLength(), default);

        Assert.Equal(PhotoOutcome.TooLarge, outcome);
        Assert.Equal(0, _storage.Count);

        static long declaredLength() => 100;
    }

    [Fact]
    public async Task Set_UnknownWorkout_IsNotFoundAndNothingIsStored()
    {
        var outcome = await _photos.SetAsync(999, Stream(TestData.Png), TestData.Png.Length, default);

        Assert.Equal(PhotoOutcome.NotFound, outcome);
        Assert.Equal(0, _storage.Count);
    }

    [Fact]
    public async Task Get_WorkoutWithoutPhoto_ReturnsNull()
    {
        var id = await NewWorkoutAsync();

        Assert.Null(await _photos.GetAsync(id, default));
    }

    [Fact]
    public async Task Delete_RemovesThePhotoButKeepsTheWorkout()
    {
        var id = await NewWorkoutAsync();
        await _photos.SetAsync(id, Stream(TestData.Png), TestData.Png.Length, default);

        var outcome = await _photos.DeleteAsync(id, default);

        Assert.Equal(PhotoOutcome.Success, outcome);
        Assert.Equal(0, _storage.Count);
        Assert.False((await _workouts.GetByIdAsync(id, default))!.HasPhoto);
    }

    [Fact]
    public async Task Delete_WhenThereIsNoPhoto_IsNotFound()
    {
        var id = await NewWorkoutAsync();

        Assert.Equal(PhotoOutcome.NotFound, await _photos.DeleteAsync(id, default));
    }
}
