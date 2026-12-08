namespace Cube4.Engine.Geometry;

/// <summary>
/// A cell of the 4×4×4 cube. 0-based, origin at the bottom-left of the first grid:
/// x = column (left → right), y = row (bottom → top), z = grid/layer (first = bottom).
/// </summary>
public readonly record struct Coord(int X, int Y, int Z)
{
    /// <summary>Cell index 0..63: x + 4y + 16z.</summary>
    public int Index => X + 4 * Y + 16 * Z;

    public bool IsValid => (uint)X < 4 && (uint)Y < 4 && (uint)Z < 4;

    public static Coord FromIndex(int index) => new(index & 3, (index >> 2) & 3, index >> 4);

    /// <summary>Metric notation: three digits "xyz".</summary>
    public override string ToString() => $"{X}{Y}{Z}";
}
