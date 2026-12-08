using System.Diagnostics.CodeAnalysis;
using Cube4.Engine.Rules;

namespace Cube4.Engine.Geometry;

/// <summary>
/// Metric move notation. Cube4: "xyz" (e.g. "310"). TTTesseract: "pane:xyz" (e.g. "T1:120").
/// "L:310" is accepted for Cube4 too. The Imperial (old paper) notation is a frontend display concern.
/// </summary>
public static class Notation
{
    public static string Format(Variant variant, Move move)
    {
        var cell = Coord.FromIndex(move.Cell).ToString();
        return variant == Variant.Cube4 ? cell : $"{move.Pane}:{cell}";
    }

    public static bool TryParsePane(string? s, out PaneId pane)
    {
        switch (s?.Trim().ToUpperInvariant())
        {
            case "L": pane = PaneId.L; return true;
            case "T0": pane = PaneId.T0; return true;
            case "T1": pane = PaneId.T1; return true;
            case "F0": pane = PaneId.F0; return true;
            case "F1": pane = PaneId.F1; return true;
            case "S0": pane = PaneId.S0; return true;
            case "S1": pane = PaneId.S1; return true;
            default: pane = default; return false;
        }
    }

    /// <summary>Parses a move and checks that the square exists in the variant (not that it is empty).</summary>
    public static bool TryParse(Variant variant, string? text, [NotNullWhen(true)] out Move? move)
    {
        move = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        var pane = PaneId.L;
        var colon = s.IndexOf(':');
        if (colon >= 0)
        {
            if (!TryParsePane(s[..colon], out pane)) return false;
            s = s[(colon + 1)..];
        }
        if (s.Length != 3) return false;
        var x = s[0] - '0';
        var y = s[1] - '0';
        var z = s[2] - '0';
        var c = new Coord(x, y, z);
        if (!c.IsValid || !Board.IsPlayable(variant, pane, c.Index)) return false;
        move = new Move(pane, c.Index);
        return true;
    }
}
