using System.Security.Claims;
using Cube4.Api.Dtos;
using Cube4.Api.Events;
using Cube4.Api.Realtime;
using Cube4.Api.Serialization;
using Cube4.Api.Services;
using static Cube4.Api.Endpoints.EndpointHelpers;

namespace Cube4.Api.Endpoints;

public static class RoomEndpoints
{
    public static void MapRoomEndpoints(this IEndpointRouteBuilder app)
    {
        var rooms = app.MapGroup("/api/rooms").RequireAuthorization().WithTags("Rooms");

        rooms.MapGet("/", (LobbyFeed lobby) => Json(lobby.OpenRooms(), AppJsonContext.Default.RoomListItemArray))
            .Produces<RoomListItem[]>()
            .WithSummary("Open public rooms waiting for players.");

        rooms.MapPost("/", async (CreateRoomRequest req, ClaimsPrincipal user, RoomService service) =>
                From(await service.CreateAsync(user.UserId(), user.Username(), req), AppJsonContext.Default.CreateRoomResponse, 201))
            .Produces<CreateRoomResponse>(201)
            .WithSummary("Create a room; the creator takes a seat.");

        rooms.MapPost("/{code}/join", async (string code, JoinRoomRequest? req, ClaimsPrincipal user, RoomService service) =>
                NoContent(await service.JoinAsync(user.UserId(), user.Username(), code, req ?? new JoinRoomRequest(null))))
            .RequireRateLimiting(RateLimits.Join)
            .WithSummary("Take a seat. Private rooms need the password.");

        rooms.MapPost("/{code}/bots", async (string code, AddBotRequest? req, ClaimsPrincipal user, RoomService service) =>
                NoContent(await service.AddBotAsync(user.UserId(), code, req ?? new AddBotRequest(null))))
            .WithSummary("Creator only: a bot takes the next free seat.");

        rooms.MapDelete("/{code}/bots/{seat:int}", async (string code, int seat, ClaimsPrincipal user, RoomService service) =>
                NoContent(await service.RemoveBotAsync(user.UserId(), code, seat)))
            .WithSummary("Creator only: remove a bot before the game starts.");

        rooms.MapPost("/{code}/leave", async (string code, ClaimsPrincipal user, RoomService service) =>
                NoContent(await service.LeaveAsync(user.UserId(), code)))
            .WithSummary("Before the start: free the seat. During the game: abandon it.");

        rooms.MapPost("/{code}/adjourn", async (string code, ClaimsPrincipal user, RoomService service) =>
                NoContent(await service.ProposeAdjournAsync(user.UserId(), code)))
            .WithSummary("Propose adjourning, or accept a proposal.");

        rooms.MapDelete("/{code}/adjourn", async (string code, ClaimsPrincipal user, RoomService service) =>
                NoContent(await service.DeclineAdjournAsync(user.UserId(), code)))
            .WithSummary("Decline or withdraw an adjourn proposal.");

        rooms.MapGet("/{code}", async (string code, ClaimsPrincipal user, RoomService service) =>
                From(await service.SnapshotAsync(user.UserId(), code), AppJsonContext.Default.RoomSnapshot))
            .Produces<RoomSnapshot>()
            .WithSummary("Full snapshot of a room.");

        rooms.MapPost("/{code}/moves", async (string code, MoveRequest req, ClaimsPrincipal user, RoomService service) =>
                NoContent(await service.PlayMoveAsync(user.UserId(), code, req)))
            .RequireRateLimiting(RateLimits.Moves)
            .WithSummary("Play a move. moveNumber must be the next move's number.");

        rooms.MapGet("/{code}/events", async (string code, HttpContext ctx, ClaimsPrincipal user, RoomService service) =>
            {
                var userId = user.UserId();
                var subscriber = new SseSubscriber(userId);
                var connected = await service.ConnectAsync(userId, code, subscriber);
                if (!connected.Ok)
                {
                    await connected.Failure!.ToResult().ExecuteAsync(ctx);
                    return;
                }
                try
                {
                    await StreamAsync(ctx, subscriber, ctx.RequestAborted);
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    await service.DisconnectAsync(userId, connected.Value!, subscriber);
                }
            })
            .WithSummary("Server-Sent Events for a room (snapshot, seat, started, move, adjourn, adjourned, resumed, ended).");

        app.MapGet("/api/lobby/events", async (HttpContext ctx, ClaimsPrincipal user, LobbyFeed lobby) =>
            {
                var subscriber = new SseSubscriber(user.UserId());
                lobby.Add(subscriber);
                try
                {
                    await StreamAsync(ctx, subscriber, ctx.RequestAborted);
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    lobby.Remove(subscriber);
                }
            })
            .RequireAuthorization()
            .WithTags("Rooms")
            .WithSummary("Server-Sent Events: the list of open public rooms (event \"rooms\").");
    }
}
