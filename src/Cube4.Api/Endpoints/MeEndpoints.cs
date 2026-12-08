using System.Security.Claims;
using Cube4.Api.Dtos;
using Cube4.Api.Persistence;
using Cube4.Api.Serialization;
using Cube4.Api.Services;
using Cube4.Engine;
using static Cube4.Api.Endpoints.EndpointHelpers;

namespace Cube4.Api.Endpoints;

public static class MeEndpoints
{
    public static void MapMeEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api").RequireAuthorization().WithTags("Players");

        me.MapGet("/me", async (ClaimsPrincipal user, StatsRepository stats) =>
            {
                var id = user.UserId();
                return Json(new MeResponse(
                    new UserDto(id, user.Username()),
                    await stats.GetAsync(id, VariantNames.Cube4),
                    await stats.GetAsync(id, VariantNames.Tesseract)), AppJsonContext.Default.MeResponse);
            })
            .Produces<MeResponse>()
            .WithSummary("Profile, stats, rating and rank per variant.");

        me.MapGet("/me/games", (ClaimsPrincipal user, RoomService rooms) =>
                Json(rooms.MyGames(user.UserId()), AppJsonContext.Default.MyGamesResponse))
            .Produces<MyGamesResponse>()
            .WithSummary("Your active game and your adjourned games.");

        me.MapGet("/me/active-room", (ClaimsPrincipal user, RoomService rooms) =>
                rooms.MyGames(user.UserId()).Active is { } a
                    ? Json(new ActiveRoomResponse(a.Code), AppJsonContext.Default.ActiveRoomResponse)
                    : Results.NoContent())
            .Produces<ActiveRoomResponse>()
            .WithSummary("The room to rejoin, or 204.");

        me.MapGet("/leaderboard", async (string? variant, int? skip, int? take, StatsRepository stats) =>
            {
                if (!VariantNames.TryParse(variant ?? VariantNames.Cube4, out var v))
                    return Failure.BadRequest("variant_invalid", "Variant must be cube4 or tesseract.").ToResult();
                return Json(await stats.LeaderboardAsync(v.ToApi(), Math.Max(0, skip ?? 0), Math.Clamp(take ?? 50, 1, 200)),
                    AppJsonContext.Default.LeaderboardEntryArray);
            })
            .Produces<LeaderboardEntry[]>()
            .WithSummary("Players ordered by rating for one variant.");
    }
}
