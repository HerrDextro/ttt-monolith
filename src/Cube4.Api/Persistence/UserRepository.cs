using Cube4.Api.Dtos;
using Cube4.Api.Models;

namespace Cube4.Api.Persistence;

public sealed class UserRepository(Db db)
{
    public async Task<User?> FindByNormalizedNameAsync(string norm)
    {
        await using var cmd = await db.CommandAsync(
            "SELECT id, username, password_hash FROM users WHERE username_norm = $n", ("$n", norm));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new User(r.GetInt64(0), r.GetString(1), r.GetString(2)) : null;
    }

    public async Task<User?> FindByIdAsync(long id)
    {
        await using var cmd = await db.CommandAsync(
            "SELECT id, username, password_hash FROM users WHERE id = $id", ("$id", id));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new User(r.GetInt64(0), r.GetString(1), r.GetString(2)) : null;
    }

    /// <summary>Returns the new id, or null when the name is taken.</summary>
    public async Task<long?> CreateAsync(string username, string norm, string passwordHash, DateTimeOffset now)
    {
        try
        {
            return await db.InsertAsync(
                "INSERT INTO users (username, username_norm, password_hash, created_at) VALUES ($u, $n, $h, $t)",
                ("$u", username), ("$n", norm), ("$h", passwordHash), ("$t", Db.Time(now)));
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (e.SqliteErrorCode == 19) // constraint
        {
            return null;
        }
    }

    public Task UpdatePasswordHashAsync(long id, string hash) =>
        db.ExecuteAsync("UPDATE users SET password_hash = $h WHERE id = $id", ("$h", hash), ("$id", id));
}

public sealed class RatingRepository(Db db)
{
    public async Task<Rating> GetAsync(long userId, string variant)
    {
        await using var cmd = await db.CommandAsync(
            "SELECT mu, sigma FROM user_ratings WHERE user_id = $u AND variant = $v", ("$u", userId), ("$v", variant));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new Rating(r.GetDouble(0), r.GetDouble(1)) : Rating.Default;
    }

    public Task UpsertAsync(long userId, string variant, Rating rating) => db.ExecuteAsync(
        """
        INSERT INTO user_ratings (user_id, variant, mu, sigma) VALUES ($u, $v, $m, $s)
        ON CONFLICT (user_id, variant) DO UPDATE SET mu = excluded.mu, sigma = excluded.sigma
        """,
        ("$u", userId), ("$v", variant), ("$m", rating.Mu), ("$s", rating.Sigma));
}

public sealed class StatsRepository(Db db)
{
    public async Task<VariantStats> GetAsync(long userId, string variant)
    {
        int wins = 0, seconds = 0, losses = 0, draws = 0;
        await using (var cmd = await db.CommandAsync(
            """
            SELECT s.result, COUNT(*) FROM room_seats s JOIN rooms r ON r.id = s.room_id
            WHERE s.user_id = $u AND r.variant = $v AND r.rated = 1 AND s.result IS NOT NULL
            GROUP BY s.result
            """, ("$u", userId), ("$v", variant)))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                var n = r.GetInt32(1);
                switch (r.GetString(0))
                {
                    case SeatResults.Win: wins += n; break;
                    case SeatResults.Second: seconds += n; break;
                    case SeatResults.Loss or SeatResults.Abandoned: losses += n; break;
                    case SeatResults.Draw: draws += n; break;
                }
            }
        }

        var games = wins + seconds + losses + draws;
        var winRate = games == 0 ? 0 : Math.Round(wins * 100.0 / games, 1);

        double? ordinal = null;
        await using (var cmd = await db.CommandAsync(
            "SELECT mu - 3 * sigma FROM user_ratings WHERE user_id = $u AND variant = $v", ("$u", userId), ("$v", variant)))
        {
            var o = await cmd.ExecuteScalarAsync();
            if (o is double d) ordinal = d;
        }

        int? rank = null;
        if (ordinal is { } mine)
        {
            await using var cmd = await db.CommandAsync(
                "SELECT COUNT(*) FROM user_ratings WHERE variant = $v AND mu - 3 * sigma > $o", ("$v", variant), ("$o", mine));
            rank = Convert.ToInt32(await cmd.ExecuteScalarAsync()) + 1;
        }

        return new VariantStats(games, wins, seconds, losses, draws, winRate,
            Math.Round(ordinal ?? Rating.Default.Ordinal, 2), rank);
    }

    public async Task<LeaderboardEntry[]> LeaderboardAsync(string variant, int skip, int take)
    {
        await using var cmd = await db.CommandAsync(
            """
            SELECT u.id, u.username, r.mu - 3 * r.sigma AS o,
              (SELECT COUNT(*) FROM room_seats s JOIN rooms rm ON rm.id = s.room_id
               WHERE s.user_id = u.id AND rm.variant = r.variant AND rm.rated = 1 AND s.result IS NOT NULL)
            FROM user_ratings r JOIN users u ON u.id = r.user_id
            WHERE r.variant = $v
            ORDER BY o DESC, u.id
            LIMIT $take OFFSET $skip
            """, ("$v", variant), ("$take", take), ("$skip", skip));
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<LeaderboardEntry>();
        var rank = skip;
        double? last = null;
        var position = skip;
        while (await r.ReadAsync())
        {
            position++;
            var o = r.GetDouble(2);
            if (last is null || o < last.Value - 1e-9) rank = position;
            last = o;
            list.Add(new LeaderboardEntry(rank, r.GetInt64(0), r.GetString(1), Math.Round(o, 2), r.GetInt32(3)));
        }
        return list.ToArray();
    }
}
