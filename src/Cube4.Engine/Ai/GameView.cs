using Cube4.Engine.Rules;

namespace Cube4.Engine.Ai;

/// <summary>Read-only view of a position handed to bots. Bots work on copies, never on the live game.</summary>
public sealed class GameView
{
    private readonly GameState _state;

    public GameView(GameState state) => _state = state;

    public Variant Variant => _state.Variant;

    public IReadOnlyList<Move> Moves => _state.Moves;

    public int Turn => _state.Turn;

    public bool IsOver => _state.IsOver;

    public IReadOnlyList<Move> LegalMoves() => _state.LegalMoves();

    /// <summary>A private copy the bot may mutate freely (Apply/Undo).</summary>
    public GameState CloneState() => _state.Clone();

    /// <summary>A new view with the move applied.</summary>
    public GameView Simulate(Move move)
    {
        var copy = _state.Clone();
        copy.Apply(move);
        return new GameView(copy);
    }
}
