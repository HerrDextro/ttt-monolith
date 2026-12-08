using System.Text.Json;
using System.Text.Json.Serialization;
using Cube4.Api.Dtos;

namespace Cube4.Api.Serialization;

/// <summary>Source-generated JSON metadata for every type the API reads or writes (required for Native AOT).</summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(AuthResponse))]
[JsonSerializable(typeof(MeResponse))]
[JsonSerializable(typeof(LeaderboardEntry[]))]
[JsonSerializable(typeof(ActiveRoomResponse))]
[JsonSerializable(typeof(MyGamesResponse))]
[JsonSerializable(typeof(CreateRoomRequest))]
[JsonSerializable(typeof(CreateRoomResponse))]
[JsonSerializable(typeof(JoinRoomRequest))]
[JsonSerializable(typeof(AddBotRequest))]
[JsonSerializable(typeof(MoveRequest))]
[JsonSerializable(typeof(RoomListItem[]))]
[JsonSerializable(typeof(RoomSnapshot))]
[JsonSerializable(typeof(MoveEvent))]
[JsonSerializable(typeof(HistoryItem[]))]
[JsonSerializable(typeof(AiModelDto[]))]
[JsonSerializable(typeof(AiMoveRequest))]
[JsonSerializable(typeof(AiMoveResponse))]
[JsonSerializable(typeof(HealthResponse))]
public sealed partial class AppJsonContext : JsonSerializerContext;
