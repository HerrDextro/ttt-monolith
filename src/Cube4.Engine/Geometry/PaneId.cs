namespace Cube4.Engine.Geometry;

/// <summary>
/// The panes a square can sit on. <see cref="L"/> is the layer through the cell (layer z).
/// The diagonal panes come in X-shaped pairs seen from the top, front and side.
/// </summary>
public enum PaneId : byte
{
    /// <summary>The layer of the cell.</summary>
    L = 0,
    /// <summary>x = y (seen from the top).</summary>
    T0 = 1,
    /// <summary>x + y = 3 (seen from the top).</summary>
    T1 = 2,
    /// <summary>x = z (seen from the front).</summary>
    F0 = 3,
    /// <summary>x + z = 3 (seen from the front).</summary>
    F1 = 4,
    /// <summary>y = z (seen from the side).</summary>
    S0 = 5,
    /// <summary>y + z = 3 (seen from the side).</summary>
    S1 = 6,
}
