namespace Cube4.Engine;

/// <summary>The two game variants. Both are 4-in-a-row on a 4×4×4 cube for exactly 3 players.</summary>
public enum Variant
{
    /// <summary>Plain 3D tic-tac-toe: 64 squares, one per cell.</summary>
    Cube4,

    /// <summary>TTTesseract: 64 layer squares plus 96 diagonal-pane squares; cells resolve by majority.</summary>
    Tesseract,
}

public static class VariantNames
{
    public const string Cube4 = "cube4";
    public const string Tesseract = "tesseract";

    public static string ToApi(this Variant v) => v == Variant.Cube4 ? Cube4 : Tesseract;

    public static bool TryParse(string? s, out Variant variant)
    {
        switch (s?.Trim().ToLowerInvariant())
        {
            case Cube4:
                variant = Variant.Cube4;
                return true;
            case Tesseract:
                variant = Variant.Tesseract;
                return true;
            default:
                variant = default;
                return false;
        }
    }
}
