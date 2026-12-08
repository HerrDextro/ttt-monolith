using Cube4.Api.Dtos;
using Cube4.Api.Models;
using Microsoft.Data.Sqlite;

namespace Cube4.Api.Persistence;

public sealed class RoomRepository(Db db)
{
    private const string RoomColumns =
        "id, code, name, variant, visibility, password_hash, rated, state, created_by, created_at, ended_at, adjourned_at";

    public async Task<bool> CodeExistsAsync(string code)
    {
        await using var cmd = await db.CommandAsync("SELECT 1 FROM rooms WHERE code = $c", ("$c", code));
        return await cmd.ExecuteScalarAsync() is not null;
    }

    public Task<long> InsertAsync(string code, string name, string variant, string visibility, string? passwordHash,
        long createdBy, DateTimeOffset now) => db.InsertAsync(
        """
        INSERT INTO rooms (code, name, variant, visibility, password_hash, rated, state, created_by, created_at)
        VALUES ($c, $n, $v, $vis, $h, 1, 'waiting', $by, $t)
        """,
        ("$c", code), ("$n", name), ("$v", variant), ("$vis", visibility), ("$h", passwordHash), ("$by", createdBy),
        ("$t", Db.Time(now)));

    public Task SetStateAsync(long roomId, RoomState state) =>
        db.ExecuteAsync("UPDATE rooms SET state = $s WHERE id = $id", ("$s", state.ToApi()), ("$id", roomId));

    public Task SetCreatorAsync(long roomId, long userId) =>
        db.ExecuteAsync("UPDATE rooms SET created_by = $u WHERE id = $id", ("$u", userId), ("$id", roomId));

    public Task SetAdjournedAsync(long roomId, DateTimeOffset? at) => db.ExecuteAsync(
        "UPDATE rooms SET state = $s, adjourned_at = $a WHERE id = $id",
        ("$s", (at is null ? RoomState.Playing : RoomState.Adjourned).ToApi()),
        ("$a", at is null ? null : Db.Time(at.Value)), ("$id", roomId));

    public Task EndAsync(long roomId, RoomState state, DateTimeOffset endedAt) => db.ExecuteAsync(
        "UPDATE rooms SET state = $s, ended_at = $e, adjourned_at = NULL WHERE id = $id",
        ("$s", state.ToApi()), ("$e", Db.Time(endedAt)), ("$id", roomId));

    /// <summary>Writes the final seat order when the game starts.</summary>
    public async Task StartAsync(long roomId, bool rated, IReadOnlyList<(int Seat, long? UserId, string? BotId)> seats,
        DateTimeOffset now)
    {
        await using var tx = await db.BeginAsync();
        await db.ExecuteAsync(
            "UPDATE rooms SET state = 'playing', rated = $r, started_at = $t WHERE id = $id",
            ("$r", rated ? 1 : 0), ("$t", Db.Time(now)), ("$id", roomId));
        foreach (var (seat, userId, botId) in seats)
        {
            await db.ExecuteAsync(
                "INSERT INTO room_seats (room_id, seat, user_id, bot_id) VALUES ($r, $s, $u, $b)",
                ("$r", roomId), ("$s", seat), ("$u", userId), ("$b", botId));
        }
        await tx.CommitAsync();
    }

    public Task InsertMoveAsync(long roomId, int n, int seat, string pane, int cell, DateTimeOffset now) => db.ExecuteAsync(
        "INSERT INTO moves (room_id, n, seat, pane, cell, played_at) VALUES ($r, $n, $s, $p, $c, $t)",
        ("$r", roomId), ("$n", n), ("$s", seat), ("$p", pane), ("$c", cell), ("$t", Db.Time(now)));

    public Task SetSeatResultAsync(long roomId, int seat, int? placement, string result, bool? cleanWin,
        double? ratingBefore, double? ratingAfter) => db.ExecuteAsync(
        """
        UPDATE room_seats SET placement = $p, result = $res, clean_win = $c, rating_before = $b, rating_after = $a
        WHERE room_id = $r AND seat = $s
        """,
        ("$p", placement), ("$res", result), ("$c", cleanWin is null ? null : cleanWin.Value ? 1 : 0),
        ("$b", ratingBefore), ("$a", ratingAfter), ("$r", roomId), ("$s", seat));

    /// <summary>Waiting rooms are not restored after a restart.</summary>
    public Task CloseWaitingRoomsAsync() =>
        db.ExecuteAsync("UPDATE rooms SET state = 'closed' WHERE state = 'waiting'");

    public async Task<List<RoomRow>> RoomsInStatesAsync(params string[] states)
    {
        var inList = string.Join(",", states.Select((_, i) => "$s" + i));
        await using var cmd = await db.CommandAsync(
            $"SELECT {RoomColumns} FROM rooms WHERE state IN ({inList})",
            states.Select((s, i) => ("$s" + i, (object?)s)).ToArray());
        return await ReadRooms(cmd);
    }

    public async Task<RoomRow?> GetByCodeAsync(string code)
    {
        await using var cmd = await db.CommandAsync($"SELECT {RoomColumns} FROM rooms WHERE code = $c", ("$c", code));
        return (await ReadRooms(cmd)).FirstOrDefault();
    }

    public async Task<List<SeatRow>> SeatsAsync(long roomId)
    {
        await using var cmd = await db.CommandAsync(
            """
            SELECT s.room_id, s.seat, s.user_id, COALESCE(u.username, s.bot_id), s.bot_id, s.placement, s.result,
                   s.clean_win, s.rating_before, s.rating_after
            FROM room_seats s LEFT JOIN users u ON u.id = s.user_id
            WHERE s.room_id = $r ORDER BY s.seat
            """, ("$r", roomId));
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<SeatRow>();
        while (await r.ReadAsync()) list.Add(ReadSeat(r));
        return list;
    }

    public async Task<List<MoveRow>> MovesAsync(long roomId)
    {
        await using var cmd = await db.CommandAsync(
            "SELECT n, seat, pane, cell FROM moves WHERE room_id = $r ORDER BY n", ("$r", roomId));
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<MoveRow>();
        while (await r.ReadAsync()) list.Add(new MoveRow(r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.GetInt32(3)));
        return list;
    }

    /// <summary>Finished, abandoned and expired games, newest first.</summary>
    public async Task<HistoryItem[]> HistoryAsync(string? variant, long? userId, int skip, int take)
    {
        await using var cmd = await db.CommandAsync(
            """
            SELECT r.id, r.code, r.name, r.variant, r.state, r.ended_at,
                   (SELECT COUNT(*) FROM moves m WHERE m.room_id = r.id)
            FROM rooms r
            WHERE r.ended_at IS NOT NULL
              AND ($v IS NULL OR r.variant = $v)
              AND ($u IS NULL OR EXISTS (SELECT 1 FROM room_seats s WHERE s.room_id = r.id AND s.user_id = $u))
            ORDER BY r.ended_at DESC, r.id DESC
            LIMIT $take OFFSET $skip
            """, ("$v", variant), ("$u", userId), ("$take", take), ("$skip", skip));
        var rows = new List<(long Id, string Code, string Name, string Variant, string State, DateTimeOffset? Ended, int Moves)>();
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                rows.Add((r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                    Db.ParseTimeOrNull(r, 5), r.GetInt32(6)));
            }
        }

        var items = new HistoryItem[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var seats = (await SeatsAsync(row.Id))
                .Select(s => new HistorySeat(s.Seat, s.Name, s.BotId, s.Placement, s.Result)).ToArray();
            items[i] = new HistoryItem(row.Code, row.Name, row.Variant, row.State, row.Ended, row.Moves, seats);
        }
        return items;
    }

    private static async Task<List<RoomRow>> ReadRooms(SqliteCommand cmd)
    {
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<RoomRow>();
        while (await r.ReadAsync())
        {
            list.Add(new RoomRow(
                r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), Db.StringOrNull(r, 5),
                r.GetInt32(6) == 1, r.GetString(7), r.GetInt64(8), Db.ParseTime(r.GetString(9)),
                Db.ParseTimeOrNull(r, 10), Db.ParseTimeOrNull(r, 11)));
        }
        return list;
    }

    private static SeatRow ReadSeat(SqliteDataReader r) => new(
        r.GetInt64(0), r.GetInt32(1), Db.LongOrNull(r, 2), r.GetString(3), Db.StringOrNull(r, 4), Db.IntOrNull(r, 5),
        Db.StringOrNull(r, 6), r.IsDBNull(7) ? null : r.GetInt32(7) == 1, Db.DoubleOrNull(r, 8), Db.DoubleOrNull(r, 9));
}
