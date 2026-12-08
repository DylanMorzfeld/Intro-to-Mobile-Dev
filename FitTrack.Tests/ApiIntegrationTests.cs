using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FitTrack.Api.Models;

namespace FitTrack.Tests;

/// <summary>The whole API, authentication OFF: every endpoint behaves as the Postman collection expects.</summary>
public class ApiAuthOffTests : IClassFixture<AuthOffFactory>
{
    private readonly AuthOffFactory _factory;
    private readonly HttpClient _client;

    public ApiAuthOffTests(AuthOffFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Post_ValidWorkout_Returns201WithLocationAndServerFields()
    {
        var response = await _client.PostWorkoutAsync(TestData.Request(date: new DateOnly(2040, 3, 1)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadWorkoutAsync();
        Assert.EndsWith($"/api/workouts/{created.Id}", response.Headers.Location!.ToString());
        Assert.Equal(WorkoutType.Running, created.Type);
    }

    [Fact]
    public async Task Post_SameTypeAndDate_Returns409()
    {
        var request = TestData.Request(date: new DateOnly(2040, 3, 2));
        await _client.PostWorkoutAsync(request);

        var second = await _client.PostWorkoutAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Post_InvalidDuration_Returns400WithTheJsonFieldName()
    {
        var response = await _client.PostWorkoutAsync(TestData.Request(date: new DateOnly(2040, 3, 3), duration: 0));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("durationMinutes", out _));
    }

    [Fact]
    public async Task Get_UnknownWorkout_Returns404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/workouts/999999")).StatusCode);
    }

    [Fact]
    public async Task Photo_UploadThenDownload_ReturnsTheSameBytes()
    {
        var workout = await (await _client.PostWorkoutAsync(TestData.Request(date: new DateOnly(2040, 3, 4)))).ReadWorkoutAsync();

        var put = await _client.PutPhotoAsync(workout.Id, TestData.Png);
        var get = await _client.GetAsync($"/api/workouts/{workout.Id}/photo");

        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("image/png", get.Content.Headers.ContentType!.MediaType);
        Assert.Equal(TestData.Png, await get.Content.ReadAsByteArrayAsync());

        var reread = await (await _client.GetAsync($"/api/workouts/{workout.Id}")).ReadWorkoutAsync();
        Assert.True(reread.HasPhoto);
    }

    [Fact]
    public async Task Photo_NotAnImage_Returns415()
    {
        var workout = await (await _client.PostWorkoutAsync(TestData.Request(date: new DateOnly(2040, 3, 5)))).ReadWorkoutAsync();

        var response = await _client.PutPhotoAsync(workout.Id, TestData.NotAnImage, "image/png");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Photo_ForUnknownWorkout_Returns404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PutPhotoAsync(987654, TestData.Png)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/workouts/987654/photo")).StatusCode);
    }

    [Fact]
    public async Task Photo_DeletingTheWorkout_RemovesThePhotoFile()
    {
        var workout = await (await _client.PostWorkoutAsync(TestData.Request(date: new DateOnly(2040, 3, 6)))).ReadWorkoutAsync();
        await _client.PutPhotoAsync(workout.Id, TestData.Jpeg, "image/jpeg");
        var before = _factory.Photos.Count;

        var delete = await _client.DeleteAsync($"/api/workouts/{workout.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(before - 1, _factory.Photos.Count);
    }
}

/// <summary>The whole API, authentication ON: reads are public, every write needs a valid token.</summary>
public class ApiAuthOnTests : IClassFixture<AuthOnFactory>
{
    private readonly AuthOnFactory _factory;

    public ApiAuthOnTests(AuthOnFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Get_WithoutToken_IsPublic()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/workouts")).StatusCode);
    }

    [Fact]
    public async Task Write_WithoutToken_Returns401()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostWorkoutAsync(TestData.Request())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/workouts/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutPhotoAsync(1, TestData.Png)).StatusCode);
    }

    [Fact]
    public async Task Write_WithGarbageToken_Returns401()
    {
        var client = _factory.CreateClient().WithToken("not.a.real.token");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostWorkoutAsync(TestData.Request())).StatusCode);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = ApiFactory.Username, password = "wrong-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_ThenWrite_Succeeds_IncludingPhotos()
    {
        var client = _factory.CreateClient();
        var token = await ApiTestHelpers.LoginAsync(client);
        client.WithToken(token);

        var created = await client.PostWorkoutAsync(TestData.Request(date: new DateOnly(2041, 5, 1)));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var workout = await created.ReadWorkoutAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutPhotoAsync(workout.Id, TestData.Png)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/workouts/{workout.Id}/photo")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/workouts/{workout.Id}")).StatusCode);
    }
}
