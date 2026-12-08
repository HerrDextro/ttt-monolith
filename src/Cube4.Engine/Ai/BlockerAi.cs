using Cube4.Engine.Geometry;
using Cube4.Engine.Rules;

namespace Cube4.Engine.Ai;

/// <summary>
/// Default bot. 1) Takes a win if one exists (clean wins first). 2) Avoids moves that end the game with
/// someone else ahead or that let the next player win immediately. 3) Otherwise plays randomly.
/// The simulation handles TTTesseract subtleties by itself (e.g. claiming one copy of a 2-copy cell does
/// not block it, because a 1–1 tie is a wildcard for everyone).
/// </summary>
public sealed class BlockerAi : IAiPlayer
{
    public string Id => "blocker";

    public string DisplayName => "Blocker (random + block)";

    public bool Supports(Variant variant) => true;

    public ValueTask<Move> ChooseMoveAsync(GameView view, int seat, Random rng, CancellationToken ct)
    {
        var state = view.CloneState();
        var legal = state.LegalMoves();
        if (legal.Count == 0) throw new InvalidOperationException("No legal moves.");

        Move? win = null;
        var cleanWin = false;
        var safe = new List<Move>(legal.Count);
        var next = (seat + 1) % Board.Players;

        foreach (var move in legal)
        {
            ct.ThrowIfCancellationRequested();
            var result = state.Apply(move);
            if (result is not null)
            {
                if (!result.IsDraw && result.Placements[seat] == 1)
                {
                    if (win is null || (result.IsCleanWin && !cleanWin))
                    {
                        win = move;
                        cleanWin = result.IsCleanWin;
                    }
                }
                else if (result.IsDraw)
                {
                    safe.Add(move);
                }
                // Otherwise someone else ends up ahead: never play it.
            }
            else if (!NextPlayerCanWin(state, next))
            {
                safe.Add(move);
            }
            state.Undo();
            if (cleanWin) break;
        }

        if (win is { } w) return ValueTask.FromResult(w);
        var pool = safe.Count > 0 ? safe : legal;
        return ValueTask.FromResult(pool[rng.Next(pool.Count)]);
    }

    private static bool NextPlayerCanWin(GameState state, int next)
    {
        foreach (var reply in state.LegalMoves())
        {
            var result = state.Apply(reply);
            var wins = result is { IsDraw: false } && result.Placements[next] == 1;
            state.Undo();
            if (wins) return true;
        }
        return false;
    }
}
