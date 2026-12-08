using System.Collections.Concurrent;
using Cube4.Api.Models;

namespace Cube4.Api.Realtime;

/// <summary>Singleton: every room that is waiting, playing or adjourned, plus recently ended ones.</summary>
public sealed class LiveGameRegistry
{
    private readonly ConcurrentDictionary<string, LiveRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);

    public LiveRoom? Get(string code) => _rooms.GetValueOrDefault(code.Trim());

    public void Add(LiveRoom room) => _rooms[room.Code] = room;

    public void Remove(string code) => _rooms.TryRemove(code, out _);

    public ICollection<LiveRoom> All => _rooms.Values;

    /// <summary>The user's waiting or playing room (at most one), read without locks.</summary>
    public LiveRoom? ActiveRoomOf(long userId) =>
        _rooms.Values.FirstOrDefault(r => r.State.IsActive() && r.Seats.ToArray().Any(s => s.UserId == userId));

    public IEnumerable<LiveRoom> AdjournedRoomsOf(long userId) =>
        _rooms.Values.Where(r => r.State == RoomState.Adjourned && r.Seats.ToArray().Any(s => s.UserId == userId));
}
