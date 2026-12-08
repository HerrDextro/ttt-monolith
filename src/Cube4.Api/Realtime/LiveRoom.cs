using System.Threading.Channels;
using Cube4.Api.Models;
using Cube4.Engine;
using Cube4.Engine.Results;
using Cube4.Engine.Rules;

namespace Cube4.Api.Realtime;

public sealed class LiveSeat
{
    public long? UserId { get; init; }
    public required string Name { get; init; }
    public string? BotId { get; init; }
    public bool IsBot => BotId is not null;

    /// <summary>Open SSE streams of this user on this room.</summary>
    public int Connections { get; set; }

    /// <summary>Set while the player is disconnected and the grace timer runs.</summary>
    public DateTimeOffset? GraceEndsAt { get; set; }

    public bool IsOnline => IsBot || Connections > 0;
}

public sealed class AdjournProposal
{
    public required long ProposedBy { get; init; }
    public HashSet<long> Accepted { get; } = [];
    public required DateTimeOffset ExpiresAt { get; init; }
}

/// <summary>Per-seat outcome of a finished room, as shown in snapshots.</summary>
public sealed record SeatOutcome(int? Placement, string Result, double? RatingBefore, double? RatingAfter);

public sealed class RoomOutcome
{
    public required string Outcome { get; init; } // win, draw, abandoned, expired
    public GameResult? Board { get; init; }
    public required SeatOutcome[] Seats { get; init; }
}

/// <summary>
/// A room that is waiting, playing or adjourned (or just ended), kept in memory. Every read and write of its
/// state happens while holding <see cref="Gate"/>.
/// </summary>
public sealed class LiveRoom
{
    public required long Id { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required Variant Variant { get; init; }
    public required bool IsPrivate { get; init; }
    public string? PasswordHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public long CreatedBy { get; set; }
    public RoomState State { get; set; } = RoomState.Waiting;
    public bool Rated { get; set; } = true;
    public DateTimeOffset LastActivity { get; set; }
    public DateTimeOffset? AdjournedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Waiting: in join order. From the start of the game: index = seat.</summary>
    public List<LiveSeat> Seats { get; } = [];

    public GameState? Game { get; set; }
    public AdjournProposal? Adjourn { get; set; }
    public RoomOutcome? Outcome { get; set; }

    public SemaphoreSlim Gate { get; } = new(1, 1);

    public List<SseSubscriber> Subscribers { get; } = [];

    public int? TurnSeat => State == RoomState.Playing && Game is { IsOver: false } g ? g.Turn : null;

    public int SeatOf(long userId) => Seats.FindIndex(s => s.UserId == userId);

    public IEnumerable<LiveSeat> Humans => Seats.Where(s => !s.IsBot);

    public async Task<IDisposable> LockAsync(CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct);
        return new Releaser(Gate);
    }

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) gate.Release();
        }
    }
}

/// <summary>One open SSE stream. Events are pre-formatted frames written by the room.</summary>
public sealed class SseSubscriber(long userId)
{
    public long UserId { get; } = userId;

    public Channel<string> Frames { get; } = Channel.CreateBounded<string>(
        new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Send(string frame) => Frames.Writer.TryWrite(frame);
}
