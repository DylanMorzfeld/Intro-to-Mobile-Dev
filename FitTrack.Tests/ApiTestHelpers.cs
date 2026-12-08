using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FitTrack.Api.DTOs;

namespace FitTrack.Tests;

public static class ApiTestHelpers
{
    // The API sends and accepts enums as text ("Running"), like the real clients do.
    public static readonly JsonSerializerOptions Json = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    public static async Task<string> LoginAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { username = ApiFactory.Username, password = ApiFactory.Password });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<LoginResponse>(Json);
        return body!.AccessToken;
    }

    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static Task<HttpResponseMessage> PostWorkoutAsync(this HttpClient client, WorkoutRequest request) =>
        client.PostAsJsonAsync("/api/workouts", request, Json);

    public static Task<HttpResponseMessage> PutPhotoAsync(this HttpClient client, int workoutId, byte[] bytes, string contentType = "image/png")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var form = new MultipartFormDataContent { { file, "file", "photo" } };
        return client.PutAsync($"/api/workouts/{workoutId}/photo", form);
    }

    public static async Task<WorkoutResponse> ReadWorkoutAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<WorkoutResponse>(Json))!;
}
