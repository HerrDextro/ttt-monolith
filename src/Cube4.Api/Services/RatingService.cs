using Cube4.Api.Models;

namespace Cube4.Api.Services;

/// <summary>
/// OpenSkill Plackett-Luce rating update (Weng &amp; Lin 2011), for teams of one player.
/// Lower rank = better; equal ranks are shared places. Displayed rating is μ − 3σ.
/// </summary>
public static class OpenSkill
{
    public const double Mu = 25.0;
    public const double Sigma = 25.0 / 3.0;
    private const double Beta = Sigma / 2.0;
    private const double Kappa = 0.0001;
    private const double Tau = Mu / 300.0;

    public static Rating[] Rate(IReadOnlyList<Rating> ratings, IReadOnlyList<int> ranks)
    {
        var n = ratings.Count;
        // Add a little uncertainty each game so ratings keep moving (tau).
        var mu = ratings.Select(r => r.Mu).ToArray();
        var sigmaSq = ratings.Select(r => r.Sigma * r.Sigma + Tau * Tau).ToArray();

        var c = Math.Sqrt(sigmaSq.Sum(s => s + Beta * Beta));
        var expMu = mu.Select(m => Math.Exp(m / c)).ToArray();

        // sumQ[q] = Σ over players ranked at or below q of exp(μ/c)
        var sumQ = new double[n];
        var a = new int[n];
        for (var q = 0; q < n; q++)
        {
            for (var i = 0; i < n; i++)
            {
                if (ranks[i] >= ranks[q]) sumQ[q] += expMu[i];
                if (ranks[i] == ranks[q]) a[q]++;
            }
        }

        var result = new Rating[n];
        for (var i = 0; i < n; i++)
        {
            double omega = 0, delta = 0;
            for (var q = 0; q < n; q++)
            {
                if (ranks[q] > ranks[i]) continue;
                var quotient = expMu[i] / sumQ[q];
                omega += (i == q ? 1 - quotient : -quotient) / a[q];
                delta += quotient * (1 - quotient) / a[q];
            }
            var gamma = Math.Sqrt(sigmaSq[i]) / c;
            omega *= sigmaSq[i] / c;
            delta *= gamma * sigmaSq[i] / (c * c);
            var newMu = mu[i] + omega;
            var newSigma = Math.Sqrt(sigmaSq[i] * Math.Max(1 - delta, Kappa));
            result[i] = new Rating(newMu, newSigma);
        }
        return result;
    }

    /// <summary>
    /// Rates a finished game. The winners' increase in μ is scaled by <paramref name="winQuality"/>
    /// (1.0 clean, 0.6 two line holders, 0.3 three).
    /// </summary>
    public static Rating[] RateGame(IReadOnlyList<Rating> ratings, IReadOnlyList<int> placements, double winQuality)
    {
        var updated = Rate(ratings, placements);
        for (var i = 0; i < updated.Length; i++)
        {
            var gain = updated[i].Mu - ratings[i].Mu;
            if (placements[i] == 1 && gain > 0 && winQuality < 1.0)
                updated[i] = updated[i] with { Mu = ratings[i].Mu + gain * winQuality };
        }
        return updated;
    }
}
