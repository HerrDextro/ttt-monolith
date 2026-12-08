using System.Text.Json;
using Cube4.Engine;
using Cube4.Engine.Geometry;
using Cube4.Engine.Rules;

namespace Cube4.Engine.Tests;

/// <summary>
/// Shared test vectors in /testdata are replayed by this engine and by the TypeScript engine (Vitest),
/// so both stay identical. Set CUBE4_WRITE_VECTORS=1 to regenerate the random ones.
/// </summary>
public class VectorTests
{
    public sealed record Expected(bool Over, bool Draw, int[]? Placements, bool Clean, int[] Holders);

    public sealed record Vector(string Name, string Variant, string[] Moves, Expected Result, int[] Owners);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private static string TestDataDir()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "testdata"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir ?? throw new DirectoryNotFoundException("testdata"), "testdata");
    }

    private static Vector Describe(string name, Variant variant, GameState s) => new(
        name,
        variant.ToApi(),
        s.Moves.Select(m => Notation.Format(variant, m)).ToArray(),
        new Expected(s.IsOver, s.Result?.IsDraw ?? false, s.Result?.Placements, s.Result?.IsCleanWin ?? false,
            s.Result?.LineHolders ?? []),
        Enumerable.Range(0, 64).Select(s.CellOwner).ToArray());

    [Fact]
    public void Replaying_every_vector_gives_the_recorded_result()
    {
        var files = Directory.GetFiles(TestDataDir(), "*.json");
        Assert.NotEmpty(files);
        var count = 0;
        foreach (var file in files)
        {
            var vectors = JsonSerializer.Deserialize<Vector[]>(File.ReadAllText(file), Json)!;
            foreach (var v in vectors)
            {
                Assert.True(VariantNames.TryParse(v.Variant, out var variant));
                var s = new GameState(variant);
                foreach (var t in v.Moves)
                {
                    Assert.True(Notation.TryParse(variant, t, out var m), $"{v.Name}: bad move {t}");
                    s.Apply(m!.Value);
                }
                var actual = Describe(v.Name, variant, s);
                Assert.Equal(JsonSerializer.Serialize(v, Json), JsonSerializer.Serialize(actual, Json));
                count++;
            }
        }
        Assert.True(count >= 20);
    }

    [Fact]
    public void Regenerate_vectors_when_asked()
    {
        if (Environment.GetEnvironmentVariable("CUBE4_WRITE_VECTORS") != "1") return;

        var list = new List<Vector>
        {
            Describe("cube4-clean-win", Variant.Cube4,
                G.Play(Variant.Cube4, "000", "011", "022", "100", "111", "122", "200", "211", "222", "300")),
            Describe("tesseract-wildcard-corner", Variant.Tesseract,
                G.Play(Variant.Tesseract, "L:000", "T0:000", "F0:000")),
            Describe("tesseract-majority-corner", Variant.Tesseract,
                G.Play(Variant.Tesseract, "L:000", "T0:000", "F0:000", "S0:000")),
        };

        foreach (var variant in new[] { Variant.Cube4, Variant.Tesseract })
        {
            var rng = new Random(42);
            var shared = 0;
            var plain = 0;
            for (var game = 0; game < 2000 && (plain < 10 || (variant == Variant.Tesseract && shared < 8)); game++)
            {
                var s = new GameState(variant);
                while (!s.IsOver)
                {
                    var legal = s.LegalMoves();
                    s.Apply(legal[rng.Next(legal.Count)]);
                }
                var isShared = s.Result!.LineHolders.Length > 1;
                if (isShared && shared < 8)
                {
                    list.Add(Describe($"{variant.ToApi()}-random-shared-{shared++}", variant, s));
                }
                else if (!isShared && plain < 10)
                {
                    list.Add(Describe($"{variant.ToApi()}-random-{plain++}", variant, s));
                }
            }
        }

        var path = Path.Combine(TestDataDir(), "vectors.json");
        File.WriteAllText(path, "[\n" + string.Join(",\n", list.Select(v => JsonSerializer.Serialize(v, Json))) + "\n]\n");
    }
}
