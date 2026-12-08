using Cube4.Api.Dtos;
using Cube4.Api.Models;
using Cube4.Engine;

namespace Cube4.Api.Realtime;

/// <summary>Builds API snapshots of live rooms. Call while holding the room's lock.</summary>
public static class Snapshots
{
    public static RoomSnapshot Of(LiveRoom room) => new(
        room.Code,
        room.Name,
        room.Variant.ToApi(),
        room.IsPrivate ? "private" : "public",
        room.State.ToApi(),
        room.Rated,
        room.CreatedBy,
        room.TurnSeat,
        room.Seats.Select((s, i) => Seat(s, i)).ToArray(),
        room.Game?.Moves.Select((m, i) => new MoveDto(i + 1, i % 3, m.Pane.ToString(), m.Cell)).ToArray() ?? [],
        room.Adjourn is { } a ? new AdjournDto(a.ProposedBy, a.Accepted.ToArray(), a.ExpiresAt) : null,
        Result(room.Outcome),
        room.CreatedAt,
        room.EndedAt);

    public static SeatDto Seat(LiveSeat s, int index) => new(
        index,
        s.UserId,
        s.Name,
        s.BotId,
        s.IsBot ? "bot" : s.Connections > 0 ? "online" : s.GraceEndsAt is not null ? "disconnected" : "offline",
        s.GraceEndsAt);

    public static ResultDto? Result(RoomOutcome? o) => o is null
        ? null
        : new ResultDto(
            o.Outcome,
            o.Board?.IsCleanWin ?? false,
            o.Board?.LineHolders ?? [],
            o.Board?.WinningLines ?? [],
            o.Seats.Select((s, i) => new SeatResultDto(i, s.Placement, s.Result, s.RatingBefore, s.RatingAfter)).ToArray());

    public static RoomListItem ListItem(LiveRoom room) => new(
        room.Code,
        room.Name,
        room.Variant.ToApi(),
        room.Seats.Count,
        room.Seats.Select(s => s.Name).ToArray(),
        room.CreatedAt);
}
