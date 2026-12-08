using System.Text.Json.Serialization.Metadata;
using Cube4.Api.Events;
using Cube4.Api.Realtime;
using Cube4.Api.Services;

namespace Cube4.Api.Endpoints;

public static class RateLimits
{
    public const string Login = "login";
    public const string Register = "register";
    public const string Join = "join";
    public const string Moves = "moves";
    public const string Ai = "ai";
}

internal static class EndpointHelpers
{
    public static IResult Json<T>(T value, JsonTypeInfo<T> info, int status = 200) =>
        Results.Json(value, info, statusCode: status);

    public static IResult From<T>(Outcome<T> outcome, JsonTypeInfo<T> info, int status = 200) =>
        outcome.Ok ? Json(outcome.Value!, info, status) : outcome.Failure!.ToResult();

    public static IResult NoContent(Outcome<Done> outcome) =>
        outcome.Ok ? Results.NoContent() : outcome.Failure!.ToResult();

    /// <summary>Streams pre-formatted SSE frames until the client disconnects or the channel completes.</summary>
    public static async Task StreamAsync(HttpContext ctx, SseSubscriber subscriber, CancellationToken ct)
    {
        ctx.Response.Headers.ContentType = "text/event-stream";
        ctx.Response.Headers.CacheControl = "no-cache";
        ctx.Response.Headers["X-Accel-Buffering"] = "no";
        await ctx.Response.WriteAsync(": connected\n\n", ct);
        await ctx.Response.Body.FlushAsync(ct);

        var reader = subscriber.Frames.Reader;
        while (!ct.IsCancellationRequested)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                if (!await reader.WaitToReadAsync(wait.Token)) break;
                while (reader.TryRead(out var frame)) await ctx.Response.WriteAsync(frame, ct);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await ctx.Response.WriteAsync(SseFrames.Ping, ct);
            }
            await ctx.Response.Body.FlushAsync(ct);
        }
    }
}
