using System.Threading.Channels;
using Cube4.Api.Options;
using Cube4.Api.Realtime;
using Cube4.Api.Services;
using Microsoft.Extensions.Options;

namespace Cube4.Api.Background;

/// <summary>Singleton queue of rooms where a bot is to move.</summary>
public sealed class BotTurnQueue
{
    private readonly Channel<(string Code, int Moves)> _channel = Channel.CreateUnbounded<(string, int)>();

    public void Enqueue(string code, int movesSoFar) => _channel.Writer.TryWrite((code, movesSoFar));

    public ChannelReader<(string Code, int Moves)> Reader => _channel.Reader;
}

/// <summary>Plays bot turns after a short pause, each in its own scope.</summary>
public sealed class BotTurnService(
    BotTurnQueue queue, IServiceScopeFactory scopes, IOptions<GameOptions> options, TimeProvider time,
    ILogger<BotTurnService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (code, moves) in queue.Reader.ReadAllAsync(stoppingToken))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(options.Value.BotDelayMs), time, stoppingToken);
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<RoomService>().PlayBotTurnAsync(code, moves, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                }
                catch (Exception e)
                {
                    log.LogError(e, "Bot turn failed in room {Code}", code);
                }
            }, stoppingToken);
        }
    }
}

/// <summary>Ticks every live room once a second: grace timers, proposal and adjourn expiry, cleanup.</summary>
public sealed class GameClockService(
    LiveGameRegistry registry, IServiceScopeFactory scopes, TimeProvider time, ILogger<GameClockService> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await TickAllAsync(stoppingToken);
        }
    }

    public async Task TickAllAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RoomService>();
        foreach (var room in registry.All.ToArray())
        {
            try
            {
                await service.TickAsync(room, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Clock tick failed for room {Code}", room.Code);
            }
        }
    }
}
