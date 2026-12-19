// Guild storages in PostgreSQL: item container 3 keyed by guild_id, and guild_storage_log
// (db/migrations/0012_guild_storage_and_castles.sql). Ported from rathena (commit 1c33058), GPL-3.0:
// src/char/int_storage.cpp:106-109 guild_storage_fromsql, src/map/storage.cpp:615-640 storage_guild_log,
// 642-707 storage_guild_log_read_sub; src/char/int_storage.cpp:270-396 mapif_parse_itembound_retrieve
// (RetrieveBound, since local batch 29).
// A move writes the member (through PlayerStore.SaveManyAsync, so the same snapshot and row-id rules
// apply), the storage rows and the log rows in ONE transaction; rathena saves the storage on close
// and logs each move with its own INSERT.
using Dapper;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class GuildStorageStore(Db db, PlayerStore players) : IGuildStorageStore
{
    public const short GuildStorageContainer = 3;

    // Properties, not a positional record: Dapper matches constructors by column type, and arrays come back as System.Array.
    private sealed class LogRow
    {
        public long Id { get; set; }
        public DateTime Time { get; set; }
        public string Name { get; set; } = "";
        public int Amount { get; set; }
        public int Nameid { get; set; }
        public bool Identify { get; set; }
        public short Refine { get; set; }
        public short Attribute { get; set; }
        public int[] Cards { get; set; } = [];
        public short[] OptionId { get; set; } = [];
        public short[] OptionVal { get; set; } = [];
        public short[] OptionParm { get; set; } = [];
        public DateTime? ExpireTime { get; set; }
        public long UniqueId { get; set; }
        public short Bound { get; set; }
        public short Enchantgrade { get; set; }
    }

    public async Task<List<InventoryItem>> LoadAsync(int guildId)
    {
        await using var c = await db.OpenAsync();
        return await PlayerStore.LoadItemsAsync(c, "guild_id = @owner AND container = 3", guildId);
    }

    public void Commit(Player member, GuildStorageBox box, IReadOnlyList<GuildStorageLogWrite> log)
    {
        var snap = new SaveSnapshot(member);
        // Copies taken on the map queue; their new row ids go back to the live items after the commit.
        var items = box.Items.Select(i => (Live: i, Copy: i.Clone())).ToList();
        players.SaveManyAsync([snap], async (c, tx) =>
        {
            await PlayerStore.SaveItemsAsync(c, tx, GuildStorageContainer, "guild_id", box.GuildId, items.ConvertAll(i => i.Copy));
            foreach (var w in log)
            {
                var it = w.Item;
                await c.ExecuteAsync("""
                    INSERT INTO guild_storage_log (guild_id, char_id, name, nameid, amount, identify, refine, attribute, cards,
                        option_id, option_val, option_parm, expire_time, unique_id, bound, enchantgrade)
                    VALUES (@GuildId, @CharId, @Name, @NameId, @Amount, @Identify, @Refine, @Attribute, @Cards,
                        @OptionId, @OptionVal, @OptionParm, @ExpireTime, @UniqueId, @Bound, @EnchantGrade)
                    """, new
                {
                    w.GuildId, w.CharId, w.Name, it.NameId, w.Amount, it.Identify, Refine = (short)it.Refine, Attribute = (short)it.Attribute,
                    Cards = it.Cards.ToArray(), OptionId = it.Options.Select(o => (short)o.Id).ToArray(),
                    OptionVal = it.Options.Select(o => (short)o.Value).ToArray(), OptionParm = it.Options.Select(o => (short)o.Param).ToArray(),
                    it.ExpireTime, it.UniqueId, Bound = (short)it.Bound, EnchantGrade = (short)it.EnchantGrade,
                }, tx);
            }
        }).GetAwaiter().GetResult();
        snap.Apply();
        foreach (var (live, copy) in items) live.DbId = copy.DbId;
    }

    public List<InventoryItem> RetrieveBound(int charId, GuildStorageBox box, Action<IReadOnlyList<InventoryItem>> put) =>
        RetrieveBoundAsync(charId, box, put).GetAwaiter().GetResult();

    /// <summary>
    /// mapif_parse_itembound_retrieve (src/char/int_storage.cpp:270-396): the char's BOUND_GUILD inventory rows are read
    /// and deleted, the look columns of the slots they were worn in are cleared (CHECK_REMOVE), and the storage that put
    /// filled is written, all in one transaction (rathena deletes on the char side and keeps the storage on the map side
    /// until it is saved).
    /// </summary>
    private async Task<List<InventoryItem>> RetrieveBoundAsync(int charId, GuildStorageBox box, Action<IReadOnlyList<InventoryItem>> put)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        // Get bound items from player's inventory
        var taken = await PlayerStore.LoadItemsAsync(c, "char_id = @owner AND container = 0 AND bound = 2", charId);
        if (taken.Count == 0) return taken; // No items found - No need to continue
        // Delete bound items from player's inventory (item_card / item_option go with ON DELETE CASCADE)
        await c.ExecuteAsync("DELETE FROM item WHERE char_id = @charId AND container = 0 AND bound = 2", new { charId }, tx);
        // Verifies equip bitmasks (see item.equip): equips can be at more than one slot at the same time
        var equip = (EquipPos)taken.Aggregate(0u, (m, i) => m | i.Equip);
        var sets = new List<string>();
        if ((equip & EquipPos.HandR) != 0) sets.Add("weapon = 0");
        if ((equip & EquipPos.HandL) != 0) sets.Add("shield = 0");
        if ((equip & (EquipPos.HeadTop | EquipPos.CostumeHeadTop)) != 0) sets.Add("head_top = 0");
        if ((equip & (EquipPos.HeadMid | EquipPos.CostumeHeadMid)) != 0) sets.Add("head_mid = 0");
        if ((equip & (EquipPos.HeadLow | EquipPos.CostumeHeadLow)) != 0) sets.Add("head_bottom = 0");
        if ((equip & (EquipPos.Garment | EquipPos.CostumeGarment)) != 0) sets.Add("robe = 0");
        // Update player's view
        if (sets.Count > 0) await c.ExecuteAsync($"UPDATE \"char\" SET {string.Join(", ", sets)} WHERE char_id = @charId", new { charId }, tx);
        // Send the deleted items to map-server to store them in guild storage
        put(taken);
        await PlayerStore.SaveItemsAsync(c, tx, GuildStorageContainer, "guild_id", box.GuildId, box.Items);
        await tx.CommitAsync();
        return taken;
    }

    public async Task<List<GuildStorageLogEntry>> ReadLogAsync(int guildId, int max)
    {
        await using var c = await db.OpenAsync();
        var rows = await c.QueryAsync<LogRow>("""
            SELECT id, time, name, amount, nameid, identify, refine, attribute, cards, option_id, option_val, option_parm,
                   expire_time, unique_id, bound, enchantgrade
            FROM guild_storage_log WHERE guild_id = @guildId ORDER BY time DESC, id DESC LIMIT @max
            """, new { guildId, max });
        return rows.Select(r =>
        {
            var it = new InventoryItem
            {
                NameId = r.Nameid, Amount = Math.Abs(r.Amount), Identify = r.Identify, Refine = (byte)r.Refine, Attribute = (byte)r.Attribute,
                ExpireTime = r.ExpireTime, UniqueId = r.UniqueId, Bound = (byte)r.Bound, EnchantGrade = (byte)r.Enchantgrade,
                Options = r.OptionId.Select((id, k) => new ItemOption { Id = id, Value = r.OptionVal[k], Param = (byte)r.OptionParm[k] }).ToArray(),
            };
            for (var k = 0; k < it.Cards.Length && k < r.Cards.Length; k++) it.Cards[k] = r.Cards[k];
            return new GuildStorageLogEntry(r.Id, DateTime.SpecifyKind(r.Time, DateTimeKind.Utc), r.Name, r.Amount, it);
        }).ToList();
    }
}
