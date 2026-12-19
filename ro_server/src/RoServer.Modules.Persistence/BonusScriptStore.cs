// bonus_script entries kept over logout (table bonus_script, db/migrations/0016), loaded and saved with the rest of
// the character (PlayerStore). Follows rathena (commit 1c33058), GPL-3.0: src/char/char_mapif.cpp:1280-1380
// (chmapif_bonus_script_get: at most MAX_PC_BONUS_SCRIPT rows; chmapif_bonus_script_save: delete, then insert what
// the map server sent). What gets saved and how it starts again is RoServer.Core/Status/BonusScripts.cs.
using Dapper;
using Npgsql;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public static class BonusScriptStore
{
    public static async Task LoadAsync(NpgsqlConnection c, Player p)
    {
        var rows = await c.QueryAsync<(string Script, long Tick, int Flag, short Type, short Icon)>(
            "SELECT script, tick, flag, type, icon FROM bonus_script WHERE char_id = @cid LIMIT @max",
            new { cid = p.CharId, max = BonusScripts.MaxSaved });
        BonusScripts.SetPending(p, rows.Select(r => new BonusScriptRow(r.Script, r.Tick, r.Flag, r.Type, r.Icon)));
    }

    public static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, int charId, IReadOnlyList<BonusScriptRow> rows)
    {
        await c.ExecuteAsync("DELETE FROM bonus_script WHERE char_id = @cid", new { cid = charId }, tx);
        foreach (var r in rows)
            await c.ExecuteAsync(
                "INSERT INTO bonus_script (char_id, script, tick, flag, type, icon) VALUES (@cid, @script, @tick, @flag, @type, @icon)",
                new { cid = charId, script = r.Script, tick = r.Tick, flag = r.Flag, type = (short)r.Type, icon = (short)r.Icon }, tx);
    }
}
