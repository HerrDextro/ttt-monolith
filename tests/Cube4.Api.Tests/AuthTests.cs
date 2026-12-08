using System.Net;
using System.Net.Http.Json;
using Cube4.Api.Dtos;
using Cube4.Api.Services;

namespace Cube4.Api.Tests;

public sealed class AuthTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public AuthTests(TestApp app) => _app = app;

    [Fact]
    public async Task Register_then_login_then_me()
    {
        await _app.RegisterAsync("alice");
        var client = _app.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { username = "ALICE", password = "correct horse" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponse>(TestApp.Json))!;
        Assert.Equal("alice", auth.User.Username);

        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        var me = (await client.GetFromJsonAsync<MeResponse>("/api/me", TestApp.Json))!;
        Assert.Equal(0, me.Cube4.Games);
        Assert.Null(me.Cube4.Rank);
    }

    [Fact]
    public async Task Missing_password_gets_the_password_prompt_for_any_username()
    {
        var client = _app.CreateClient();
        foreach (var name in new[] { "nobody-here", "bob" })
        {
            var res = await client.PostAsJsonAsync("/api/auth/login", new { username = name });
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            Assert.Equal("password_required", await Player.ErrorCodeAsync(res));
        }
    }

    [Fact]
    public async Task Unknown_user_and_wrong_password_look_the_same_and_both_run_bcrypt()
    {
        await _app.RegisterAsync("carol");
        var client = _app.CreateClient();

        var before = PasswordHasher.VerifyCalls;
        var unknown = await client.PostAsJsonAsync("/api/auth/login", new { username = "ghost", password = "whatever1" });
        Assert.Equal(before + 1, PasswordHasher.VerifyCalls);

        var wrong = await client.PostAsJsonAsync("/api/auth/login", new { username = "carol", password = "whatever1" });
        Assert.Equal(before + 2, PasswordHasher.VerifyCalls);

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(await Player.ErrorCodeAsync(unknown), await Player.ErrorCodeAsync(wrong));
    }

    [Theory]
    [InlineData("ab", "correct horse", "username_invalid")]
    [InlineData("has space", "correct horse", "username_invalid")]
    [InlineData("dave", "short", "password_invalid")]
    public async Task Registration_rules(string username, string password, string code)
    {
        var res = await _app.CreateClient().PostAsJsonAsync("/api/auth/register", new { username, password });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(code, await Player.ErrorCodeAsync(res));
    }

    [Fact]
    public async Task Usernames_are_unique_regardless_of_case()
    {
        await _app.RegisterAsync("Erin");
        var res = await _app.CreateClient().PostAsJsonAsync("/api/auth/register", new { username = "erin", password = "correct horse" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Api_requires_a_token()
    {
        var res = await _app.CreateClient().GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
