namespace Cube4.Engine.Geometry;

/// <summary>Static geometry of the cube: panes, squares, copies of each cell and the 76 winning lines.</summary>
public static class Board
{
    public const int Size = 4;
    public const int Cells = 64;
    public const int Players = 3;
    public const int PaneCount = 7;

    /// <summary>Every pane, layer first.</summary>
    public static readonly PaneId[] AllPanes =
        [PaneId.L, PaneId.T0, PaneId.T1, PaneId.F0, PaneId.F1, PaneId.S0, PaneId.S1];

    /// <summary>The six diagonal panes.</summary>
    public static readonly PaneId[] DiagonalPanes =
        [PaneId.T0, PaneId.T1, PaneId.F0, PaneId.F1, PaneId.S0, PaneId.S1];

    /// <summary>For each cell, the panes holding a copy of it (always starting with L).</summary>
    public static readonly PaneId[][] CopiesOf;

    /// <summary>The 76 winning lines, each four cell indices.</summary>
    public static readonly int[][] Lines;

    /// <summary>For each cell, the indices into <see cref="Lines"/> of the lines through it.</summary>
    public static readonly int[][] LinesThroughCell;

    static Board()
    {
        CopiesOf = new PaneId[Cells][];
        for (var cell = 0; cell < Cells; cell++)
        {
            var copies = new List<PaneId>(4);
            foreach (var pane in AllPanes)
            {
                if (OnPane(pane, cell)) copies.Add(pane);
            }
            CopiesOf[cell] = copies.ToArray();
        }

        var lines = new List<int[]>(76);
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            // Keep one direction per axis pair: the first non-zero component must be positive.
            var first = dx != 0 ? dx : dy != 0 ? dy : dz;
            if (first <= 0) continue;
            for (var x = 0; x < Size; x++)
            for (var y = 0; y < Size; y++)
            for (var z = 0; z < Size; z++)
            {
                var pts = new int[4];
                var ok = true;
                for (var i = 0; i < 4; i++)
                {
                    var c = new Coord(x + dx * i, y + dy * i, z + dz * i);
                    if (!c.IsValid) { ok = false; break; }
                    pts[i] = c.Index;
                }
                if (ok) lines.Add(pts);
            }
        }
        Lines = lines.ToArray();

        var through = new List<int>[Cells];
        for (var i = 0; i < Cells; i++) through[i] = [];
        for (var li = 0; li < Lines.Length; li++)
        {
            foreach (var cell in Lines[li]) through[cell].Add(li);
        }
        LinesThroughCell = through.Select(l => l.ToArray()).ToArray();
    }

    /// <summary>Whether the pane holds a square for the cell.</summary>
    public static bool OnPane(PaneId pane, int cell)
    {
        var c = Coord.FromIndex(cell);
        return pane switch
        {
            PaneId.L => true,
            PaneId.T0 => c.X == c.Y,
            PaneId.T1 => c.X + c.Y == 3,
            PaneId.F0 => c.X == c.Z,
            PaneId.F1 => c.X + c.Z == 3,
            PaneId.S0 => c.Y == c.Z,
            PaneId.S1 => c.Y + c.Z == 3,
            _ => false,
        };
    }

    /// <summary>Hot cells have 4 copies (the 8 corners and the 8 inner-core cells).</summary>
    public static bool IsHot(int cell) => CopiesOf[cell].Length == 4;

    /// <summary>Flat index of a square in a 7 × 64 table.</summary>
    public static int SquareIndex(PaneId pane, int cell) => (int)pane * Cells + cell;

    /// <summary>Number of playable squares in a variant.</summary>
    public static int SquareCount(Variant variant) => variant == Variant.Cube4 ? 64 : 160;

    /// <summary>Whether (pane, cell) is a playable square in the variant.</summary>
    public static bool IsPlayable(Variant variant, PaneId pane, int cell) =>
        (uint)cell < Cells &&
        (variant == Variant.Cube4 ? pane == PaneId.L : (uint)pane < PaneCount && OnPane(pane, cell));
}
