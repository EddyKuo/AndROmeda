// The roulette rewards. rathena reads them from the SQL table db_roulette (conf roulette_table), filled by
// sql-files/roulette_default_data.sql; ro_server reads the INSERT rows of that file directly (no MariaDB), then
// ro_server/data/import/db/roulette_default_data.sql when it exists (our own table, same format).
// Ported from rathena src/map/itemdb.cpp:3948-4040 (itemdb_parse_roulette_db) (commit 1c33058), GPL-3.0;
// limits from src/map/itemdb.hpp:30-31 (MAX_ROULETTE_LEVEL 7, MAX_ROULETTE_COLUMNS 9), ITEMID_APPLE 512.
// Like rathena, rows are taken in table order (primary key `index`) and the `level` column is NOT used to place
// them: level 1 takes the first 9 rows, level 2 the next 8, and so on.
using System.Globalization;
using System.Text.RegularExpressions;

namespace RoServer.Core.Data;

/// <summary>One roulette cell: item, amount, and flag 1 = the losing cell (the game goes back to level 1).</summary>
public sealed record RouletteEntry(int ItemId, int Amount, int Flag);

public sealed partial class RouletteDb
{
    public const int MaxLevel = 7, MaxColumns = 9, ItemIdApple = 512;
    private const int MaxAmount = 30000; // mmo.hpp MAX_AMOUNT

    private readonly List<RouletteEntry>[] _levels = Enumerable.Range(0, MaxLevel).Select(_ => new List<RouletteEntry>()).ToArray();

    public static RouletteDb Empty { get; } = FromRows([], _ => true);

    /// <summary>rd.nameid/qty/flag[level]: MaxColumns - level cells per level (0-based level).</summary>
    public IReadOnlyList<RouletteEntry> Level(int level) => _levels[level];

    /// <summary>Warnings rathena would print (unknown item, bad amount or flag, capping, filling with Apples).</summary>
    public List<string> Warnings { get; } = [];

    public static RouletteDb Load(RathenaPaths paths, ItemDb items)
    {
        var rows = new List<(int Index, int Level, int ItemId, int Amount, int Flag)>();
        foreach (var path in new[] { "sql-files/roulette_default_data.sql", "db/import/roulette_default_data.sql" })
        {
            var file = paths.Resolve(path);
            if (File.Exists(file)) rows.AddRange(ParseSql(File.ReadAllText(file)));
        }
        // INSERT on the same primary key would fail in SQL; the later file replaces the row here.
        var byIndex = new SortedDictionary<int, (int, int, int, int, int)>();
        foreach (var r in rows) byIndex[r.Index] = r;
        return FromRows(byIndex.Values.Select(r => (r.Item2, r.Item3, r.Item4, r.Item5)).ToList(), id => items.Get(id) is not null);
    }

    [GeneratedRegex(@"INSERT\s+INTO\s+`?db_roulette`?\s*\(([^)]*)\)\s*VALUES\s*\(([^)]*)\)", RegexOptions.IgnoreCase)]
    private static partial Regex InsertRow();

    /// <summary>The (`index`, `level`, `item_id`, `amount`, `flag`) rows of the INSERT statements, by column name.</summary>
    public static IEnumerable<(int Index, int Level, int ItemId, int Amount, int Flag)> ParseSql(string sql)
    {
        foreach (var line in sql.Split('\n'))
        {
            var code = line.Split("--", 2)[0];
            foreach (Match m in InsertRow().Matches(code))
            {
                var cols = m.Groups[1].Value.Split(',').Select(c => c.Trim().Trim('`').ToLowerInvariant()).ToList();
                var vals = m.Groups[2].Value.Split(',').Select(v => int.Parse(v.Trim().Trim('\''), CultureInfo.InvariantCulture)).ToList();
                if (cols.Count != vals.Count) continue;
                int Col(string name) => cols.IndexOf(name) is var i and >= 0 ? vals[i] : 0;
                yield return (Col("index"), Col("level"), Col("item_id"), Col("amount"), Col("flag"));
            }
        }
    }

    /// <summary>itemdb_parse_roulette_db over rows in table order: (level column, item id, amount, flag).</summary>
    public static RouletteDb FromRows(IReadOnlyList<(int Level, int ItemId, int Amount, int Flag)> rows, Func<int, bool> itemExists)
    {
        var db = new RouletteDb();
        var next = 0;
        for (var i = 0; i < MaxLevel; i++)
        {
            var limit = MaxColumns - i;
            // for (k = 0; k < limit && Sql_NextRow(); k++): a skipped row still uses up one k
            for (var k = 0; k < limit && next < rows.Count; k++)
            {
                var (level, itemId, amount, flag) = rows[next++];
                if (!itemExists(itemId)) { db.Warnings.Add($"Unknown item ID '{itemId}' in level '{level}'"); continue; }
                if (amount is < 1 or > MaxAmount) { db.Warnings.Add($"Unsupported amount '{amount}' for item ID '{itemId}' in level '{level}'"); continue; }
                if (flag is < 0 or > 1) { db.Warnings.Add($"Unsupported flag '{flag}' for item ID '{itemId}' in level '{level}'"); continue; }
                db._levels[i].Add(new RouletteEntry(itemId, amount, flag));
            }
        }
        for (var i = 0; i < MaxLevel; i++)
        {
            var limit = MaxColumns - i;
            var list = db._levels[i];
            if (list.Count == limit) continue;
            if (list.Count > limit) { db.Warnings.Add($"level {i + 1} has {list.Count} items, only {limit} supported, capping..."); list.RemoveRange(limit, list.Count - limit); continue; }
            db.Warnings.Add($"Level {i + 1} has {list.Count} items, {limit} are required. Filling with Apples...");
            while (list.Count < limit) list.Add(new RouletteEntry(ItemIdApple, 1, 0));
        }
        return db;
    }
}
