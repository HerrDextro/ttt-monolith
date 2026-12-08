using System.Security.Claims;
using Cube4.Api.Dtos;
using Cube4.Api.Persistence;
using Cube4.Api.Serialization;
using Cube4.Api.Services;
using Cube4.Engine;
using Cube4.Engine.Ai;
using Cube4.Engine.Geometry;
using Cube4.Engine.Rules;
using static Cube4.Api.Endpoints.EndpointHelpers;

namespace Cube4.Api.Endpoints;

public static class HistoryEndpoints
{
    public static void MapHistoryEndpoints(this IEndpointRouteBuilder app)
    {
        var history = app.MapGroup("/api/history").RequireAuthorization().WithTags("History");

        history.MapGet("/", async (string? variant, string? user, int? skip, int? take, ClaimsPrincipal me,
                RoomRepository rooms, UserRepository users) =>
            {
                string? v = null;
                if (!string.IsNullOrEmpty(variant))
                {
                    if (!VariantNames.TryParse(variant, out var parsed))
                        return Failure.BadRequest("variant_invalid", "Variant must be cube4 or tesseract.").ToResult();
                    v = parsed.ToApi();
                }
                long? userId = me.UserId();
                if (user == "*") userId = null;
                else if (!string.IsNullOrWhiteSpace(user))
                {
                    var found = await users.FindByNormalizedNameAsync(AuthService.Normalize(user));
                    if (found is null) return Failure.NotFound("user_not_found", "There is no such player.").ToResult();
                    userId = found.Id;
                }
                return Json(await rooms.HistoryAsync(v, userId, Math.Max(0, skip ?? 0), Math.Clamp(take ?? 30, 1, 100)),
                    AppJsonContext.Default.HistoryItemArray);
            })
            .Produces<HistoryItem[]>()
            .WithSummary("Finished games: yours by default, any player's with ?user=name, everyone's with ?user=*.");

        history.MapGet("/{code}", async (string code, RoomService service) =>
                From(await service.SnapshotFromDbAsync(code), AppJsonContext.Default.RoomSnapshot))
            .Produces<RoomSnapshot>()
            .WithSummary("All moves, placements and rating changes of a game. Anyone can watch any game.");
    }
}

public static class AiEndpoints
{
    public static void MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        var ai = app.MapGroup("/api/ai").RequireAuthorization().WithTags("AI");

        ai.MapGet("/models", (IEnumerable<IAiPlayer> bots) =>
                Json(bots.Select(b => new AiModelDto(b.Id, b.DisplayName,
                    new[] { Variant.Cube4, Variant.Tesseract }.Where(b.Supports).Select(v => v.ToApi()).ToArray())).ToArray(),
                    AppJsonContext.Default.AiModelDtoArray))
            .Produces<AiModelDto[]>()
            .WithSummary("Available bots.");

        ai.MapPost("/{id}/move", async (string id, AiMoveRequest req, IEnumerable<IAiPlayer> bots, CancellationToken ct) =>
            {
                var bot = bots.FirstOrDefault(b => b.Id == id);
                if (bot is null) return Failure.NotFound("unknown_bot", "There is no such bot.").ToResult();
                if (!VariantNames.TryParse(req.Variant, out var variant) || !bot.Supports(variant))
                    return Failure.BadRequest("variant_invalid", "Unsupported variant.").ToResult();

                var state = new GameState(variant);
                foreach (var text in req.Moves ?? [])
                {
                    if (!Notation.TryParse(variant, text, out var m) || state.Validate(m.Value) != MoveError.None)
                        return Failure.BadRequest("invalid_moves", $"Illegal move in the list: {text}").ToResult();
                    state.Apply(m.Value);
                }
                if (state.IsOver) return Failure.Conflict("game_over", "The game is already over.").ToResult();

                var move = await bot.ChooseMoveAsync(new GameView(state), state.Turn, Random.Shared, ct);
                return Json(new AiMoveResponse(move.Pane.ToString(), move.Cell, Notation.Format(variant, move)),
                    AppJsonContext.Default.AiMoveResponse);
            })
            .RequireRateLimiting(RateLimits.Ai)
            .Produces<AiMoveResponse>()
            .WithSummary("Ask a bot for a move in a position (used by local games).");
    }
}
