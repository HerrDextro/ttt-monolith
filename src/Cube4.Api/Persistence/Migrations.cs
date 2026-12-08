using Microsoft.Data.Sqlite;

namespace Cube4.Api.Persistence;

/// <summary>Numbered SQL migrations, applied in order at startup and tracked in schema_version.</summary>
public static class Migrations
{
    private static readonly string[] Steps =
    [
        // 1: initial schema
        """
        CREATE TABLE users (
          id             INTEGER PRIMARY KEY,
          username       TEXT NOT NULL,
          username_norm  TEXT NOT NULL UNIQUE,
          password_hash  TEXT NOT NULL,
          created_at     TEXT NOT NULL
        );

        CREATE TABLE user_ratings (
          user_id        INTEGER NOT NULL REFERENCES users(id),
          variant        TEXT NOT NULL CHECK (variant IN ('cube4','tesseract')),
          mu             REAL NOT NULL DEFAULT 25.0,
          sigma          REAL NOT NULL DEFAULT 8.333333333333334,
          PRIMARY KEY (user_id, variant)
        );

        CREATE TABLE rooms (
          id             INTEGER PRIMARY KEY,
          code           TEXT NOT NULL UNIQUE,
          name           TEXT NOT NULL,
          variant        TEXT NOT NULL CHECK (variant IN ('cube4','tesseract')),
          visibility     TEXT NOT NULL CHECK (visibility IN ('public','private')),
          password_hash  TEXT,
          rated          INTEGER NOT NULL DEFAULT 1,
          state          TEXT NOT NULL CHECK (state IN ('waiting','playing','adjourned','finished','abandoned','closed')),
          created_by     INTEGER NOT NULL REFERENCES users(id),
          created_at     TEXT NOT NULL,
          started_at     TEXT,
          ended_at       TEXT,
          adjourned_at   TEXT,
          CHECK (visibility = 'public' OR password_hash IS NOT NULL)
        );

        CREATE TABLE room_seats (
          room_id        INTEGER NOT NULL REFERENCES rooms(id),
          seat           INTEGER NOT NULL CHECK (seat BETWEEN 0 AND 2),
          user_id        INTEGER REFERENCES users(id),
          bot_id         TEXT,
          placement      INTEGER CHECK (placement BETWEEN 1 AND 3),
          result         TEXT CHECK (result IN ('win','second','loss','draw','abandoned','no_result')),
          clean_win      INTEGER,
          rating_before  REAL,
          rating_after   REAL,
          PRIMARY KEY (room_id, seat),
          CHECK ((user_id IS NULL) <> (bot_id IS NULL))
        );

        CREATE TABLE moves (
          room_id        INTEGER NOT NULL REFERENCES rooms(id),
          n              INTEGER NOT NULL,
          seat           INTEGER NOT NULL,
          pane           TEXT NOT NULL,
          cell           INTEGER NOT NULL CHECK (cell BETWEEN 0 AND 63),
          played_at      TEXT NOT NULL,
          PRIMARY KEY (room_id, n)
        );

        CREATE UNIQUE INDEX seat_user ON room_seats(room_id, user_id) WHERE user_id IS NOT NULL;
        CREATE INDEX seats_by_user ON room_seats(user_id);
        CREATE INDEX rooms_by_state ON rooms(state);
        """,
    ];

    public static async Task ApplyAsync(string connectionString, ILogger logger)
    {
        await using var conn = new SqliteConnection(connectionString);
        await conn.OpenAsync();
        await Exec(conn, "PRAGMA journal_mode=WAL;");
        await Exec(conn, "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER NOT NULL);");

        long current;
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_version;";
            current = (long)(await cmd.ExecuteScalarAsync())!;
        }

        for (var i = (int)current; i < Steps.Length; i++)
        {
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync();
            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = Steps[i] + $"\nINSERT INTO schema_version (version) VALUES ({i + 1});";
                await cmd.ExecuteNonQueryAsync();
            }
            await tx.CommitAsync();
            logger.LogInformation("Applied database migration {Version}", i + 1);
        }
    }

    private static async Task Exec(SqliteConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}
