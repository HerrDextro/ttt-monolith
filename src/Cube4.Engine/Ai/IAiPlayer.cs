using Cube4.Engine.Rules;

namespace Cube4.Engine.Ai;

/// <summary>
/// A bot. Implementations must be stateless between calls so one instance can serve every game.
/// Register new bots explicitly (no assembly scanning) so Native AOT keeps working.
/// </summary>
public interface IAiPlayer
{
    /// <summary>Stable id used in URLs and stored on the seat, e.g. "blocker".</summary>
    string Id { get; }

    /// <summary>Name shown to players.</summary>
    string DisplayName { get; }

    bool Supports(Variant variant);

    /// <summary>Picks a legal move for <paramref name="seat"/>, which is the seat to move.</summary>
    ValueTask<Move> ChooseMoveAsync(GameView view, int seat, Random rng, CancellationToken ct);
}
