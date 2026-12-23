// Guild storage: one storage per guild, one member at a time (item container 3, keyed by guild).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/storage.cpp:514-552 guild2storage / guild2storage2 / storage_guild_delete,
//    556-613 storage_guild_storageopen, 615-640 storage_guild_log, 642-725 storage_guild_log_read(_sub),
//    727-793 storage_guild_additem, 843-870 storage_guild_delitem, 872-912 storage_guild_storageadd,
//    914-951 storage_guild_storageget, 1025-1044 storage_guild_storagesave, 1060-1083 storage_guild_storageclose,
//    1085-1110 storage_guild_storage_quit
//  - src/char/int_guild.cpp:543-562 inter_guild_storagemax (OFFICIAL_GUILD_STORAGE: 100 + GD_GUILD_STORAGE * 100)
//  - src/map/intif.cpp:1500-1532 intif_parse_LoadGuildStorage (open again once the storage arrived)
//  - src/map/guild.cpp:1321-1360 guild_retrieveitembound, src/map/storage.cpp:794-832 storage_guild_additem2,
//    src/char/int_storage.cpp:270-396 mapif_parse_itembound_retrieve, src/map/intif.cpp:3391-3418
//    intif_parse_itembound_store2gstorage (the bound-item return when a member leaves, since local batch 29)
//  - src/map/clif.cpp:22161-22197 clif_guild_storage_log
//
// Like the account storage (Storage.cs) every move is written at once, together with the member's
// character, in one transaction (IGuildStorageStore.Commit); rathena marks the storage dirty and saves
// it on close. The log rows go into the same transaction. This is a deliberate deviation (decided 2026-12-11):
// write-on-move matches the account storage and the PRD's atomic-write rule, so a crash loses no move.
// Left out: cart <-> guild storage (storage_guild_storageaddfromcart / gettocart), item_db stack limits
// (stack.guild_storage), client_sort_storage, CZ_MOVE_ITEM_TO_PERSONAL (favorite), stor->lock (a char
// server save in flight; the save here is synchronous; the bound-item return holds the box's lock
// instead). A lower GD_GUILD_STORAGE level only lowers the maximum; items already stored above it stay
// (rathena reloads and keeps the first max rows). The bound-item return reads a storage that was not
// loaded yet (rathena's empty max_amount 0 entry would drop the items; GuildService.EnsureStorage).
using System.Runtime.CompilerServices;
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>storage.hpp e_guild_storage_flags: storage_guild_storageopen's answer.</summary>
public enum GuildStorageOpen : byte { Open = 0, StorageAlreadyOpen, AlreadyOpen, NoGuild, NoStorage, NoPermission }

/// <summary>storage.hpp e_guild_storage_log.</summary>
public enum GuildStorageLogResult : ushort { Success = 0, FinalSuccess, Empty, Failed }

/// <summary>A guild's storage (s_storage with type TABLE_GUILD_STORAGE).</summary>
public sealed class GuildStorageBox
{
    public int GuildId { get; init; }
    /// <summary>Items; InventoryItem.Index is the slot (0..MaxAmount-1). Changed only under lock (box).</summary>
    public List<InventoryItem> Items { get; } = [];
    /// <summary>stor->max_amount.</summary>
    public int MaxAmount { get; set; }
    /// <summary>stor->status: a member has it open. Guarded by GuildService's lock.</summary>
    public bool Status { get; internal set; }
}

/// <summary>A row for guild_storage_log (storage_guild_log): amount is negative for items taken out.</summary>
public sealed record GuildStorageLogWrite(int GuildId, int CharId, string Name, InventoryItem Item, int Amount);

/// <summary>A row read back from guild_storage_log (guild_log_entry).</summary>
public sealed record GuildStorageLogEntry(long Id, DateTime Time, string Name, int Amount, InventoryItem Item);

/// <summary>Where guild storages and their logs live (RoServer.Host: PostgreSQL; tests: memory).</summary>
public interface IGuildStorageStore
{
    /// <summary>guild_storage_fromsql: the items of container 3 for the guild.</summary>
    Task<List<InventoryItem>> LoadAsync(int guildId);

    /// <summary>
    /// Writes the member's character (inventory) and the guild storage plus the log rows in ONE transaction.
    /// Runs synchronously on the member's map queue. Throws when nothing was written.
    /// </summary>
    void Commit(Player member, GuildStorageBox box, IReadOnlyList<GuildStorageLogWrite> log);

    /// <summary>storage_guild_log_read_sub: the newest max rows, newest first.</summary>
    Task<List<GuildStorageLogEntry>> ReadLogAsync(int guildId, int max);

    /// <summary>
    /// mapif_parse_itembound_retrieve (src/char/int_storage.cpp:270-396) with the storage write that follows
    /// intif_parse_itembound_store2gstorage: in ONE transaction takes the guild-bound (bound 2) inventory rows of an
    /// offline character, clears the look columns of the slots they were worn in, hands them to put (which adds them to
    /// box), and writes the storage rows of box. Returns the items taken. Throws when nothing was written. Call with box
    /// locked.
    /// </summary>
    List<InventoryItem> RetrieveBound(int charId, GuildStorageBox box, Action<IReadOnlyList<InventoryItem>> put);
}

/// <summary>In memory, for tests and servers without a database.</summary>
public sealed class MemoryGuildStorageStore : IGuildStorageStore
{
    private readonly object _sync = new();
    private readonly Dictionary<int, List<InventoryItem>> _items = new();
    private readonly List<(int GuildId, GuildStorageLogEntry Entry)> _log = [];
    private long _nextLog;

    /// <summary>Makes the next Commit throw (tests of the rollback).</summary>
    public bool FailNext { get; set; }

    public Task<List<InventoryItem>> LoadAsync(int guildId)
    {
        lock (_sync)
            return Task.FromResult(_items.TryGetValue(guildId, out var l) ? l.Select(i => i.Clone()).ToList() : []);
    }

    public void Commit(Player member, GuildStorageBox box, IReadOnlyList<GuildStorageLogWrite> log)
    {
        lock (_sync)
        {
            if (FailNext) { FailNext = false; throw new InvalidOperationException("injected guild storage failure"); }
            _items[box.GuildId] = box.Items.Select(i => i.Clone()).ToList();
            foreach (var w in log)
                _log.Add((w.GuildId, new GuildStorageLogEntry(++_nextLog, DateTime.UtcNow, w.Name, w.Amount, w.Item.Clone())));
        }
    }

    public Task<List<GuildStorageLogEntry>> ReadLogAsync(int guildId, int max)
    {
        lock (_sync)
            return Task.FromResult(_log.Where(l => l.GuildId == guildId).Select(l => l.Entry)
                .OrderByDescending(e => e.Time).ThenByDescending(e => e.Id).Take(max).ToList());
    }

    /// <summary>The inventories of characters that are not online, by char id (tests of the offline bound-item return).</summary>
    public Dictionary<int, List<InventoryItem>> OfflineInventories { get; } = new();

    public List<InventoryItem> RetrieveBound(int charId, GuildStorageBox box, Action<IReadOnlyList<InventoryItem>> put)
    {
        lock (_sync)
        {
            if (FailNext) { FailNext = false; throw new InvalidOperationException("injected guild storage failure"); }
            if (!OfflineInventories.TryGetValue(charId, out var inventory)) return [];
            var taken = inventory.Where(i => i.Bound == 2).Select(i => i.Clone()).ToList();
            if (taken.Count == 0) return taken; // No items found - No need to continue
            inventory.RemoveAll(i => i.Bound == 2);
            put(taken);
            _items[box.GuildId] = box.Items.Select(i => i.Clone()).ToList();
            return taken;
        }
    }
}

public static class GuildStorage
{
    private const int BaseSize = 100, MaxSkillLevel = 5; // GD_GUILD_STORAGE, guild_skill_tree.yml
    public const string Name = "Guild Storage"; // storage_guild_storageopen's clif_storagelist name
    public const int GdGuildStorage = GuildDb.SkillBase + 16; // mmo.hpp GD_GUILD_STORAGE
    /// <summary>packets.hpp MAX_GUILD_STORAGE_LOG_PACKET: (INT16_MAX - 8) / 93.</summary>
    public const int MaxLogPacket = (short.MaxValue - 8) / ZcAckGuildstorageLogSub.Size;
    private const byte InvTypeStorage = 2; // e_inventory_type INVTYPE_STORAGE (the guild storage uses it too)

    private sealed class Flag { public int GuildId; }
    private static readonly ConditionalWeakTable<Player, Flag> Flags = new();

    /// <summary>sd->state.storage_flag == 2: the guild id whose storage the player has open, 0 if none.</summary>
    public static int OpenGuild(Player p) => Flags.TryGetValue(p, out var f) ? Volatile.Read(ref f.GuildId) : 0;

    public static bool IsOpen(Player p) => OpenGuild(p) != 0;

    private static void SetFlag(Player p, int guildId) => Volatile.Write(ref Flags.GetValue(p, _ => new Flag()).GuildId, guildId);

    /// <summary>inter_guild_storagemax (OFFICIAL_GUILD_STORAGE): 0 without GD_GUILD_STORAGE, else 100 and an equal
    /// part of the rest for each level: 100 + level * 100 with MAX_GUILD_STORAGE (600).</summary>
    public static int MaxFor(Guild g, int maxGuildStorage = 600)
    {
        var lv = g.SkillLevel(GdGuildStorage);
        return lv == 0 ? 0 : BaseSize + Math.Min(lv, MaxSkillLevel) * (maxGuildStorage - BaseSize) / MaxSkillLevel;
    }

    /// <summary>storage_guild_storageopen. Call on the player's map queue.</summary>
    public static GuildStorageOpen Open(Player sd, GameWorld world)
    {
        var data = world.Data;
        var gs = world.Guilds;
        int guildId, max;
        lock (world.Guilds.Sync)
        {
            guildId = sd.Character.GuildId ?? 0;
            if (guildId <= 0 || sd.GuildState.Guild is not { } g) return GuildStorageOpen.NoGuild;
            max = MaxFor(g, data.Limits.MaxGuildStorage);
            if (max == 0) return GuildStorageOpen.NoStorage; // Can't open storage if the guild has not learned the skill
            if (IsOpen(sd)) return GuildStorageOpen.AlreadyOpen; // Guild storage already open.
            if (StorageState.Of(sd).Open) return GuildStorageOpen.StorageAlreadyOpen; // Can't open both storages at a time.
            var pos = GuildPackets.PositionOf(g, sd);
            if (pos < 0 || (g.Positions[pos].Mode & (int)GuildPermission.Storage) == 0)
                return GuildStorageOpen.NoPermission; // Guild member doesn't have permission
        }
        if (!sd.CanGiveItems(data.Groups)) // check is this GM level can open guild storage and store items [Lupus]
        {
            Cart.Display(sd, data.Msg(246)); // Your GM level doesn't authorize you to perform this action.
            return GuildStorageOpen.AlreadyOpen;
        }
        GuildStorageBox? box;
        lock (world.Guilds.Sync)
        {
            box = gs.StorageBox(guildId);
            if (box is null)
            {
                gs.LoadStorage(sd, guildId); // intif_request_guild_storage: opens again when it arrived
                return GuildStorageOpen.Open;
            }
            box.MaxAmount = max; // rathena reloads when gstor->max_amount != max
            if (box.Status) return GuildStorageOpen.AlreadyOpen;
            box.Status = true;
            SetFlag(sd, guildId);
        }
        lock (box)
        {
            SendList(sd, data, box);
            sd.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)box.Items.Count, MaxAmount = (ushort)box.MaxAmount }); // clif_updatestorageamount
        }
        return GuildStorageOpen.Open;
    }

    /// <summary>
    /// clif_refresh_storagewindow, storage_flag 2 (clif.cpp:9819-9830): the guild's storage (guild2storage2 of the
    /// character's guild) listed again, "otherwise it will remain locked forever and nobody will be able to access it".
    /// The box is always on the server here, so rathena's intif_request_guild_storage branch has no counterpart.
    /// </summary>
    public static void Refresh(Player sd, GameWorld world)
    {
        if (!IsOpen(sd)) return;
        GuildStorageBox? box;
        lock (world.Guilds.Sync) box = world.Guilds.StorageBox(sd.Character.GuildId ?? 0);
        if (box is null) return;
        lock (box)
        {
            SendList(sd, world.Data, box);
            sd.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)box.Items.Count, MaxAmount = (ushort)box.MaxAmount }); // clif_updatestorageamount
        }
    }

    /// <summary>The box the player has open (gstor with status set), or null.</summary>
    private static GuildStorageBox? Current(Player sd, GameWorld world)
    {
        lock (world.Guilds.Sync)
        {
            var id = OpenGuild(sd);
            if (id == 0 || id != (sd.Character.GuildId ?? 0)) return null;
            return world.Guilds.StorageBox(id) is { Status: true } b ? b : null;
        }
    }

    /// <summary>clif_parse_MoveToKafra (storage_flag 2) + storage_guild_storageadd. clientIndex is the inventory index the client sent.</summary>
    public static void Add(MapInstance map, Player sd, int clientIndex, int amount)
    {
        if (map.World is not { } world || map.Data is not { } data) return;
        if (Trade.IsTrading(sd)) return; // clif_parse_MoveToKafra: pc_istrading
        if (Current(sd, world) is not { } stor) return;
        lock (stor)
        {
            if (stor.Items.Count > stor.MaxAmount) return;
            var index = clientIndex - 2;
            if (index < 0 || index >= InventoryOps.MaxInventory) return;
            var it = sd.Inventory.FirstOrDefault(i => i.Index == index);
            if (it is null || it.NameId == 0) return;
            if (amount < 1 || amount > it.Amount) return;
            if (it.Cards[0] == 0x0100 && it.Attribute == 1) return; // itemdb_ishatched_egg (CARD0_PET)
            if (it.Equip != 0 || it.EquipSwitch != 0) return; // the client does not offer worn items (Storage.cs does the same)

            var log = new List<GuildStorageLogWrite>();
            var ok = CanAdd(sd, data, it, amount) && Commit(world, sd, stor, log, () =>
            {
                if (!AddItem(sd, data, stor, it, amount, log)) return false;
                InventoryOps.Delete(sd, data, index, amount, reason: 0, notify: true); // pc_delitem(sd,index,amount,0,4,LOG_TYPE_GSTORAGE)
                return true;
            });
            if (!ok)
            {
                sd.Send(new ZcDeleteItemFromStore { Index = (ushort)(index + 1), Amount = 0 }); // clif_storageitemremoved(index, 0)
                sd.Send(new ZcItemThrowAck { Index = (ushort)(index + 2), Count = 0 }); // clif_dropitem(index, 0)
            }
        }
    }

    /// <summary>clif_parse_MoveFromKafra (storage_flag 2) + storage_guild_storageget. clientIndex is the storage index the client sent.</summary>
    public static void Get(MapInstance map, Player sd, int clientIndex, int amount)
    {
        if (map.World is not { } world || map.Data is not { } data) return;
        if (Current(sd, world) is not { } stor) return;
        lock (stor)
        {
            var index = clientIndex - 1;
            if (index < 0) return;
            var it = stor.Items.FirstOrDefault(i => i.Index == index);
            if (it is null || it.NameId == 0) return;
            if (amount < 1 || amount > it.Amount) return;

            var flag = AddItemResult.Success;
            var log = new List<GuildStorageLogWrite>();
            var ok = Commit(world, sd, stor, log, () =>
            {
                flag = InventoryOps.Add(sd, data, it, amount); // pc_additem(sd, &items_guild[index], amount, LOG_TYPE_GSTORAGE)
                if (flag != AddItemResult.Success) return false;
                DelItem(sd, stor, index, amount, log);
                return true;
            });
            if (!ok)
            {
                sd.Send(new ZcDeleteItemFromStore { Index = (ushort)(index + 1), Amount = 0 }); // clif_storageitemremoved(index, 0)
                var fail = flag == AddItemResult.Success ? AddItemResult.Invalid : flag; // a failed write: tell the client it did not work
                if (data.Items.Get(it.NameId) is { } d) sd.Send(InventoryOps.PickupAck(new InventoryItem { Index = 0 }, d, 0, (byte)fail)); // clif_additem(sd,0,0,flag)
            }
        }
    }

    /// <summary>storage_guild_storageclose (CZ_CLOSE_STORE with storage_flag 2). Nothing to save: every move was written.</summary>
    public static void Close(Player sd, GameWorld world)
    {
        sd.Send(new ZcCloseStore()); // clif_storageclose
        lock (world.Guilds.Sync)
        {
            var id = OpenGuild(sd);
            if (id != 0 && world.Guilds.StorageBox(id) is { } stor) stor.Status = false;
            SetFlag(sd, 0);
        }
    }

    /// <summary>
    /// storage_guild_storage_quit. flag false: leaving the map or the game (no packet); flag true: the guild broke
    /// (the close packet, nothing saved).
    /// </summary>
    /// <summary>The lock Quit takes without a world (unit tests): only the player's own flag changes then.</summary>
    private static readonly object NoWorld = new();

    public static void Quit(Player sd, GameWorld? world, bool broken)
    {
        if (!IsOpen(sd)) return;
        if (broken) sd.Send(new ZcCloseStore());
        lock (world?.Guilds.Sync ?? NoWorld)
        {
            var id = OpenGuild(sd);
            if (id != 0 && world?.Guilds.StorageBox(id) is { } stor) stor.Status = false; // CSAVE_QUIT closes it
            SetFlag(sd, 0);
        }
    }

    /// <summary>storage_guild_log_read: the newest rows of the player's guild as ZC_ACK_GUILDSTORAGE_LOG.</summary>
    public static GuildStorageLogResult ReadLog(Player sd, GameWorld world)
    {
        var guildId = world.Guilds.Read(() => sd.Character.GuildId ?? 0);
        List<GuildStorageLogEntry> log;
        GuildStorageLogResult ret;
        try
        {
            log = world.Guilds.StorageStore.ReadLogAsync(guildId, MaxLogPacket).GetAwaiter().GetResult();
            ret = log.Count == 0 ? GuildStorageLogResult.Empty : GuildStorageLogResult.FinalSuccess;
        }
        catch (Exception e)
        {
            world.Guilds.OnError(e); // SqlStmt_ShowDebug
            log = [];
            ret = GuildStorageLogResult.Failed;
        }
        sd.Send(LogPacket(world.Data, log, ret));
        return ret;
    }

    /// <summary>clif_guild_storage_log.</summary>
    public static ZcAckGuildstorageLog LogPacket(GameData data, IReadOnlyList<GuildStorageLogEntry> log, GuildStorageLogResult result)
    {
        var p = new ZcAckGuildstorageLog { Result = (ushort)result };
        if (result != GuildStorageLogResult.FinalSuccess) return p;
        p.Amount = (ushort)log.Count;
        foreach (var e in log)
            p.Items.Add(new ZcAckGuildstorageLogSub
            {
                Id = (uint)e.Id, ItemId = (uint)e.Item.NameId, Amount = Math.Abs(e.Amount),
                Action = (byte)(e.Amount > 0 ? 1 : 0), // action = true(put), false(get)
                Refine = e.Item.Refine, UniqueId = e.Item.UniqueId, IsIdentified = (byte)(e.Item.Identify ? 1 : 0),
                ItemType = (ushort)(data.Items.Get(e.Item.NameId)?.ClientType ?? 0), Slot = Storage.Slot(e.Item),
                Name = Bytes(e.Name), Time = Bytes(e.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")), // MySQL DATETIME text
                Attribute = e.Item.Attribute,
            });
        return p;
    }

    private static byte[] Bytes(string s)
    {
        var b = Encoding.Latin1.GetBytes(s);
        return b.Length < 24 ? b : b[..23]; // safestrncpy(..., NAME_LENGTH)
    }

    /// <summary>The refusals of storage_guild_additem that print a message (checked before anything changes).</summary>
    private static bool CanAdd(Player sd, GameData data, InventoryItem it, int amount)
    {
        // the stack limit returns before the messages (storage.cpp:741-742); AddItem fails on it without one
        if (data.Items.Get(it.NameId) is { } id && InventoryOps.OverStack(id.StackGuildStorage, id, amount)) return true;
        // itemdb_canguildstore || expire_time: "This item cannot be stored."
        if (!ItemViews.Allowed(it, data.Items, ItemTrade.NoGuildStorage, data.Groups.Level(sd.GroupId)) || it.ExpireTime is not null)
        {
            Cart.Display(sd, data.Msg(264));
            return false;
        }
        // bound == BOUND_ACCOUNT || bound > BOUND_GUILD: "This bounded item cannot be stored there."
        if ((it.Bound == 1 || it.Bound > 2) && !sd.CanGiveBoundedItems(data.Groups))
        {
            Cart.Display(sd, data.Msg(294));
            return false;
        }
        return true;
    }

    /// <summary>storage_guild_additem after its message checks.</summary>
    private static bool AddItem(Player sd, GameData data, GuildStorageBox stor, InventoryItem item, int amount, List<GuildStorageLogWrite> log)
    {
        if (item.NameId == 0 || amount <= 0) return false;
        if (data.Items.Get(item.NameId) is not { } id) return false;
        if (InventoryOps.OverStack(id.StackGuildStorage, id, amount)) return false; // item stack limitation (storage.cpp:741-742)
        if (InventoryOps.IsStackable(id))
        {
            var same = stor.Items.FirstOrDefault(s => Storage.CompareItem(s, item));
            if (same is not null)
            {
                if (amount > InventoryOps.MaxAmount - same.Amount || InventoryOps.OverStack(id.StackGuildStorage, id, amount, same.Amount)) return false; // storage.cpp:757
                same.Amount += amount;
                sd.Send(ItemAdded(same, id, amount)); // clif_storageitemadded
                Log(sd, stor, same, amount, log);
                return true;
            }
        }
        var used = stor.Items.Select(s => s.Index).ToHashSet();
        var i = 0;
        while (i < stor.MaxAmount && used.Contains(i)) i++;
        if (i >= stor.MaxAmount) return false;
        var copy = item.Clone();
        copy.DbId = 0;
        copy.Index = i;
        copy.Amount = amount;
        stor.Items.Add(copy);
        sd.Send(ItemAdded(copy, id, amount));
        sd.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)stor.Items.Count, MaxAmount = (ushort)stor.MaxAmount }); // clif_updatestorageamount
        Log(sd, stor, copy, amount, log);
        return true;
    }

    /// <summary>storage_guild_additem2 (storage.cpp:794-832): no messages, packets or log rows; a stack is cut to what fits.</summary>
    internal static bool AddItem2(GameData data, GuildStorageBox stor, InventoryItem item, int amount)
    {
        if (item.NameId == 0 || amount <= 0) return false;
        if (data.Items.Get(item.NameId) is not { } id || item.ExpireTime is not null) return false;
        if (InventoryOps.IsStackable(id))
        {
            var same = stor.Items.FirstOrDefault(s => s.Index < stor.MaxAmount && Storage.CompareItem(s, item));
            if (same is not null)
            {
                // Set the amount, make it fit with max amount
                amount = Math.Min(amount, (id.StackGuildStorage ? id.StackAmount : InventoryOps.MaxAmount) - same.Amount);
                same.Amount += amount;
                return true;
            }
        }
        // Add the item
        var used = stor.Items.Select(s => s.Index).ToHashSet();
        var i = 0;
        while (i < stor.MaxAmount && used.Contains(i)) i++;
        if (i >= stor.MaxAmount) return false;
        var copy = item.Clone();
        copy.DbId = 0;
        copy.Index = i;
        copy.Amount = amount;
        stor.Items.Add(copy);
        return true;
    }

    /// <summary>e_bound_type BOUND_GUILD (mmo.hpp).</summary>
    private const int BoundGuild = 2;

    /// <summary>
    /// guild_retrieveitembound for an online member (src/map/guild.cpp:1323-1342): pc_bound_chk(BOUND_GUILD); with any, the
    /// members who have the storage open are closed, each item goes into the guild storage (storage_guild_additem, with
    /// its messages and log rows) and leaves the inventory whether it fitted or not (pc_delitem type 0, reason 4), then
    /// storage_guild_storageclose. The inventory and the storage are written in one transaction (Commit); a failed write
    /// changes nothing. The storage is read first when it was not loaded (GuildService.EnsureStorage). Call on the
    /// member's map actor, with no trade waiting for its outcome (Trade.WhenSettled); guildId is the guild being left. Since local batch 29.
    /// </summary>
    public static void RetrieveBound(Player sd, GameWorld world, int guildId)
    {
        var data = world.Data;
        var list = sd.Inventory.Where(i => i.NameId > 0 && i.Amount > 0 && i.Bound == BoundGuild).OrderBy(i => i.Index).ToList(); // pc_bound_chk
        if (list.Count == 0) return;
        GuildStorageBox? stor;
        try { stor = world.Guilds.EnsureStorage(guildId); } // guild2storage
        catch (Exception e)
        {
            world.Guilds.OnError(e); // the storage could not be read: the items stay
            return;
        }
        if (stor is null) // guild gone: nothing to store them in, pc_delitem still runs
        {
            foreach (var it in list) InventoryOps.Delete(sd, data, it.Index, it.Amount, reason: 4);
            Close(sd, world);
            return;
        }
        bool open;
        lock (world.Guilds.Sync) open = stor.Status;
        if (open) world.Guilds.CloseStorageUsers(guildId); // Someone is in guild storage, close them
        lock (stor)
        {
            var log = new List<GuildStorageLogWrite>();
            Commit(world, sd, stor, log, () =>
            {
                foreach (var it in list) // Loop the matching items, gstorage_additem takes care of opening storage
                {
                    if (CanAdd(sd, data, it, it.Amount)) AddItem(sd, data, stor, it, it.Amount, log);
                    InventoryOps.Delete(sd, data, it.Index, it.Amount, reason: 4); // pc_delitem(sd,idx,amount,0,4,LOG_TYPE_GSTORAGE)
                }
                return true;
            });
        }
        Close(sd, world); // Close and save the storage
    }

    /// <summary>
    /// guild_retrieveitembound for an offline member: intif_itembound_guild_retrieve -> mapif_parse_itembound_retrieve
    /// (src/char/int_storage.cpp:270-396) -> intif_parse_itembound_store2gstorage (src/map/intif.cpp:3391-3418). The char
    /// side's guild-bound inventory rows move into the guild storage with storage_guild_additem2 (what does not fit is
    /// dropped, as there) in one transaction (IGuildStorageStore.RetrieveBound); a failed write changes nothing. The
    /// members with the storage open were closed before (GuildService.RetrieveItemBound). Runs off the map actors.
    /// </summary>
    public static void RetrieveBoundOffline(GameWorld world, int charId, int guildId)
    {
        GuildStorageBox? stor;
        try { stor = world.Guilds.EnsureStorage(guildId); }
        catch (Exception e)
        {
            world.Guilds.OnError(e);
            return;
        }
        if (stor is null) return; // guild_search failed: intif_itembound_guild_retrieve is not sent
        lock (stor)
        {
            var before = stor.Items.Select(i => i.Clone()).ToList();
            try
            {
                world.Guilds.StorageStore.RetrieveBound(charId, stor, items =>
                {
                    foreach (var it in items) AddItem2(world.Data, stor, it, it.Amount); // the failed ones are only counted there
                });
            }
            catch (Exception e)
            {
                stor.Items.Clear();
                stor.Items.AddRange(before);
                world.Guilds.OnError(e);
            }
        }
    }

    /// <summary>storage_guild_delitem.</summary>
    private static bool DelItem(Player sd, GuildStorageBox stor, int n, int amount, List<GuildStorageLogWrite> log)
    {
        var it = stor.Items.FirstOrDefault(i => i.Index == n);
        if (it is null || it.Amount < amount) return false;
        Log(sd, stor, it, -amount, log); // Log before removing it
        it.Amount -= amount;
        if (it.Amount == 0)
        {
            stor.Items.Remove(it);
            sd.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)stor.Items.Count, MaxAmount = (ushort)stor.MaxAmount });
        }
        sd.Send(new ZcDeleteItemFromStore { Index = (ushort)(n + 1), Amount = (uint)amount }); // clif_storageitemremoved
        return true;
    }

    /// <summary>storage_guild_log: guild id, char id, name and the item as it is now.</summary>
    private static void Log(Player sd, GuildStorageBox stor, InventoryItem item, int amount, List<GuildStorageLogWrite> log) =>
        log.Add(new GuildStorageLogWrite(stor.GuildId, sd.CharId, sd.Character.Name, item.Clone(), amount));

    /// <summary>
    /// Runs change with the member's packets held back, then writes the member and the storage in one transaction.
    /// When the change reports a failure or the write fails, the inventory, weight and storage are put back (the same item
    /// objects, as EconomyCommit does) and the packets dropped. A member whose cross-map trade is not settled yet is not
    /// changed (Trade.Unsettled): this write would store the trade's half before it is decided. Code review R8-3.
    /// </summary>
    private static bool Commit(GameWorld world, Player sd, GuildStorageBox stor, List<GuildStorageLogWrite> log, Func<bool> change)
    {
        if (Trade.Unsettled(sd) is not null) return false;
        var inventory = EconomyCommit.Save(sd.Inventory);
        var weight = sd.Status.Weight;
        var items = EconomyCommit.Save(stor.Items);
        sd.HeldPackets = [];
        bool ok;
        try
        {
            ok = change();
            if (ok) world.Guilds.StorageStore.Commit(sd, stor, log);
        }
        catch (Exception e)
        {
            world.Guilds.OnError(e);
            ok = false;
        }
        if (!ok)
        {
            EconomyCommit.Put(sd.Inventory, inventory);
            sd.Status.Weight = weight;
            EconomyCommit.Put(stor.Items, items);
            sd.HeldPackets = null;
            Status.WeightStatus.Resync(sd); // the overweight statuses follow the old weight
            return false;
        }
        var held = sd.HeldPackets!;
        sd.HeldPackets = null;
        foreach (var packet in held) sd.Send(packet);
        return true;
    }

    /// <summary>clif_storageitemadded.</summary>
    private static ZcAddItemToStore ItemAdded(InventoryItem it, ItemData d, int amount) => new()
    {
        Index = (short)(it.Index + 1), Amount = amount, ItemId = (uint)it.NameId, ItemType = (byte)d.ClientType,
        Identified = (byte)(it.Identify ? 1 : 0), Damaged = (byte)it.Attribute, Refine = it.Refine,
        Slot = Storage.Slot(it), OptionData = Storage.Options(it), Grade = it.EnchantGrade,
    };

    /// <summary>clif_storagelist with "Guild Storage" (same packets as the account storage, Storage.cs).</summary>
    private static void SendList(Player p, GameData data, GuildStorageBox stor)
    {
        var normal = new List<NormalitemInfo>();
        var equip = new List<EquipitemInfo>();
        foreach (var it in stor.Items.OrderBy(i => i.Index))
        {
            if (data.Items.Get(it.NameId) is not { } d) continue;
            if (!InventoryOps.IsStackable(d))
                equip.Add(new EquipitemInfo
                {
                    Index = (short)(it.Index + 1), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Location = (uint)d.Locations,
                    WearState = it.Equip, RefiningLevel = it.Refine, Slot = Storage.Slot(it), HireExpireDate = 0,
                    BindOnEquipType = (ushort)(it.Bound != 0 ? 2 : d.BindOnEquip ? 1 : 0),
                    WItemSpriteNumber = (ushort)((d.Locations & EquipPos.Visible) != 0 ? d.View : 0),
                    OptionCount = (byte)it.Options.Length, OptionData = Storage.Options(it), Grade = it.EnchantGrade,
                    Flag = (byte)((it.Identify ? 1 : 0) | (it.Attribute != 0 ? 2 : 0) | (it.Favorite ? 4 : 0)),
                });
            else
                normal.Add(new NormalitemInfo
                {
                    Index = (short)(it.Index + 1), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Count = (short)it.Amount,
                    WearState = (uint)d.Locations, Slot = Storage.Slot(it), HireExpireDate = 0,
                    Flag = (byte)((it.Identify ? 1 : 0) | (it.Favorite ? 2 : 0)),
                });
        }
        Storage.SendList(p, Name, normal, equip);
    }
}
