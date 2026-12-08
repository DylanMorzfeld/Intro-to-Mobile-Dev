using System.Security.Cryptography;
using FitTrack.Api.Photos;
using FitTrack.Api.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FitTrack.Tests;

/// <summary>
/// Starts the real API (Program.cs, controllers, auth, rate limit, validation) inside the test
/// process. Only storage is replaced with in-memory fakes, so no files, no SQL Server, no Docker.
/// Settings are passed as environment variables, which override appsettings and User Secrets.
/// </summary>
public abstract class ApiFactory : WebApplicationFactory<Program>
{
    public const string Username = "tester";
    public const string Password = "correct-horse-battery";

    private readonly Dictionary<string, string?> _previous = new();

    public InMemoryWorkoutRepository Workouts { get; } = new();
    public InMemoryPhotoStorage Photos { get; } = new();

    protected ApiFactory(bool authEnabled)
    {
        Set("DataSource", "Json");
        Set("Authentication__Enabled", authEnabled ? "true" : "false");

        if (authEnabled)
        {
            Set("Authentication__Jwt__SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)));
            Set("Authentication__User__Username", Username);
            Set("Authentication__User__PasswordHash", HashPassword(Password));
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWorkoutRepository>();
            services.RemoveAll<IPhotoStorage>();
            services.AddSingleton<IWorkoutRepository>(Workouts);
            services.AddSingleton<IPhotoStorage>(Photos);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var (key, value) in _previous)
            Environment.SetEnvironmentVariable(key, value);
    }

    private void Set(string key, string value)
    {
        _previous[key] = Environment.GetEnvironmentVariable(key);
        Environment.SetEnvironmentVariable(key, value);
    }

    // Same format the API's --setup-auth writes: iterations.salt.hash (PBKDF2, SHA-256).
    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"100000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }
}

public class AuthOffFactory : ApiFactory
{
    public AuthOffFactory() : base(authEnabled: false) { }
}

public class AuthOnFactory : ApiFactory
{
    public AuthOnFactory() : base(authEnabled: true) { }
}
