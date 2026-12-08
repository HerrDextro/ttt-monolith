using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cube4.Api.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Cube4.Api.Tests;

/// <summary>The real app on a temporary SQLite file, with a fake clock, BCrypt cost 4 and no bot delay.</summary>
public sealed class TestApp : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"cube4-test-{Guid.NewGuid():N}.db");

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={_dbPath}");
        builder.UseSetting("CUBE4_JWT_KEY", "test-key-test-key-test-key-test-key-0123456789");
        builder.UseSetting("Auth:BcryptWorkFactor", "4");
        builder.UseSetting("Game:BotDelayMs", "0");
        builder.UseSetting("RateLimits:Enabled", "false");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(Clock);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            try { File.Delete(_dbPath + suffix); } catch (IOException) { }
        }
    }

    public async Task<Player> RegisterAsync(string name)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/register", new { username = name, password = "correct horse" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return new Player(client, auth.User.Id, name);
    }

    /// <summary>Lets background work (bot turns, clock ticks) catch up.</summary>
    public static async Task Until(Func<Task<bool>> condition, int timeoutMs = 5000)
    {
        var start = Environment.TickCount64;
        while (!await condition())
        {
            if (Environment.TickCount64 - start > timeoutMs) Assert.Fail("Timed out waiting for a condition.");
            await Task.Delay(20);
        }
    }
}

public sealed record Player(HttpClient Http, long Id, string Name)
{
    public async Task<RoomSnapshot> RoomAsync(string code) =>
        (await Http.GetFromJsonAsync<RoomSnapshot>($"/api/rooms/{code}", TestApp.Json))!;

    public Task<HttpResponseMessage> MoveAsync(string code, string pane, int x, int y, int z, int n) =>
        Http.PostAsJsonAsync($"/api/rooms/{code}/moves", new { pane, x, y, z, moveNumber = n });

    public async Task<string> CreateRoomAsync(string variant = "cube4", string visibility = "public", string? password = null)
    {
        var res = await Http.PostAsJsonAsync("/api/rooms", new { variant, visibility, name = "Test room", password });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<CreateRoomResponse>(TestApp.Json))!.Code;
    }

    public static async Task<string> ErrorCodeAsync(HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<ApiError>(TestApp.Json))!.Code;
}
