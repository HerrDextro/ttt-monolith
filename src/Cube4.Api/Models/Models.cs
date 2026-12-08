namespace Cube4.Api.Models;

public sealed record User(long Id, string Username, string PasswordHash);

public enum RoomState
{
    Waiting,
    Playing,
    Adjourned,
    Finished,
    Abandoned,
    Closed,
}

public static class RoomStates
{
    public static string ToApi(this RoomState s) => s switch
    {
        RoomState.Waiting => "waiting",
        RoomState.Playing => "playing",
        RoomState.Adjourned => "adjourned",
        RoomState.Finished => "finished",
        RoomState.Abandoned => "abandoned",
        _ => "closed",
    };

    public static RoomState Parse(string s) => s switch
    {
        "waiting" => RoomState.Waiting,
        "playing" => RoomState.Playing,
        "adjourned" => RoomState.Adjourned,
        "finished" => RoomState.Finished,
        "abandoned" => RoomState.Abandoned,
        _ => RoomState.Closed,
    };

    public static bool IsActive(this RoomState s) => s is RoomState.Waiting or RoomState.Playing;
}

/// <summary>Seat results stored in room_seats.result.</summary>
public static class SeatResults
{
    public const string Win = "win";
    public const string Second = "second";
    public const string Loss = "loss";
    public const string Draw = "draw";
    public const string Abandoned = "abandoned";
    public const string NoResult = "no_result";
}

public sealed record RoomRow(
    long Id,
    string Code,
    string Name,
    string Variant,
    string Visibility,
    string? PasswordHash,
    bool Rated,
    string State,
    long CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EndedAt,
    DateTimeOffset? AdjournedAt);

public sealed record SeatRow(
    long RoomId,
    int Seat,
    long? UserId,
    string Name,
    string? BotId,
    int? Placement,
    string? Result,
    bool? CleanWin,
    double? RatingBefore,
    double? RatingAfter);

public sealed record MoveRow(int N, int Seat, string Pane, int Cell);

public sealed record Rating(double Mu, double Sigma)
{
    public static readonly Rating Default = new(25.0, 25.0 / 3.0);

    /// <summary>Displayed rating: μ − 3σ.</summary>
    public double Ordinal => Mu - 3 * Sigma;
}
