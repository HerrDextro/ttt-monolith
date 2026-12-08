using Cube4.Engine;
using Cube4.Engine.Geometry;
using Cube4.Engine.Results;
using Cube4.Engine.Rules;

namespace Cube4.Engine.Tests;

internal static class G
{
    public static GameState Play(Variant v, params string[] moves)
    {
        var s = new GameState(v);
        foreach (var t in moves)
        {
            Assert.True(Notation.TryParse(v, t, out var m), $"bad move {t}");
            s.Apply(m!.Value);
        }
        return s;
    }

    public static Move M(Variant v, string t)
    {
        Assert.True(Notation.TryParse(v, t, out var m));
        return m!.Value;
    }
}

public class PlacementTests
{
    // A moves (seat 0), then B (1), then C (2).
    [Theory]
    [InlineData(0, new[] { true, false, false }, new[] { 1, 2, 2 })]  // clean
    [InlineData(0, new[] { true, false, true }, new[] { 1, 3, 2 })]   // A and C hold lines
    [InlineData(0, new[] { true, true, true }, new[] { 1, 2, 3 })]    // all three
    [InlineData(0, new[] { false, true, false }, new[] { 2, 1, 2 })]  // gift to B
    [InlineData(1, new[] { true, true, false }, new[] { 2, 1, 3 })]   // B moves; order B, C, A
    [InlineData(2, new[] { true, true, true }, new[] { 2, 3, 1 })]    // C moves; order C, A, B
    public void Placements_follow_mover_then_turn_order(int mover, bool[] holds, int[] expected) =>
        Assert.Equal(expected, Placements.Compute(mover, holds));

    [Fact]
    public void Win_quality_factors()
    {
        static GameResult R(int holders) => new()
        {
            Placements = [1, 2, 3],
            LineHolders = Enumerable.Range(0, holders).ToArray(),
            WinningLines = [],
        };
        Assert.Equal(1.0, R(1).WinQuality);
        Assert.Equal(0.6, R(2).WinQuality);
        Assert.Equal(0.3, R(3).WinQuality);
    }
}

public class Cube4RulesTests
{
    private const Variant V = Variant.Cube4;

    [Fact]
    public void Completing_a_line_is_a_clean_win_for_the_mover()
    {
        var s = G.Play(V, "000", "011", "022", "100", "111", "122", "200", "211", "222");
        Assert.False(s.IsOver);
        var result = s.Apply(G.M(V, "300"));
        Assert.NotNull(result);
        Assert.True(result!.IsCleanWin);
        Assert.Equal(new[] { 1, 2, 2 }, result.Placements);
        Assert.Equal(new[] { 0 }, result.LineHolders);
        Assert.Equal(MoveError.GameOver, s.Validate(G.M(V, "333")));
    }

    [Fact]
    public void Taken_squares_and_wrong_panes_are_rejected()
    {
        var s = G.Play(V, "000");
        Assert.Equal(MoveError.SquareTaken, s.Validate(G.M(V, "000")));
        Assert.Equal(MoveError.InvalidSquare, s.Validate(new Move(PaneId.T0, 0)));
    }

    [Fact]
    public void Undo_restores_the_position()
    {
        var s = G.Play(V, "000", "011", "022", "100", "111", "122", "200", "211", "222");
        s.Apply(G.M(V, "300"));
        s.Undo();
        Assert.False(s.IsOver);
        Assert.Equal(9, s.Moves.Count);
        Assert.Equal(-1, s.CellOwner(new Coord(3, 0, 0).Index));
        Assert.Equal(0, s.Turn);
    }
}

public class TesseractRulesTests
{
    private const Variant V = Variant.Tesseract;

    [Fact]
    public void A_tie_for_the_most_copies_is_a_wildcard_for_all_three()
    {
        var corner = 0; // (0,0,0): copies on L, T0, F0, S0
        var s = G.Play(V, "L:000", "T0:000");
        Assert.Equal(-2, s.CellOwner(corner));
        Assert.Equal(GameState.AllPlayers, s.CellMask(corner));

        s.Apply(G.M(V, "F0:000"));               // 1–1–1
        Assert.Equal(-2, s.CellOwner(corner));

        s.Apply(G.M(V, "S0:000"));               // X now has 2
        Assert.Equal(0, s.CellOwner(corner));
        Assert.Equal(new[] { 2, 1, 1 }, s.CopyCounts(corner));
    }

    [Fact]
    public void Majority_on_a_two_copy_cell()
    {
        var cell = new Coord(1, 0, 0).Index;     // copies on L and S0
        Assert.Equal(2, Board.CopiesOf[cell].Length);
        var s = G.Play(V, "L:100");
        Assert.Equal(0, s.CellOwner(cell));
        s.Apply(G.M(V, "S0:100"));               // 1–1
        Assert.Equal(-2, s.CellOwner(cell));
    }

    [Fact]
    public void Random_games_always_follow_the_placement_rule()
    {
        var rng = new Random(1234);
        var multi = 0;
        for (var game = 0; game < 300; game++)
        {
            var s = new GameState(V);
            while (!s.IsOver)
            {
                var legal = s.LegalMoves();
                s.Apply(legal[rng.Next(legal.Count)]);
            }
            var r = s.Result!;
            if (r.IsDraw) continue;
            var mover = (s.Moves.Count - 1) % 3;
            var holds = Enumerable.Range(0, 3).Select(s.HasLine).ToArray();
            Assert.Equal(r.LineHolders, Enumerable.Range(0, 3).Where(p => holds[p]).ToArray());
            Assert.Equal(Placements.Compute(mover, holds), r.Placements);
            Assert.Equal(r.LineHolders.Length == 1, r.IsCleanWin);
            if (r.LineHolders.Length > 1) multi++;
        }
        Assert.True(multi > 0, "expected at least one shared win in 300 random games");
    }
}
