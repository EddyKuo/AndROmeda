// Warp Portal memo points and skill cooldowns (tables memo and skillcooldown, db/migrations/0011), loaded and saved
// with the rest of the character (PlayerStore). Follows rathena (commit 1c33058), GPL-3.0:
//   src/char/char.cpp:382-415 char_mmo_char_tosql (memo: the non-empty points, all rewritten) and char_mmo_char_fromsql
//   (rows in memo_id order); src/map/chrif.cpp chrif_skillcooldown_save (called at 287) / chrif_skillcooldown_load
//   1406-1440: the time left of every running cooldown, started again with skill_blockpc_start when the player is back.
// Differences: rathena saves cooldowns only when the player leaves and deletes them once read; here every save
// writes the cooldowns still running (the next save replaces them), so a crash keeps the last autosave's cooldowns.
using Dapper;
using Npgsql;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class SkillSnapshot
{
    public int CharId { get; init; }
    public int AccountId { get; init; }
    public IReadOnlyList<(string Map, int X, int Y)> Memo { get; init; } = [];
    /// <summary>Skill id and ms left.</summary>
    public IReadOnlyList<(int Skill, long Left)> Cooldowns { get; init; } = [];

    /// <summary>Call on the player's map queue.</summary>
    public static SkillSnapshot Capture(Player p, long now)
    {
        var st = p.SkillState;
        var cds = st.Cooldowns.Where(c => c.Value > now).Select(c => (c.Key, c.Value - now))
            .Concat(st.PendingCooldowns.Select(c => (c.SkillId, c.Left))) // read but not started yet (not on a map)
            .ToList();
        return new SkillSnapshot
        {
            CharId = p.CharId,
            AccountId = p.AccountId,
            Memo = st.Memo.Select(m => (m.Map, m.X, m.Y)).ToList(),
            Cooldowns = cds,
        };
    }
}

public static class SkillStore
{
    private sealed record MemoRow(string Map, short X, short Y);

    public static async Task LoadAsync(NpgsqlConnection c, Player p)
    {
        var memo = p.SkillState.Memo;
        var i = 0;
        foreach (var r in await c.QueryAsync<MemoRow>("SELECT map, x, y FROM memo WHERE char_id = @cid ORDER BY memo_id", new { cid = p.CharId }))
        {
            if (i >= memo.Length) break;
            memo[i].Map = r.Map;
            memo[i].X = r.X;
            memo[i].Y = r.Y;
            i++;
        }
        p.SkillState.PendingCooldowns.Clear();
        foreach (var (skill, tick) in await c.QueryAsync<(short, long)>("SELECT skill, tick FROM skillcooldown WHERE char_id = @cid", new { cid = p.CharId }))
            if (tick > 0) p.SkillState.PendingCooldowns.Add((skill, tick));
    }

    public static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, SkillSnapshot s)
    {
        await c.ExecuteAsync("DELETE FROM memo WHERE char_id = @cid; DELETE FROM skillcooldown WHERE char_id = @cid", new { cid = s.CharId }, tx);
        foreach (var (map, x, y) in s.Memo)
            if (map.Length > 0)
                await c.ExecuteAsync("INSERT INTO memo (char_id, map, x, y) VALUES (@cid, @map, @x, @y)",
                    new { cid = s.CharId, map, x = (short)x, y = (short)y }, tx);
        foreach (var (skill, left) in s.Cooldowns)
            await c.ExecuteAsync("INSERT INTO skillcooldown (account_id, char_id, skill, tick) VALUES (@aid, @cid, @skill, @left) ON CONFLICT (char_id, skill) DO UPDATE SET tick = EXCLUDED.tick",
                new { aid = s.AccountId, cid = s.CharId, skill = (short)skill, left }, tx);
    }
}
