// Status changes kept over logout (table sc_data, db/migrations/0013), loaded and saved with the rest of the
// character (PlayerStore). Follows rathena (commit 1c33058), GPL-3.0: src/char/char_mapif.cpp:282-338
// chmapif_parse_askscdata (at most 50 rows) and 946-985 chmapif_parse_save_scdata (delete, then insert what the map
// server sent). What gets saved and how it starts again is RoServer.Core/Status/ScData.cs.
using Dapper;
using Npgsql;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public static class ScDataStore
{
    public static async Task LoadAsync(NpgsqlConnection c, Player p)
    {
        var rows = await c.QueryAsync<(short Type, long Tick, int Val1, int Val2, int Val3, int Val4)>(
            "SELECT type, tick, val1, val2, val3, val4 FROM sc_data WHERE account_id = @aid AND char_id = @cid ORDER BY type",
            new { aid = p.AccountId, cid = p.CharId });
        var list = rows.Select(r => new ScDataRow(r.Type, r.Tick, r.Val1, r.Val2, r.Val3, r.Val4)).ToList();
        if (list.Count > ScData.MaxLoaded)
            Console.Error.WriteLine($"Too many status changes for {p.AccountId}:{p.CharId}, some of them were not loaded.");
        ScData.SetPending(p, list);
    }

    public static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, int accountId, int charId, IReadOnlyList<ScDataRow> rows)
    {
        // Whatever comes from the mapserver, now is the time to drop previous entries
        await c.ExecuteAsync("DELETE FROM sc_data WHERE account_id = @aid AND char_id = @cid", new { aid = accountId, cid = charId }, tx);
        foreach (var r in rows)
            await c.ExecuteAsync(
                "INSERT INTO sc_data (account_id, char_id, type, tick, val1, val2, val3, val4) VALUES (@aid, @cid, @type, @tick, @v1, @v2, @v3, @v4)",
                new { aid = accountId, cid = charId, type = (short)r.Type, tick = r.Tick, v1 = r.Val1, v2 = r.Val2, v3 = r.Val3, v4 = r.Val4 }, tx);
    }
}
