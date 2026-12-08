using Cube4.Engine.Geometry;

namespace Cube4.Engine.Rules;

/// <summary>A move claims one square: a pane plus the cell it represents.</summary>
public readonly record struct Move(PaneId Pane, int Cell)
{
    public Coord Coord => Coord.FromIndex(Cell);

    public static Move At(PaneId pane, int x, int y, int z) => new(pane, new Coord(x, y, z).Index);
}

public enum MoveError
{
    None,
    GameOver,
    InvalidSquare,
    SquareTaken,
}
