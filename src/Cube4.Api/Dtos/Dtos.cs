namespace Cube4.Api.Dtos;

// ----- errors -----

/// <summary>RFC 9457 problem details with a machine-readable code.</summary>
public sealed record ApiError(string Type, string Title, int Status, string Code, string? Detail = null);

// ----- auth -----

public sealed record RegisterRequest(string? Username, string? Password);

public sealed record LoginRequest(string? Username, string? Password);

public sealed record UserDto(long Id, string Username);

public sealed record AuthResponse(string Token, DateTimeOffset ExpiresAt, UserDto User);

// ----- me, stats, leaderboard -----

public sealed record VariantStats(
    int Games, int Wins, int Seconds, int Losses, int Draws, double WinRate, double Rating, int? Rank);

public sealed record MeResponse(UserDto User, VariantStats Cube4, VariantStats Tesseract);

public sealed record LeaderboardEntry(int Rank, long UserId, string Username, double Rating, int Games);

public sealed record ActiveRoomResponse(string Code);

public sealed record GameSummary(string Code, string Name, string Variant, string State, string[] Players);

public sealed record MyGamesResponse(GameSummary? Active, GameSummary[] Adjourned);

// ----- rooms -----

public sealed record CreateRoomRequest(string? Variant, string? Visibility, string? Name, string? Password);

public sealed record CreateRoomResponse(string Code);

public sealed record JoinRoomRequest(string? Password);

public sealed record AddBotRequest(string? Model);

public sealed record MoveRequest(string? Pane, int X, int Y, int Z, int MoveNumber);

public sealed record RoomListItem(
    string Code, string Name, string Variant, int Seats, string[] Players, DateTimeOffset CreatedAt);

public sealed record SeatDto(
    int Seat, long? UserId, string Name, string? BotId, string Status, DateTimeOffset? GraceEndsAt);

public sealed record MoveDto(int N, int Seat, string Pane, int Cell);

public sealed record AdjournDto(long ProposedBy, long[] Accepted, DateTimeOffset ExpiresAt);

public sealed record SeatResultDto(
    int Seat, int? Placement, string Result, double? RatingBefore, double? RatingAfter);

public sealed record ResultDto(string Outcome, bool CleanWin, int[] LineHolders, int[][] WinningLines, SeatResultDto[] Seats);

public sealed record RoomSnapshot(
    string Code,
    string Name,
    string Variant,
    string Visibility,
    string State,
    bool Rated,
    long CreatedBy,
    int? TurnSeat,
    SeatDto[] Seats,
    MoveDto[] Moves,
    AdjournDto? Adjourn,
    ResultDto? Result,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EndedAt);

/// <summary>SSE "move" event payload.</summary>
public sealed record MoveEvent(MoveDto Move, int? TurnSeat);

// ----- history -----

public sealed record HistorySeat(int Seat, string Name, string? BotId, int? Placement, string? Result);

public sealed record HistoryItem(
    string Code, string Name, string Variant, string State, DateTimeOffset? EndedAt, int Moves, HistorySeat[] Seats);

// ----- ai -----

public sealed record AiModelDto(string Id, string Name, string[] Variants);

public sealed record AiMoveRequest(string? Variant, string[]? Moves);

public sealed record AiMoveResponse(string Pane, int Cell, string Notation);

// ----- health -----

public sealed record HealthResponse(string Status);
