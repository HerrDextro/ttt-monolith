using System.Text.Json;
using Cube4.Api.Dtos;
using Cube4.Api.Models;
using Cube4.Api.Realtime;
using Cube4.Api.Serialization;

namespace Cube4.Api.Events;

/// <summary>
/// Game events fan out through this interface. The monolith delivers them in memory to SSE streams;
/// in the microservices version this becomes a RabbitMQ publisher.
/// </summary>
public interface IGameEvents
{
    /// <summary>Sends the room's full snapshot under the given event name (seat, started, adjourn, ...).</summary>
    void RoomChanged(LiveRoom room, string eventName);

    void MovePlayed(LiveRoom room, MoveDto move);

    void LobbyChanged();
}

public static class EventNames
{
    public const string Snapshot = "snapshot";
    public const string Seat = "seat";
    public const string Started = "started";
    public const string Move = "move";
    public const string Adjourn = "adjourn";
    public const string Adjourned = "adjourned";
    public const string Resumed = "resumed";
    public const string Ended = "ended";
    public const string Rooms = "rooms";
}

public static class SseFrames
{
    public static string Frame(string eventName, string json) => $"event: {eventName}\ndata: {json}\n\n";

    public static string Snapshot(LiveRoom room, string eventName = EventNames.Snapshot) =>
        Frame(eventName, JsonSerializer.Serialize(Snapshots.Of(room), AppJsonContext.Default.RoomSnapshot));

    public const string Ping = ": ping\n\n";
}

/// <summary>Singleton: lobby SSE subscribers.</summary>
public sealed class LobbyFeed(LiveGameRegistry registry)
{
    private readonly List<SseSubscriber> _subscribers = [];
    private readonly Lock _lock = new();

    public void Add(SseSubscriber s)
    {
        lock (_lock) _subscribers.Add(s);
        s.Send(Frame());
    }

    public void Remove(SseSubscriber s)
    {
        lock (_lock) _subscribers.Remove(s);
    }

    public RoomListItem[] OpenRooms() => registry.All
        .Where(r => r.State == RoomState.Waiting && !r.IsPrivate)
        .OrderBy(r => r.CreatedAt)
        .Select(Snapshots.ListItem)
        .ToArray();

    public void Broadcast()
    {
        var frame = Frame();
        lock (_lock)
        {
            foreach (var s in _subscribers) s.Send(frame);
        }
    }

    private string Frame() =>
        SseFrames.Frame(EventNames.Rooms, JsonSerializer.Serialize(OpenRooms(), AppJsonContext.Default.RoomListItemArray));
}

public sealed class InMemoryGameEvents(LobbyFeed lobby) : IGameEvents
{
    public void RoomChanged(LiveRoom room, string eventName)
    {
        var frame = SseFrames.Snapshot(room, eventName);
        foreach (var s in room.Subscribers) s.Send(frame);
    }

    public void MovePlayed(LiveRoom room, MoveDto move)
    {
        var frame = SseFrames.Frame(EventNames.Move,
            JsonSerializer.Serialize(new MoveEvent(move, room.TurnSeat), AppJsonContext.Default.MoveEvent));
        foreach (var s in room.Subscribers) s.Send(frame);
    }

    public void LobbyChanged() => lobby.Broadcast();
}
