using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Cube4.Api.Persistence;

/// <summary>Scoped: one SQLite connection per request, opened lazily and disposed at the end.</summary>
public sealed class Db(IConfiguration config) : IAsyncDisposable
{
    private SqliteConnection? _connection;
    private SqliteTransaction? _tx;

    public static string ConnectionString(IConfiguration config) =>
        config.GetConnectionString("Sqlite") ?? "Data Source=cube4.db";

    public async Task<SqliteConnection> OpenAsync()
    {
        if (_connection is not null) return _connection;
        var conn = new SqliteConnection(ConnectionString(config));
        await conn.OpenAsync();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
            await cmd.ExecuteNonQueryAsync();
        }
        _connection = conn;
        return conn;
    }

    public async Task<SqliteCommand> CommandAsync(string sql, params (string Name, object? Value)[] args)
    {
        var conn = await OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = _tx;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    public async Task<int> ExecuteAsync(string sql, params (string Name, object? Value)[] args)
    {
        await using var cmd = await CommandAsync(sql, args);
        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task<long> InsertAsync(string sql, params (string Name, object? Value)[] args)
    {
        await using var cmd = await CommandAsync(sql + "; SELECT last_insert_rowid();", args);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>Starts a transaction that every command of this scope joins until it is committed or disposed.</summary>
    public async Task<Transaction> BeginAsync()
    {
        _tx = (SqliteTransaction)await (await OpenAsync()).BeginTransactionAsync();
        return new Transaction(this, _tx);
    }

    public sealed class Transaction(Db owner, SqliteTransaction tx) : IAsyncDisposable
    {
        public async Task CommitAsync()
        {
            await tx.CommitAsync();
            owner._tx = null;
        }

        public async ValueTask DisposeAsync()
        {
            if (owner._tx == tx) owner._tx = null;
            await tx.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }

    public static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    public static DateTimeOffset ParseTime(string s) =>
        DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    public static DateTimeOffset? ParseTimeOrNull(SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? null : ParseTime(r.GetString(i));

    public static string? StringOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public static long? LongOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);

    public static int? IntOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);

    public static double? DoubleOrNull(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
}
