using System.Security.Cryptography;
using Cube4.Api.Background;
using Cube4.Api.Dtos;
using Cube4.Api.Events;
using Cube4.Api.Models;
using Cube4.Api.Options;
using Cube4.Api.Persistence;
using Cube4.Api.Realtime;
using Cube4.Engine;
using Cube4.Engine.Ai;
using Cube4.Engine.Geometry;
using Cube4.Engine.Results;
using Cube4.Engine.Rules;
using Microsoft.Extensions.Options;

namespace Cube4.Api.Services;

/// <summary>
/// Scoped: everything that changes a room. Each operation takes the room's lock, validates, writes to SQLite,
/// updates the in-memory state and then publishes events.
/// </summary>
public sealed class RoomService(
    LiveGameRegistry registry,
    IGameEvents events,
    RoomRepository rooms,
    RatingRepository ratings,
    Db db,
    IEnumerable<IAiPlayer> bots,
    BotTurnQueue botQueue,
    IOptions<GameOptions> options,
    TimeProvider time,
    ILogger<RoomService> log)
{
    private const string CodeAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford base32
    private static readonly TimeSpan EndedRoomLifetime = TimeSpan.FromMinutes(10);

    private GameOptions Opt => options.Value;

    private DateTimeOffset Now => time.GetUtcNow();

    // ------------------------------------------------------------------ lobby

    public async Task<Outcome<CreateRoomResponse>> CreateAsync(long userId, string username, CreateRoomRequest req)
    {
        if (!VariantNames.TryParse(req.Variant, out var variant))
            return Failure.BadRequest("variant_invalid", "Variant must be cube4 or tesseract.");
        var visibility = req.Visibility?.Trim().ToLowerInvariant();
        if (visibility is not ("public" or "private"))
            return Failure.BadRequest("visibility_invalid", "Visibility must be public or private.");
        var name = req.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 40) return Failure.BadRequest("name_invalid", "Room names are 1–40 characters.");

        string? passwordHash = null;
        if (visibility == "private")
        {
            if (string.IsNullOrEmpty(req.Password))
                return Failure.BadRequest("room_password_required", "Private rooms need a password.");
            if (req.Password.Length is < 4 or > 64 || PasswordHasher.Utf8Length(req.Password) > PasswordHasher.MaxPasswordBytes)
                return Failure.BadRequest("room_password_invalid", "Room passwords are 4–64 characters.");
            passwordHash = PasswordHasher.Hash(req.Password);
        }

        if (registry.ActiveRoomOf(userId) is { } active)
            return Failure.Conflict("already_in_room", $"You are already in room {active.Code}.");

        string code;
        do code = NewCode();
        while (registry.Get(code) is not null || await rooms.CodeExistsAsync(code));

        var now = Now;
        var id = await rooms.InsertAsync(code, name, variant.ToApi(), visibility, passwordHash, userId, now);
        var room = new LiveRoom
        {
            Id = id,
            Code = code,
            Name = name,
            Variant = variant,
            IsPrivate = visibility == "private",
            PasswordHash = passwordHash,
            CreatedAt = now,
            CreatedBy = userId,
            LastActivity = now,
        };
        room.Seats.Add(new LiveSeat { UserId = userId, Name = username, GraceEndsAt = now.AddSeconds(Opt.GraceSeconds) });
        registry.Add(room);
        events.LobbyChanged();
        return new CreateRoomResponse(code);
    }

    public async Task<Outcome<Done>> JoinAsync(long userId, string username, string code, JoinRoomRequest req)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        if (room.SeatOf(userId) >= 0) return new Done();
        if (room.State != RoomState.Waiting)
            return Failure.Conflict("room_not_open", "This game has already started.");
        if (registry.ActiveRoomOf(userId) is { } active && active != room)
            return Failure.Conflict("already_in_room", $"You are already in room {active.Code}.");
        if (room.IsPrivate)
        {
            if (string.IsNullOrEmpty(req.Password))
                return Failure.Forbidden("room_password_required", "This room needs a password.");
            if (!PasswordHasher.Verify(req.Password, room.PasswordHash!))
                return Failure.Forbidden("room_password_invalid", "That room password is wrong.");
        }
        if (room.Seats.Count >= 3) return Failure.Conflict("room_full", "This room is full.");

        room.Seats.Add(new LiveSeat { UserId = userId, Name = username, GraceEndsAt = Now.AddSeconds(Opt.GraceSeconds) });
        room.LastActivity = Now;
        await AfterSeatAddedAsync(room);
        return new Done();
    }

    public async Task<Outcome<Done>> AddBotAsync(long userId, string code, AddBotRequest req)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        if (room.State != RoomState.Waiting) return Failure.Conflict("room_not_open", "This game has already started.");
        if (room.CreatedBy != userId) return Failure.Forbidden("not_creator", "Only the room's creator can add bots.");
        var bot = bots.FirstOrDefault(b => b.Id == (req.Model ?? "blocker"));
        if (bot is null || !bot.Supports(room.Variant))
            return Failure.BadRequest("unknown_bot", "There is no such bot for this variant.");
        if (room.Seats.Count >= 3) return Failure.Conflict("room_full", "This room is full.");

        room.Seats.Add(new LiveSeat { BotId = bot.Id, Name = bot.DisplayName });
        room.Rated = false;
        room.LastActivity = Now;
        await AfterSeatAddedAsync(room);
        return new Done();
    }

    public async Task<Outcome<Done>> RemoveBotAsync(long userId, string code, int seat)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        if (room.State != RoomState.Waiting) return Failure.Conflict("room_not_open", "This game has already started.");
        if (room.CreatedBy != userId) return Failure.Forbidden("not_creator", "Only the room's creator can remove bots.");
        if (seat < 0 || seat >= room.Seats.Count || !room.Seats[seat].IsBot)
            return Failure.BadRequest("not_a_bot", "That seat is not a bot.");

        room.Seats.RemoveAt(seat);
        room.Rated = room.Seats.All(s => !s.IsBot);
        events.RoomChanged(room, EventNames.Seat);
        events.LobbyChanged();
        return new Done();
    }

    public async Task<Outcome<Done>> LeaveAsync(long userId, string code)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        var seat = room.SeatOf(userId);
        if (seat < 0) return Failure.NotSeated;
        switch (room.State)
        {
            case RoomState.Waiting:
                await RemoveFromWaitingAsync(room, seat);
                break;
            case RoomState.Playing or RoomState.Adjourned:
                await AbandonAsync(room, seat);
                break;
        }
        return new Done();
    }

    // ------------------------------------------------------------------ playing

    public async Task<Outcome<Done>> PlayMoveAsync(long userId, string code, MoveRequest req)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        var seat = room.SeatOf(userId);
        if (seat < 0) return Failure.NotSeated;
        if (room.State == RoomState.Adjourned) return Failure.Conflict("game_adjourned", "The game is adjourned.");
        if (room.State != RoomState.Playing || room.Game is null)
            return Failure.Conflict("game_over", "The game is not running.");
        var game = room.Game;
        if (game.IsOver) return Failure.Conflict("game_over", "The game is over.");
        if (game.Turn != seat) return Failure.Conflict("not_your_turn", "It is not your turn.");
        if (req.MoveNumber != game.Moves.Count + 1)
            return Failure.Conflict("stale_move", "The game has moved on. Refresh and try again.");

        if (!Notation.TryParsePane(req.Pane ?? "L", out var pane))
            return Failure.BadRequest("invalid_square", "Unknown pane.");
        var coord = new Coord(req.X, req.Y, req.Z);
        if (!coord.IsValid) return Failure.BadRequest("invalid_square", "Coordinates must be 0–3.");

        var move = new Move(pane, coord.Index);
        switch (game.Validate(move))
        {
            case MoveError.InvalidSquare: return Failure.BadRequest("invalid_square", "That square does not exist in this variant.");
            case MoveError.SquareTaken: return Failure.Conflict("square_taken", "That square is already taken.");
            case MoveError.GameOver: return Failure.Conflict("game_over", "The game is over.");
        }

        await ApplyMoveAsync(room, move);
        return new Done();
    }

    /// <summary>Plays a bot's turn if the room is still where the queue saw it.</summary>
    public async Task PlayBotTurnAsync(string code, int expectedMoves, CancellationToken ct)
    {
        var room = registry.Get(code);
        if (room is null) return;
        using var _ = await room.LockAsync(ct);

        if (room.State != RoomState.Playing || room.Game is not { IsOver: false } game) return;
        if (game.Moves.Count != expectedMoves) return;
        var seat = room.Seats[game.Turn];
        var bot = bots.FirstOrDefault(b => b.Id == seat.BotId);
        if (bot is null) return;

        var move = await bot.ChooseMoveAsync(new GameView(game), game.Turn, Random.Shared, ct);
        if (game.Validate(move) != MoveError.None)
        {
            log.LogError("Bot {Bot} chose an illegal move in room {Code}", bot.Id, code);
            return;
        }
        await ApplyMoveAsync(room, move);
    }

    public async Task<Outcome<Done>> ProposeAdjournAsync(long userId, string code)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        if (room.SeatOf(userId) < 0) return Failure.NotSeated;
        if (room.State != RoomState.Playing) return Failure.Conflict("not_playing", "Only a running game can be adjourned.");

        if (room.Adjourn is null || room.Adjourn.ExpiresAt <= Now)
        {
            room.Adjourn = new AdjournProposal { ProposedBy = userId, ExpiresAt = Now.AddSeconds(Opt.AdjournProposalSeconds) };
        }
        room.Adjourn.Accepted.Add(userId);

        if (room.Humans.All(h => room.Adjourn.Accepted.Contains(h.UserId!.Value)))
        {
            room.Adjourn = null;
            room.State = RoomState.Adjourned;
            room.AdjournedAt = Now;
            foreach (var s in room.Seats) s.GraceEndsAt = null;
            await rooms.SetAdjournedAsync(room.Id, room.AdjournedAt);
            events.RoomChanged(room, EventNames.Adjourned);
        }
        else
        {
            events.RoomChanged(room, EventNames.Adjourn);
        }
        return new Done();
    }

    public async Task<Outcome<Done>> DeclineAdjournAsync(long userId, string code)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        if (room.SeatOf(userId) < 0) return Failure.NotSeated;
        if (room.Adjourn is not null)
        {
            room.Adjourn = null;
            events.RoomChanged(room, EventNames.Adjourn);
        }
        return new Done();
    }

    // ------------------------------------------------------------------ reading

    public async Task<Outcome<RoomSnapshot>> SnapshotAsync(long userId, string code)
    {
        var room = registry.Get(code);
        if (room is not null)
        {
            using var _ = await room.LockAsync();
            if (room.SeatOf(userId) >= 0 || room.EndedAt is not null) return Snapshots.Of(room);
            return Failure.NotSeated;
        }
        return await SnapshotFromDbAsync(code);
    }

    /// <summary>Any finished game can be watched by anyone.</summary>
    public async Task<Outcome<RoomSnapshot>> SnapshotFromDbAsync(string code)
    {
        var row = await rooms.GetByCodeAsync(code.Trim().ToUpperInvariant());
        if (row is null) return Failure.RoomNotFound;
        var seats = await rooms.SeatsAsync(row.Id);
        var moves = await rooms.MovesAsync(row.Id);
        VariantNames.TryParse(row.Variant, out var variant);

        ResultDto? result = null;
        if (row.EndedAt is not null && seats.Count > 0)
        {
            GameResult? board = null;
            var replayed = new GameState(variant);
            foreach (var m in moves)
            {
                if (Notation.TryParsePane(m.Pane, out var p) && replayed.Validate(new Move(p, m.Cell)) == MoveError.None)
                    board = replayed.Apply(new Move(p, m.Cell));
            }
            var outcome = row.State switch
            {
                "abandoned" => "abandoned",
                "closed" => "expired",
                _ => board?.IsDraw == true ? "draw" : "win",
            };
            result = new ResultDto(outcome, board?.IsCleanWin ?? false, board?.LineHolders ?? [], board?.WinningLines ?? [],
                seats.Select(s => new SeatResultDto(s.Seat, s.Placement, s.Result ?? SeatResults.NoResult, s.RatingBefore, s.RatingAfter))
                    .ToArray());
        }

        return new RoomSnapshot(
            row.Code, row.Name, row.Variant, row.Visibility, row.State, row.Rated, row.CreatedBy, null,
            seats.Select(s => new SeatDto(s.Seat, s.UserId, s.Name, s.BotId, s.BotId is null ? "offline" : "bot", null)).ToArray(),
            moves.Select(m => new MoveDto(m.N, m.Seat, m.Pane, m.Cell)).ToArray(),
            null, result, row.CreatedAt, row.EndedAt);
    }

    public MyGamesResponse MyGames(long userId)
    {
        static GameSummary Summary(LiveRoom r) =>
            new(r.Code, r.Name, r.Variant.ToApi(), r.State.ToApi(), r.Seats.Select(s => s.Name).ToArray());
        var active = registry.ActiveRoomOf(userId);
        return new MyGamesResponse(
            active is null ? null : Summary(active),
            registry.AdjournedRoomsOf(userId).OrderByDescending(r => r.AdjournedAt).Select(Summary).ToArray());
    }

    // ------------------------------------------------------------------ presence (SSE)

    public async Task<Outcome<LiveRoom>> ConnectAsync(long userId, string code, SseSubscriber subscriber)
    {
        var room = registry.Get(code);
        if (room is null) return Failure.RoomNotFound;
        using var _ = await room.LockAsync();

        var index = room.SeatOf(userId);
        if (index < 0) return Failure.NotSeated;
        room.Subscribers.Add(subscriber);
        subscriber.Send(SseFrames.Snapshot(room));

        var seat = room.Seats[index];
        seat.Connections++;
        if (seat.Connections == 1)
        {
            seat.GraceEndsAt = null;
            if (room.State == RoomState.Adjourned && room.Humans.All(h => h.Connections > 0) && CanResume(room))
            {
                room.State = RoomState.Playing;
                room.AdjournedAt = null;
                room.LastActivity = Now;
                await rooms.SetAdjournedAsync(room.Id, null);
                events.RoomChanged(room, EventNames.Resumed);
                ScheduleBot(room);
            }
            else
            {
                events.RoomChanged(room, EventNames.Seat);
            }
        }
        return room;
    }

    public async Task DisconnectAsync(long userId, LiveRoom room, SseSubscriber subscriber)
    {
        using var _ = await room.LockAsync();
        room.Subscribers.Remove(subscriber);
        var index = room.SeatOf(userId);
        if (index < 0) return;
        var seat = room.Seats[index];
        seat.Connections = Math.Max(0, seat.Connections - 1);
        if (seat.Connections == 0 && room.State.IsActive())
        {
            seat.GraceEndsAt = Now.AddSeconds(Opt.GraceSeconds);
            events.RoomChanged(room, EventNames.Seat);
        }
    }

    // ------------------------------------------------------------------ clock

    /// <summary>Runs every second for every live room: grace timers, proposal and adjourn expiry, cleanup.</summary>
    public async Task TickAsync(LiveRoom room, CancellationToken ct)
    {
        using var _ = await room.LockAsync(ct);
        var now = Now;
        switch (room.State)
        {
            case RoomState.Waiting:
                for (var i = room.Seats.Count - 1; i >= 0 && room.State == RoomState.Waiting; i--)
                {
                    if (room.Seats[i].GraceEndsAt is { } g && g <= now) await RemoveFromWaitingAsync(room, i);
                }
                if (room.State == RoomState.Waiting && room.LastActivity.AddMinutes(Opt.WaitingIdleMinutes) <= now)
                    await CloseAsync(room);
                break;

            case RoomState.Playing:
                var expired = room.Seats.FindIndex(s => !s.IsBot && s.GraceEndsAt is { } g && g <= now);
                if (expired >= 0)
                {
                    await AbandonAsync(room, expired);
                }
                else if (room.Adjourn is { } a && a.ExpiresAt <= now)
                {
                    room.Adjourn = null;
                    events.RoomChanged(room, EventNames.Adjourn);
                }
                break;

            case RoomState.Adjourned:
                if (room.AdjournedAt is { } at && at.AddDays(Opt.AdjournedExpiryDays) <= now) await ExpireAsync(room);
                break;

            default:
                if (room.EndedAt is null || room.EndedAt.Value + EndedRoomLifetime <= now) Evict(room);
                break;
        }
    }

    /// <summary>Called once at startup: waiting rooms close; playing and adjourned rooms are rebuilt from their moves.</summary>
    public async Task RestoreAsync()
    {
        await rooms.CloseWaitingRoomsAsync();
        var now = Now;
        foreach (var row in await rooms.RoomsInStatesAsync("playing", "adjourned"))
        {
            VariantNames.TryParse(row.Variant, out var variant);
            var seats = await rooms.SeatsAsync(row.Id);
            var moves = await rooms.MovesAsync(row.Id);
            var game = new GameState(variant);
            foreach (var m in moves)
            {
                Notation.TryParsePane(m.Pane, out var pane);
                game.Apply(new Move(pane, m.Cell));
            }
            var room = new LiveRoom
            {
                Id = row.Id,
                Code = row.Code,
                Name = row.Name,
                Variant = variant,
                IsPrivate = row.Visibility == "private",
                PasswordHash = row.PasswordHash,
                CreatedAt = row.CreatedAt,
                CreatedBy = row.CreatedBy,
                State = RoomStates.Parse(row.State),
                Rated = row.Rated,
                LastActivity = now,
                AdjournedAt = row.AdjournedAt,
                Game = game,
            };
            foreach (var s in seats.OrderBy(s => s.Seat))
            {
                room.Seats.Add(new LiveSeat
                {
                    UserId = s.UserId,
                    Name = s.Name,
                    BotId = s.BotId,
                    GraceEndsAt = room.State == RoomState.Playing && s.BotId is null ? now.AddSeconds(Opt.GraceSeconds) : null,
                });
            }
            registry.Add(room);
            if (game.IsOver)
            {
                using var _ = await room.LockAsync();
                await EndGameAsync(room, game.Result!);
            }
            else
            {
                ScheduleBot(room);
            }
        }
    }

    // ------------------------------------------------------------------ internals (caller holds the lock)

    private async Task AfterSeatAddedAsync(LiveRoom room)
    {
        if (room.Seats.Count == 3)
        {
            await StartAsync(room);
        }
        else
        {
            events.RoomChanged(room, EventNames.Seat);
        }
        events.LobbyChanged();
    }

    private async Task StartAsync(LiveRoom room)
    {
        // Shuffle the seats; X (seat 0) moves first.
        for (var i = room.Seats.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (room.Seats[i], room.Seats[j]) = (room.Seats[j], room.Seats[i]);
        }
        var now = Now;
        room.Rated = room.Seats.All(s => !s.IsBot);
        room.Game = new GameState(room.Variant);
        room.State = RoomState.Playing;
        room.LastActivity = now;
        foreach (var s in room.Seats)
        {
            if (!s.IsBot && s.Connections == 0) s.GraceEndsAt ??= now.AddSeconds(Opt.GraceSeconds);
        }
        await rooms.StartAsync(room.Id, room.Rated,
            room.Seats.Select((s, i) => (i, s.UserId, s.BotId)).ToArray(), now);
        events.RoomChanged(room, EventNames.Started);
        ScheduleBot(room);
    }

    private async Task ApplyMoveAsync(LiveRoom room, Move move)
    {
        var game = room.Game!;
        var seat = game.Turn;
        var n = game.Moves.Count + 1;
        await rooms.InsertMoveAsync(room.Id, n, seat, move.Pane.ToString(), move.Cell, Now);
        var result = game.Apply(move);
        room.Adjourn = null;
        room.LastActivity = Now;
        events.MovePlayed(room, new MoveDto(n, seat, move.Pane.ToString(), move.Cell));
        if (result is not null)
        {
            await EndGameAsync(room, result);
        }
        else
        {
            ScheduleBot(room);
        }
    }

    private async Task EndGameAsync(LiveRoom room, GameResult result)
    {
        var now = Now;
        var seats = new SeatOutcome[room.Seats.Count];
        var after = new Rating?[room.Seats.Count];
        var before = new Rating?[room.Seats.Count];

        if (room.Rated)
        {
            var current = new Rating[room.Seats.Count];
            for (var i = 0; i < current.Length; i++)
                current[i] = await ratings.GetAsync(room.Seats[i].UserId!.Value, room.Variant.ToApi());
            var updated = OpenSkill.RateGame(current, result.Placements, result.IsDraw ? 1.0 : result.WinQuality);
            for (var i = 0; i < current.Length; i++)
            {
                before[i] = current[i];
                after[i] = updated[i];
            }
        }

        for (var i = 0; i < seats.Length; i++)
        {
            var placement = result.Placements[i];
            var res = result.IsDraw ? SeatResults.Draw
                : placement == 1 ? SeatResults.Win
                : placement == 2 && result.LineHolders.Contains(i) ? SeatResults.Second
                : SeatResults.Loss;
            seats[i] = new SeatOutcome(placement, res, Round(before[i]?.Ordinal), Round(after[i]?.Ordinal));
        }

        await using (var tx = await db.BeginAsync())
        {
            for (var i = 0; i < seats.Length; i++)
            {
                await rooms.SetSeatResultAsync(room.Id, i, seats[i].Placement, seats[i].Result,
                    result.IsDraw ? null : result.IsCleanWin, seats[i].RatingBefore, seats[i].RatingAfter);
                if (after[i] is { } r) await ratings.UpsertAsync(room.Seats[i].UserId!.Value, room.Variant.ToApi(), r);
            }
            await rooms.EndAsync(room.Id, RoomState.Finished, now);
            await tx.CommitAsync();
        }

        Finish(room, RoomState.Finished, new RoomOutcome
        {
            Outcome = result.IsDraw ? "draw" : "win",
            Board = result,
            Seats = seats,
        });
    }

    /// <summary>A player left or did not come back: they lose, the others draw.</summary>
    private async Task AbandonAsync(LiveRoom room, int leaver)
    {
        var now = Now;
        Rating? leaverBefore = null, leaverAfter = null;
        if (room.Rated && room.Seats[leaver].UserId is { } leaverId)
        {
            var current = new Rating[room.Seats.Count];
            for (var i = 0; i < current.Length; i++)
                current[i] = await ratings.GetAsync(room.Seats[i].UserId!.Value, room.Variant.ToApi());
            var ranks = Enumerable.Range(0, current.Length).Select(i => i == leaver ? 2 : 1).ToArray();
            leaverBefore = current[leaver];
            leaverAfter = OpenSkill.Rate(current, ranks)[leaver];
            await ratings.UpsertAsync(leaverId, room.Variant.ToApi(), leaverAfter);
        }

        var seats = room.Seats.Select((s, i) => i == leaver
            ? new SeatOutcome(null, SeatResults.Abandoned, Round(leaverBefore?.Ordinal), Round(leaverAfter?.Ordinal))
            : new SeatOutcome(null, SeatResults.Draw, null, null)).ToArray();

        await using (var tx = await db.BeginAsync())
        {
            for (var i = 0; i < seats.Length; i++)
                await rooms.SetSeatResultAsync(room.Id, i, null, seats[i].Result, null, seats[i].RatingBefore, seats[i].RatingAfter);
            await rooms.EndAsync(room.Id, RoomState.Abandoned, now);
            await tx.CommitAsync();
        }

        Finish(room, RoomState.Abandoned, new RoomOutcome { Outcome = "abandoned", Seats = seats });
    }

    /// <summary>An adjourned game that was not resumed in time closes with no result.</summary>
    private async Task ExpireAsync(LiveRoom room)
    {
        var seats = room.Seats.Select(_ => new SeatOutcome(null, SeatResults.NoResult, null, null)).ToArray();
        await using (var tx = await db.BeginAsync())
        {
            for (var i = 0; i < seats.Length; i++)
                await rooms.SetSeatResultAsync(room.Id, i, null, SeatResults.NoResult, null, null, null);
            await rooms.EndAsync(room.Id, RoomState.Closed, Now);
            await tx.CommitAsync();
        }
        Finish(room, RoomState.Closed, new RoomOutcome { Outcome = "expired", Seats = seats });
    }

    private void Finish(LiveRoom room, RoomState state, RoomOutcome outcome)
    {
        room.State = state;
        room.EndedAt = Now;
        room.Outcome = outcome;
        room.Adjourn = null;
        foreach (var s in room.Seats) s.GraceEndsAt = null;
        events.RoomChanged(room, EventNames.Ended);
        events.LobbyChanged();
    }

    private async Task RemoveFromWaitingAsync(LiveRoom room, int index)
    {
        var leaving = room.Seats[index];
        room.Seats.RemoveAt(index);
        if (!room.Humans.Any())
        {
            await CloseAsync(room);
            return;
        }
        if (leaving.UserId == room.CreatedBy)
        {
            room.CreatedBy = room.Humans.First().UserId!.Value;
            await rooms.SetCreatorAsync(room.Id, room.CreatedBy);
        }
        events.RoomChanged(room, EventNames.Seat);
        events.LobbyChanged();
    }

    private async Task CloseAsync(LiveRoom room)
    {
        room.State = RoomState.Closed;
        await rooms.SetStateAsync(room.Id, RoomState.Closed);
        events.RoomChanged(room, EventNames.Ended);
        Evict(room);
        events.LobbyChanged();
    }

    private void Evict(LiveRoom room)
    {
        registry.Remove(room.Code);
        foreach (var s in room.Subscribers) s.Frames.Writer.TryComplete();
    }

    private bool CanResume(LiveRoom room) =>
        room.Humans.All(h => registry.ActiveRoomOf(h.UserId!.Value) is null);

    private void ScheduleBot(LiveRoom room)
    {
        if (room.TurnSeat is { } t && room.Seats[t].IsBot) botQueue.Enqueue(room.Code, room.Game!.Moves.Count);
    }

    private static double? Round(double? v) => v is null ? null : Math.Round(v.Value, 2);

    private static string NewCode() => string.Create(6, 0, (span, _) =>
    {
        for (var i = 0; i < span.Length; i++) span[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
    });
}
