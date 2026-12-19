// Whole-database snapshots for test scenarios (PRD §3.2 #15, §11.1 db_snapshot /
// db_restore / db_diff): a snapshot is a copy made with CREATE DATABASE ... TEMPLATE,
// restore copies it back the same way, and diff compares every table row by row.
// Only for test databases: the server MCP offers these tools when the config allows it.
using Dapper;
using Npgsql;
using RoServer.Bootstrap;

namespace RoServer.Modules.Persistence;

public sealed class DbSnapshots(Db db) : IDbTestTools
{
    private const string Journal = "schemaversions"; // DbUp's own table

    private string DbName => new NpgsqlConnectionStringBuilder(db.ConnectionString).Database
                             ?? throw new InvalidOperationException("the connection string names no database");

    /// <summary>Snapshot database name: [a-z0-9_] only, so it can go into CREATE DATABASE unquoted-safe.</summary>
    public string SnapshotName(string name)
    {
        if (name.Length is 0 or > 32 || !name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
            throw new ArgumentException("snapshot names use a-z, 0-9 and _ (at most 32)", nameof(name));
        return $"{DbName}_snap_{name}";
    }

    private string ConnectionTo(string database) =>
        new NpgsqlConnectionStringBuilder(db.ConnectionString) { Database = database, Pooling = false }.ConnectionString;

    private async Task<NpgsqlConnection> MaintenanceAsync()
    {
        // any database but the live one (Testcontainers names the live one "postgres")
        var c = new NpgsqlConnection(ConnectionTo(DbName == "postgres" ? "template1" : "postgres"));
        await c.OpenAsync();
        return c;
    }

    public async Task<bool> ExistsAsync(string name)
    {
        await using var c = await MaintenanceAsync();
        return await c.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @n)", new { n = SnapshotName(name) });
    }

    /// <summary>Copies the live database into the snapshot (replacing an older one with the same name).</summary>
    public async Task SnapshotAsync(string name)
    {
        var snap = SnapshotName(name);
        await using var c = await MaintenanceAsync();
        await c.ExecuteAsync($"DROP DATABASE IF EXISTS \"{snap}\" WITH (FORCE)");
        await CopyAsync(c, from: DbName, to: snap);
    }

    /// <summary>Replaces the live database with the snapshot. The caller makes sure nobody is online.</summary>
    public async Task RestoreAsync(string name)
    {
        var snap = SnapshotName(name);
        if (!await ExistsAsync(name)) throw new InvalidOperationException($"no snapshot {name}");
        await using var c = await MaintenanceAsync();
        NpgsqlConnection.ClearAllPools();
        await c.ExecuteAsync($"DROP DATABASE IF EXISTS \"{DbName}\" WITH (FORCE)");
        await CopyAsync(c, from: snap, to: DbName);
        NpgsqlConnection.ClearAllPools();
    }

    public async Task DropAsync(string name)
    {
        await using var c = await MaintenanceAsync();
        await c.ExecuteAsync($"DROP DATABASE IF EXISTS \"{SnapshotName(name)}\" WITH (FORCE)");
    }

    /// <summary>CREATE DATABASE ... TEMPLATE needs the template to have no other sessions: end them and retry.</summary>
    private static async Task CopyAsync(NpgsqlConnection c, string from, string to)
    {
        for (var attempt = 0; ; attempt++)
        {
            NpgsqlConnection.ClearAllPools();
            await c.ExecuteAsync("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @from AND pid <> pg_backend_pid()", new { from });
            try
            {
                await c.ExecuteAsync($"CREATE DATABASE \"{to}\" TEMPLATE \"{from}\"");
                return;
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ObjectInUse && attempt < 20)
            {
                await Task.Delay(50); // an autosave reconnected in between
            }
        }
    }

    /// <summary>Every table that differs between the snapshot and the live database; empty when they are equal.</summary>
    public async Task<IReadOnlyList<DbTableDiff>> DiffAsync(string name)
    {
        var snap = SnapshotName(name);
        var before = await ReadAllAsync(ConnectionTo(snap));
        var now = await ReadAllAsync(db.ConnectionString);
        var diffs = new List<DbTableDiff>();
        foreach (var table in before.Keys.Union(now.Keys).Order(StringComparer.Ordinal))
        {
            var a = before.GetValueOrDefault(table) ?? [];
            var b = now.GetValueOrDefault(table) ?? [];
            var removed = Minus(a, b);
            var added = Minus(b, a);
            if (added.Count > 0 || removed.Count > 0) diffs.Add(new DbTableDiff(table, added, removed));
        }
        return diffs;
    }

    /// <summary>Multiset difference: rows of x not matched by a row of y.</summary>
    private static List<string> Minus(List<string> x, List<string> y)
    {
        var left = y.GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count());
        var result = new List<string>();
        foreach (var r in x)
            if (left.TryGetValue(r, out var n) && n > 0) left[r] = n - 1;
            else result.Add(r);
        return result;
    }

    private static async Task<Dictionary<string, List<string>>> ReadAllAsync(string connectionString)
    {
        await using var c = new NpgsqlConnection(connectionString);
        await c.OpenAsync();
        var tables = (await c.QueryAsync<string>(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> @j ORDER BY table_name",
            new { j = Journal })).ToList();
        var result = new Dictionary<string, List<string>>();
        foreach (var t in tables)
            result[t] = (await c.QueryAsync<string>($"SELECT row_to_json(t)::text FROM \"{t}\" t")).Order(StringComparer.Ordinal).ToList();
        return result;
    }
}
