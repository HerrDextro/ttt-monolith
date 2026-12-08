using System.Net;
using System.Net.Http.Json;
using Cube4.Api.Dtos;

namespace Cube4.Api.Tests;

public sealed class GameFlowTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public GameFlowTests(TestApp app) => _app = app;

    private async Task<(string Code, Player[] BySeat)> StartCube4Async(string prefix)
    {
        var a = await _app.RegisterAsync(prefix + "a");
        var b = await _app.RegisterAsync(prefix + "b");
        var c = await _app.RegisterAsync(prefix + "c");
        var code = await a.CreateRoomAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await b.Http.PostAsJsonAsync($"/api/rooms/{code}/join", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.Http.PostAsJsonAsync($"/api/rooms/{code}/join", new { })).StatusCode);

        var snap = await a.RoomAsync(code);
        Assert.Equal("playing", snap.State);
        var players = new[] { a, b, c };
        var bySeat = snap.Seats.Select(s => players.Single(p => p.Id == s.UserId)).ToArray();
        return (code, bySeat);
    }

    [Fact]
    public async Task A_full_cube4_game_with_turns_stale_moves_and_ratings()
    {
        var (code, p) = await StartCube4Async("g1");

        // Wrong player, stale move number, bad pane.
        Assert.Equal("not_your_turn", await Player.ErrorCodeAsync(await p[1].MoveAsync(code, "L", 0, 0, 0, 1)));
        Assert.Equal("stale_move", await Player.ErrorCodeAsync(await p[0].MoveAsync(code, "L", 0, 0, 0, 2)));
        Assert.Equal("invalid_square", await Player.ErrorCodeAsync(await p[0].MoveAsync(code, "T0", 0, 0, 0, 1)));

        // X wins along x at y=0, z=0.
        (int Seat, int X, int Y, int Z)[] moves =
        [
            (0, 0, 0, 0), (1, 0, 1, 1), (2, 0, 2, 2),
            (0, 1, 0, 0), (1, 1, 1, 1), (2, 1, 2, 2),
            (0, 2, 0, 0), (1, 2, 1, 1), (2, 2, 2, 2),
        ];
        for (var i = 0; i < moves.Length; i++)
        {
            var m = moves[i];
            Assert.Equal(HttpStatusCode.NoContent, (await p[m.Seat].MoveAsync(code, "L", m.X, m.Y, m.Z, i + 1)).StatusCode);
        }
        Assert.Equal("square_taken", await Player.ErrorCodeAsync(await p[0].MoveAsync(code, "L", 0, 0, 0, 10)));
        Assert.Equal(HttpStatusCode.NoContent, (await p[0].MoveAsync(code, "L", 3, 0, 0, 10)).StatusCode);

        var snap = await p[0].RoomAsync(code);
        Assert.Equal("finished", snap.State);
        Assert.Equal("win", snap.Result!.Outcome);
        Assert.True(snap.Result.CleanWin);
        Assert.Equal(new[] { "win", "loss", "loss" }, snap.Result.Seats.Select(s => s.Result));
        Assert.True(snap.Result.Seats[0].RatingAfter > snap.Result.Seats[0].RatingBefore);

        var me = (await p[0].Http.GetFromJsonAsync<MeResponse>("/api/me", TestApp.Json))!;
        Assert.Equal(1, me.Cube4.Wins);
        Assert.Equal(100.0, me.Cube4.WinRate);
        Assert.Equal(1, me.Cube4.Rank);
        Assert.Equal(0, me.Tesseract.Games);

        // History: anyone can replay it.
        var outsider = await _app.RegisterAsync("g1z");
        var replay = (await outsider.Http.GetFromJsonAsync<RoomSnapshot>($"/api/history/{code}", TestApp.Json))!;
        Assert.Equal(10, replay.Moves.Length);
        var all = (await outsider.Http.GetFromJsonAsync<HistoryItem[]>("/api/history?user=*", TestApp.Json))!;
        Assert.Contains(all, h => h.Code == code);
    }

    [Fact]
    public async Task Private_rooms_need_their_password()
    {
        var a = await _app.RegisterAsync("priva");
        var b = await _app.RegisterAsync("privb");
        var noPw = await a.Http.PostAsJsonAsync("/api/rooms", new { variant = "cube4", visibility = "private", name = "x" });
        Assert.Equal("room_password_required", await Player.ErrorCodeAsync(noPw));

        var code = await a.CreateRoomAsync(visibility: "private", password: "letmein");
        var rooms = (await b.Http.GetFromJsonAsync<RoomListItem[]>("/api/rooms", TestApp.Json))!;
        Assert.DoesNotContain(rooms, r => r.Code == code);

        Assert.Equal("room_password_required",
            await Player.ErrorCodeAsync(await b.Http.PostAsJsonAsync($"/api/rooms/{code}/join", new { })));
        Assert.Equal("room_password_invalid",
            await Player.ErrorCodeAsync(await b.Http.PostAsJsonAsync($"/api/rooms/{code}/join", new { password = "nope" })));
        Assert.Equal(HttpStatusCode.NoContent,
            (await b.Http.PostAsJsonAsync($"/api/rooms/{code}/join", new { password = "letmein" })).StatusCode);
    }

    [Fact]
    public async Task Bots_fill_seats_play_their_turns_and_make_the_game_unrated()
    {
        var a = await _app.RegisterAsync("botfan");
        var code = await a.CreateRoomAsync("tesseract");
        Assert.Equal(HttpStatusCode.NoContent, (await a.Http.PostAsJsonAsync($"/api/rooms/{code}/bots", new { model = "blocker" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.Http.PostAsJsonAsync($"/api/rooms/{code}/bots", new { })).StatusCode);

        var snap = await a.RoomAsync(code);
        Assert.Equal("playing", snap.State);
        Assert.False(snap.Rated);
        var mySeat = snap.Seats.Single(s => s.UserId == a.Id).Seat;

        // Bots move until it is the human's turn.
        await TestApp.Until(async () => (await a.RoomAsync(code)).TurnSeat == mySeat);
        snap = await a.RoomAsync(code);
        Assert.Equal(mySeat, snap.Moves.Length % 3);
    }

    [Fact]
    public async Task A_player_who_does_not_come_back_abandons_the_game()
    {
        var (code, p) = await StartCube4Async("ab");
        // Nobody opened an event stream, so every grace timer is running. Let them expire.
        _app.Clock.Advance(TimeSpan.FromSeconds(61));
        await TestApp.Until(async () => (await p[0].RoomAsync(code)).State == "abandoned");

        var snap = await p[0].RoomAsync(code);
        var results = snap.Result!.Seats.Select(s => s.Result).ToArray();
        Assert.Single(results, r => r == "abandoned");
        Assert.Equal(2, results.Count(r => r == "draw"));
    }

    [Fact]
    public async Task Adjourning_needs_everyone_and_the_game_resumes_when_all_reconnect()
    {
        var (code, p) = await StartCube4Async("ad");
        await p[0].Http.PostAsync($"/api/rooms/{code}/adjourn", null);
        Assert.Equal("playing", (await p[0].RoomAsync(code)).State);
        Assert.NotNull((await p[0].RoomAsync(code)).Adjourn);
        await p[1].Http.PostAsync($"/api/rooms/{code}/adjourn", null);
        await p[2].Http.PostAsync($"/api/rooms/{code}/adjourn", null);
        Assert.Equal("adjourned", (await p[0].RoomAsync(code)).State);

        // Days pass without anyone losing.
        _app.Clock.Advance(TimeSpan.FromDays(2));
        await Task.Delay(100);
        Assert.Equal("adjourned", (await p[0].RoomAsync(code)).State);
        var games = (await p[0].Http.GetFromJsonAsync<MyGamesResponse>("/api/me/games", TestApp.Json))!;
        Assert.Contains(games.Adjourned, g => g.Code == code);

        // All three open the event stream: the game resumes.
        using var cts = new CancellationTokenSource();
        var streams = p.Select(pl => pl.Http.GetAsync($"/api/rooms/{code}/events", HttpCompletionOption.ResponseHeadersRead, cts.Token)).ToArray();
        await TestApp.Until(async () => (await p[0].RoomAsync(code)).State == "playing");
        var first = await streams[0];
        Assert.Equal("text/event-stream", first.Content.Headers.ContentType?.MediaType);
        var reader = new StreamReader(await first.Content.ReadAsStreamAsync());
        Assert.Equal(": connected", await reader.ReadLineAsync());
        cts.Cancel();
    }
}
