using Cube4.Engine;
using Cube4.Engine.Geometry;
using Cube4.Engine.Rules;

namespace Cube4.Engine.Tests;

public class GeometryTests
{
    [Fact]
    public void There_are_76_winning_lines_of_4_distinct_cells()
    {
        Assert.Equal(76, Board.Lines.Length);
        Assert.All(Board.Lines, l => Assert.Equal(4, l.Distinct().Count()));
        Assert.Equal(76, Board.Lines.Select(l => string.Join(',', l.Order())).Distinct().Count());
    }

    [Fact]
    public void Line_kinds_are_48_straight_24_planar_4_space()
    {
        var kinds = Board.Lines.Select(l =>
        {
            var a = Coord.FromIndex(l[0]);
            var b = Coord.FromIndex(l[1]);
            return Math.Abs(b.X - a.X) + Math.Abs(b.Y - a.Y) + Math.Abs(b.Z - a.Z);
        }).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(48, kinds[1]);
        Assert.Equal(24, kinds[2]);
        Assert.Equal(4, kinds[3]);
    }

    [Fact]
    public void Tesseract_has_160_squares_and_each_diagonal_pane_has_16()
    {
        var count = 0;
        foreach (var pane in Board.AllPanes)
        {
            var onPane = Enumerable.Range(0, 64).Count(c => Board.IsPlayable(Variant.Tesseract, pane, c));
            Assert.Equal(pane == PaneId.L ? 64 : 16, onPane);
            count += onPane;
        }
        Assert.Equal(160, count);
        Assert.Equal(160, new GameState(Variant.Tesseract).LegalMoves().Count);
        Assert.Equal(64, new GameState(Variant.Cube4).LegalMoves().Count);
    }

    [Fact]
    public void Sixteen_hot_cells_with_4_copies_all_others_have_2()
    {
        var hot = Enumerable.Range(0, 64).Where(Board.IsHot).ToArray();
        Assert.Equal(16, hot.Length);
        Assert.All(Enumerable.Range(0, 64), c => Assert.Contains(Board.CopiesOf[c].Length, new[] { 2, 4 }));
        foreach (var cell in hot)
        {
            var c = Coord.FromIndex(cell);
            var corner = (c.X is 0 or 3) && (c.Y is 0 or 3) && (c.Z is 0 or 3);
            var core = (c.X is 1 or 2) && (c.Y is 1 or 2) && (c.Z is 1 or 2);
            Assert.True(corner || core, $"{c} should be a corner or core cell");
        }
    }

    [Fact]
    public void Coord_index_round_trips()
    {
        for (var i = 0; i < 64; i++) Assert.Equal(i, Coord.FromIndex(i).Index);
        Assert.Equal(new Coord(3, 1, 0), Coord.FromIndex(3 + 4));
    }
}

public class NotationTests
{
    [Theory]
    [InlineData("310", 3, 1, 0)]
    [InlineData("L:310", 3, 1, 0)]
    [InlineData("000", 0, 0, 0)]
    public void Cube4_moves_parse(string text, int x, int y, int z)
    {
        Assert.True(Notation.TryParse(Variant.Cube4, text, out var move));
        Assert.Equal(PaneId.L, move!.Value.Pane);
        Assert.Equal(new Coord(x, y, z).Index, move.Value.Cell);
        Assert.Equal($"{x}{y}{z}", Notation.Format(Variant.Cube4, move.Value));
    }

    [Theory]
    [InlineData("T0:000")]
    [InlineData("400")]
    [InlineData("31")]
    [InlineData("")]
    public void Cube4_rejects_bad_moves(string text) =>
        Assert.False(Notation.TryParse(Variant.Cube4, text, out _));

    [Theory]
    [InlineData("T1:120", true)]   // x + y = 3
    [InlineData("T0:120", false)]  // x != y
    [InlineData("F0:101", true)]   // x = z
    [InlineData("S1:021", true)]   // y + z = 3
    [InlineData("S0:021", false)]
    [InlineData("X9:000", false)]
    public void Tesseract_moves_must_lie_on_their_pane(string text, bool ok)
    {
        Assert.Equal(ok, Notation.TryParse(Variant.Tesseract, text, out var move));
        if (ok) Assert.Equal(text, Notation.Format(Variant.Tesseract, move!.Value));
    }
}
