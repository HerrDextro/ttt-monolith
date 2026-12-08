using Cube4.Engine.Geometry;
using Cube4.Engine.Results;

namespace Cube4.Engine.Rules;

/// <summary>
/// Mutable game position for either variant with 3 players. Seat <c>moves % 3</c> is to move.
/// Cell ownership: the player holding the most copies of a cell owns it; a tie for the most makes the
/// cell a wildcard that counts for all three players.
/// </summary>
public sealed class GameState
{
    /// <summary>Bit mask meaning "counts for every player".</summary>
    public const byte AllPlayers = 0b111;

    private readonly sbyte[] _marks;     // 7 × 64, -1 = empty
    private readonly byte[] _cellMask;   // 64, bit p = cell counts for player p
    private readonly List<Move> _moves;

    public GameState(Variant variant)
    {
        Variant = variant;
        _marks = new sbyte[Board.PaneCount * Board.Cells];
        Array.Fill(_marks, (sbyte)-1);
        _cellMask = new byte[Board.Cells];
        _moves = new List<Move>(Board.SquareCount(variant));
    }

    private GameState(GameState other)
    {
        Variant = other.Variant;
        _marks = (sbyte[])other._marks.Clone();
        _cellMask = (byte[])other._cellMask.Clone();
        _moves = new List<Move>(other._moves);
        Result = other.Result;
    }

    public Variant Variant { get; }

    public IReadOnlyList<Move> Moves => _moves;

    /// <summary>Seat to move (0, 1 or 2).</summary>
    public int Turn => _moves.Count % Board.Players;

    public GameResult? Result { get; private set; }

    public bool IsOver => Result is not null;

    public int SquareCount => Board.SquareCount(Variant);

    public GameState Clone() => new(this);

    /// <summary>Builds a position by playing the moves in order.</summary>
    public static GameState Replay(Variant variant, IEnumerable<Move> moves)
    {
        var state = new GameState(variant);
        foreach (var m in moves) state.Apply(m);
        return state;
    }

    /// <summary>The seat that claimed the square, or -1.</summary>
    public int MarkAt(PaneId pane, int cell) => _marks[Board.SquareIndex(pane, cell)];

    public MoveError Validate(Move move)
    {
        if (IsOver) return MoveError.GameOver;
        if (!Board.IsPlayable(Variant, move.Pane, move.Cell)) return MoveError.InvalidSquare;
        if (_marks[Board.SquareIndex(move.Pane, move.Cell)] >= 0) return MoveError.SquareTaken;
        return MoveError.None;
    }

    /// <summary>Plays a move for the seat to move. Returns the result if the game ended.</summary>
    public GameResult? Apply(Move move)
    {
        var error = Validate(move);
        if (error != MoveError.None) throw new InvalidOperationException($"Illegal move: {error}");

        var mover = Turn;
        _marks[Board.SquareIndex(move.Pane, move.Cell)] = (sbyte)mover;
        _cellMask[move.Cell] = ComputeMask(move.Cell);
        _moves.Add(move);
        Result = Evaluate(mover, move.Cell);
        return Result;
    }

    /// <summary>Takes back the last move.</summary>
    public void Undo()
    {
        if (_moves.Count == 0) return;
        var move = _moves[^1];
        _moves.RemoveAt(_moves.Count - 1);
        _marks[Board.SquareIndex(move.Pane, move.Cell)] = -1;
        _cellMask[move.Cell] = ComputeMask(move.Cell);
        Result = null;
    }

    /// <summary>Bit p set = the cell counts for player p.</summary>
    public byte CellMask(int cell) => _cellMask[cell];

    /// <summary>-1 nobody, 0..2 a single owner, -2 wildcard (tie for the most).</summary>
    public int CellOwner(int cell) => _cellMask[cell] switch
    {
        0 => -1,
        1 => 0,
        2 => 1,
        4 => 2,
        _ => -2,
    };

    /// <summary>Marks per player among the cell's copies.</summary>
    public int[] CopyCounts(int cell)
    {
        var counts = new int[Board.Players];
        foreach (var pane in Board.CopiesOf[cell])
        {
            if (Variant == Variant.Cube4 && pane != PaneId.L) continue;
            var m = _marks[Board.SquareIndex(pane, cell)];
            if (m >= 0) counts[m]++;
        }
        return counts;
    }

    public bool HasLine(int player)
    {
        var bit = 1 << player;
        foreach (var line in Board.Lines)
        {
            if ((_cellMask[line[0]] & _cellMask[line[1]] & _cellMask[line[2]] & _cellMask[line[3]] & bit) != 0)
                return true;
        }
        return false;
    }

    public List<Move> LegalMoves()
    {
        var list = new List<Move>(SquareCount - _moves.Count);
        if (IsOver) return list;
        var panes = Variant == Variant.Cube4 ? [PaneId.L] : Board.AllPanes;
        foreach (var pane in panes)
        {
            for (var cell = 0; cell < Board.Cells; cell++)
            {
                if (Board.IsPlayable(Variant, pane, cell) && _marks[Board.SquareIndex(pane, cell)] < 0)
                    list.Add(new Move(pane, cell));
            }
        }
        return list;
    }

    private byte ComputeMask(int cell)
    {
        var counts = CopyCounts(cell);
        var max = Math.Max(counts[0], Math.Max(counts[1], counts[2]));
        if (max == 0) return 0;
        byte mask = 0;
        var leaders = 0;
        for (var p = 0; p < Board.Players; p++)
        {
            if (counts[p] == max) { mask |= (byte)(1 << p); leaders++; }
        }
        return leaders == 1 ? mask : AllPlayers;
    }

    private GameResult? Evaluate(int mover, int changedCell)
    {
        // Before this move no line was complete (the game would have ended), so only lines through
        // the changed cell can be complete now.
        var holds = new bool[Board.Players];
        var winning = new List<int[]>();
        foreach (var li in Board.LinesThroughCell[changedCell])
        {
            var line = Board.Lines[li];
            var m = _cellMask[line[0]] & _cellMask[line[1]] & _cellMask[line[2]] & _cellMask[line[3]];
            if (m == 0) continue;
            winning.Add(line);
            for (var p = 0; p < Board.Players; p++)
            {
                if ((m & (1 << p)) != 0) holds[p] = true;
            }
        }

        if (winning.Count > 0)
        {
            var holders = Enumerable.Range(0, Board.Players).Where(p => holds[p]).ToArray();
            return new GameResult
            {
                Placements = Placements.Compute(mover, holds),
                IsCleanWin = holders.Length == 1,
                LineHolders = holders,
                WinningLines = winning.ToArray(),
            };
        }

        if (_moves.Count == SquareCount)
        {
            return new GameResult
            {
                IsDraw = true,
                Placements = Results.Placements.Draw(Board.Players),
                LineHolders = [],
                WinningLines = [],
            };
        }
        return null;
    }
}
