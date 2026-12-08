using Cube4.Engine;
using Cube4.Engine.Ai;
using Cube4.Engine.Geometry;
using Cube4.Engine.Rules;

namespace Cube4.Engine.Tests;

public class AiTests
{
    private readonly BlockerAi _ai = new();

    [Fact]
    public async Task Blocker_takes_an_available_win()
    {
        var s = G.Play(Variant.Cube4, "000", "011", "022", "100", "111", "122", "200", "211", "233");
        for (var seed = 0; seed < 20; seed++)
        {
            var move = await _ai.ChooseMoveAsync(new GameView(s), s.Turn, new Random(seed), default);
            Assert.Equal("300", Notation.Format(Variant.Cube4, move));
        }
    }

    [Fact]
    public async Task Blocker_blocks_the_next_players_immediate_win()
    {
        // Δ (seat 2) holds 002, 102, 202. O (seat 1) is to move and must take 302.
        var s = G.Play(Variant.Cube4, "030", "013", "002", "130", "113", "102", "033", "310", "202", "320");
        Assert.Equal(1, s.Turn);
        for (var seed = 0; seed < 20; seed++)
        {
            var move = await _ai.ChooseMoveAsync(new GameView(s), s.Turn, new Random(seed), default);
            Assert.Equal("302", Notation.Format(Variant.Cube4, move));
        }
    }

    [Fact]
    public async Task Bot_games_finish_in_both_variants()
    {
        foreach (var variant in new[] { Variant.Cube4, Variant.Tesseract })
        {
            var rng = new Random(7);
            var s = new GameState(variant);
            while (!s.IsOver)
            {
                var move = await _ai.ChooseMoveAsync(new GameView(s), s.Turn, rng, default);
                Assert.Equal(MoveError.None, s.Validate(move));
                s.Apply(move);
            }
        }
    }
}
