// PostgreSQL access: Npgsql + Dapper, schema by DbUp from db/migrations
// (docs/2-dev/22-server/227-csharp-server-prd.md §3.2 #9, F7). The migrations are
// embedded in the program so it runs from any directory.
using System.Reflection;
using Dapper;
using DbUp;
using Npgsql;

namespace RoServer.Modules.Persistence;

public sealed class Db(string connectionString)
{
    static Db()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    public string ConnectionString { get; } = CapPool(connectionString);

    /// <summary>
    /// Max Pool Size when the connection string does not set one. Npgsql's default (100) lets one server take every
    /// connection PostgreSQL allows (max_connections 100): G6 with 500 bots and relog storms got "sorry, too many
    /// clients already" (2026-12-12). With a cap, a burst waits in the pool (Timeout) instead of failing.
    /// </summary>
    public const int DefaultMaxPoolSize = 64;

    private static string CapPool(string connectionString)
    {
        if (string.IsNullOrEmpty(connectionString)) return connectionString;
        if (connectionString.Contains("Pool Size", StringComparison.OrdinalIgnoreCase)) return connectionString; // set on purpose
        return new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = DefaultMaxPoolSize }.ConnectionString;
    }

    /// <summary>Attempts for a transient failure (NpgsqlException.IsTransient) where a retry is safe.</summary>
    public const int TransientAttempts = 3;

    /// <summary>
    /// Opens a connection. A transient failure (the server restarting, a dropped socket, a full pool) is tried again up to
    /// TransientAttempts times: nothing was sent yet, so a retry cannot apply anything twice (code review §4.3 A4).
    /// </summary>
    public Task<NpgsqlConnection> OpenAsync() => RetryTransientAsync(async () =>
    {
        var conn = new NpgsqlConnection(ConnectionString);
        try
        {
            await conn.OpenAsync();
            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    });

    /// <summary>
    /// A read on its own connection, tried again on a transient failure like OpenAsync. Only for statements that change
    /// nothing: a write whose COMMIT failed with a transient error may have been applied, and is not retried here.
    /// </summary>
    public Task<T> ReadAsync<T>(Func<NpgsqlConnection, Task<T>> read) => RetryTransientAsync(async () =>
    {
        await using var c = await OpenAsync();
        return await read(c);
    });

    /// <summary>The shared retry: TransientAttempts tries, 100 ms then 200 ms apart, only for NpgsqlException.IsTransient.</summary>
    public static async Task<T> RetryTransientAsync<T>(Func<Task<T>> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await action(); }
            catch (NpgsqlException ex) when (ex.IsTransient && attempt < TransientAttempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 << (attempt - 1)));
            }
        }
    }

    /// <summary>Applies new migrations; returns the names applied.</summary>
    public IReadOnlyList<string> Migrate()
    {
        EnsureDatabase.For.PostgresqlDatabase(ConnectionString, new DbUp.Engine.Output.NoOpUpgradeLog());
        var result = DeployChanges.To.PostgresqlDatabase(ConnectionString)
            .WithScriptsEmbeddedInAssembly(Assembly.GetExecutingAssembly(), name => name.EndsWith(".sql", StringComparison.Ordinal))
            .WithTransactionPerScript()
            .LogToNowhere()
            .Build()
            .PerformUpgrade();
        if (!result.Successful) throw new InvalidOperationException($"migration {result.ErrorScript?.Name} failed", result.Error);
        return result.Scripts.Select(s => s.Name).ToList();
    }
}
