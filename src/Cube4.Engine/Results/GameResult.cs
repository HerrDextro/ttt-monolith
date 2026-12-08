namespace Cube4.Engine.Results;

/// <summary>How a game ended on the board.</summary>
public sealed class GameResult
{
    /// <summary>Board full and nobody holds a line. Everyone shares first place.</summary>
    public bool IsDraw { get; init; }

    /// <summary>Placement per seat (1 = first). Shared places repeat the number.</summary>
    public required int[] Placements { get; init; }

    /// <summary>Exactly one player holds a line.</summary>
    public bool IsCleanWin { get; init; }

    /// <summary>Seats that hold a completed line.</summary>
    public required int[] LineHolders { get; init; }

    /// <summary>The completed lines (cell indices), for highlighting.</summary>
    public required int[][] WinningLines { get; init; }

    /// <summary>Win-quality factor for the winner's rating gain: 1.0 clean, 0.6 two holders, 0.3 three holders.</summary>
    public double WinQuality => LineHolders.Length switch
    {
        <= 1 => 1.0,
        2 => 0.6,
        _ => 0.3,
    };
}

/// <summary>Placement rules shared by both variants.</summary>
public static class Placements
{
    /// <summary>
    /// Players holding a line are ranked ahead of players who don't. Among holders, the mover comes first,
    /// then the others in turn order after the mover. Non-holders share the next place.
    /// </summary>
    public static int[] Compute(int mover, IReadOnlyList<bool> holdsLine)
    {
        var n = holdsLine.Count;
        var placements = new int[n];
        var place = 1;
        for (var k = 0; k < n; k++)
        {
            var seat = (mover + k) % n;
            if (holdsLine[seat]) placements[seat] = place++;
        }
        for (var seat = 0; seat < n; seat++)
        {
            if (!holdsLine[seat]) placements[seat] = place;
        }
        return placements;
    }

    public static int[] Draw(int players) => Enumerable.Repeat(1, players).ToArray();
}
