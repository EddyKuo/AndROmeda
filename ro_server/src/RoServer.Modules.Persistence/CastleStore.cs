// Guild castle rows in PostgreSQL (db/migrations/0012_guild_storage_and_castles.sql, table guild_castle).
// Ported from rathena src/char/int_guild.cpp:564-633 inter_guildcastle_tosql / inter_guildcastle_fromsql
// (commit 1c33058), GPL-3.0. GuildId 0 is stored as NULL (no owner).
using Dapper;
using RoServer.Core.Social;

namespace RoServer.Modules.Persistence;

public sealed class CastleStore(Db db) : ICastleStore
{
    // Properties, not a positional record: Dapper matches constructors by column type, and arrays come back as System.Array.
    private sealed class Row
    {
        public int CastleId { get; set; }
        public int? GuildId { get; set; }
        public int Economy { get; set; }
        public int Defense { get; set; }
        public int TriggerE { get; set; }
        public int TriggerD { get; set; }
        public int NextTime { get; set; }
        public int PayTime { get; set; }
        public int CreateTime { get; set; }
        public int VisibleC { get; set; }
        public int[] VisibleG { get; set; } = [];
    }

    public async Task<List<CastleRow>> LoadAllAsync()
    {
        await using var c = await db.OpenAsync();
        var rows = await c.QueryAsync<Row>("""
            SELECT castle_id, guild_id, economy, defense, trigger_e, trigger_d, next_time, pay_time, create_time, visible_c, visible_g
            FROM guild_castle ORDER BY castle_id
            """);
        return rows.Select(r => new CastleRow(r.CastleId, r.GuildId ?? 0, r.Economy, r.Defense, r.TriggerE, r.TriggerD, r.NextTime,
            r.PayTime, r.CreateTime, r.VisibleC, r.VisibleG)).ToList();
    }

    public async Task SaveAsync(CastleRow r)
    {
        await using var c = await db.OpenAsync();
        // REPLACE INTO; a guild that no longer exists (broken meanwhile) leaves the castle without an owner.
        await c.ExecuteAsync("""
            INSERT INTO guild_castle (castle_id, guild_id, economy, defense, trigger_e, trigger_d, next_time, pay_time, create_time, visible_c, visible_g)
            VALUES (@CastleId, (SELECT guild_id FROM guild WHERE guild_id = @GuildId), @Economy, @Defense, @TriggerE, @TriggerD, @NextTime,
                    @PayTime, @CreateTime, @VisibleC, @VisibleG)
            ON CONFLICT (castle_id) DO UPDATE SET guild_id = EXCLUDED.guild_id, economy = EXCLUDED.economy, defense = EXCLUDED.defense,
                trigger_e = EXCLUDED.trigger_e, trigger_d = EXCLUDED.trigger_d, next_time = EXCLUDED.next_time, pay_time = EXCLUDED.pay_time,
                create_time = EXCLUDED.create_time, visible_c = EXCLUDED.visible_c, visible_g = EXCLUDED.visible_g
            """, new { r.CastleId, r.GuildId, r.Economy, r.Defense, r.TriggerE, r.TriggerD, r.NextTime, r.PayTime, r.CreateTime, r.VisibleC, r.VisibleG });
    }
}
