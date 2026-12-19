// Barter shops (NPCTYPE_BARTER): the NPCs made from npc/barters.yml, their windows, the exchange and the stock kept in
// table barter. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:805-874 BarterDatabase::loadingFinished (the NPC and the stock from / to table barter),
//    2275-2282 npc_click (NPCTYPE_BARTER), 3139-3401 npc_barter_purchase
//  - src/map/clif.cpp:23196-23255 clif_barter_open, 23258-23265 clif_parse_barter_close, 23267-23348 clif_parse_barter_buy,
//    23350-23425 clif_barter_extended_open, 23428-23435 clif_parse_barter_extended_close,
//    23437-23518 clif_parse_barter_extended_buy, 12286-12293 clif_npc_buy_result
//  - src/map/pc.cpp:6958-6959 pc_setpos (both windows closed)
//  - src/map/itemdb.cpp:4944-4947 item_data::inventorySlotNeeded
//
// Differences on purpose:
// - The items taken, the zeny and the items given are written in one database transaction before the result packet
//   (Items/EconomyCommit.cs); when the write fails nothing changed, the stock is put back and the client gets
//   PURCHASE_FAIL_EXCHANGE_FAILED. The stock rows are written to table barter after that transaction, one after the
//   other on a background queue (rathena: REPLACE on the map thread during the exchange); a failed row write is logged.
// - A floating barter NPC is shared by every map actor, so the stock is checked and lowered under a lock on the NPC.
// - Requirements that are not stackable are counted before the slots are searched: more than the inventory holds
//   fails at once with PURCHASE_FAIL_GOODS (rathena searches amount times and fails the same way).
// - The amount column is an integer (rathena SMALLINT UNSIGNED with '%hu', which cuts a stock above 65535).
// - item_data flag.guid (inventorySlotNeeded) is not in ro_server's item_db, so only nonstackable items need a slot each.
// - barter_db.reload on @reloadscript is not ported (@reloadbarterdb is: Reload).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Economy;

/// <summary>One row of table barter: the stock left of one item (Index) of one barter shop (Name).</summary>
public sealed record BarterStockRow(string Name, int Index, int Amount);

/// <summary>Where the barter rows live (RoServer.Host: PostgreSQL; tests: memory).</summary>
public interface IBarterStore
{
    Task<IReadOnlyList<BarterStockRow>> LoadAllAsync();
    /// <summary>REPLACE INTO barter.</summary>
    Task SaveAsync(BarterStockRow row);
    Task DeleteAsync(string name, int index);
}

/// <summary>Keeps the rows in memory (tests, servers without a database).</summary>
public sealed class MemoryBarterStore : IBarterStore
{
    private readonly Dictionary<(string, int), BarterStockRow> _rows = [];

    public Task<IReadOnlyList<BarterStockRow>> LoadAllAsync()
    {
        lock (_rows)
            return Task.FromResult<IReadOnlyList<BarterStockRow>>(
                [.. _rows.Values.OrderBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Index)]);
    }

    public Task SaveAsync(BarterStockRow row)
    {
        lock (_rows) _rows[(row.Name, row.Index)] = row;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string name, int index)
    {
        lock (_rows) _rows.Remove((name, index));
        return Task.CompletedTask;
    }
}

/// <summary>One line of a barter purchase (s_barter_purchase): the shop item and how many.</summary>
public readonly record struct BarterLine(int ShopIndex, uint Amount);

public static class NpcBarter
{
    /// <summary>e_purchase_result values the exchange answers with (clif.hpp:182-201).</summary>
    public const byte FailStockEmpty = 13, FailGoods = 14, FailExchangeFailed = 11;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameWorld, Writer> Writers = new();

    private sealed class Writer
    {
        private Task _last = Task.CompletedTask;
        private readonly Lock _gate = new();

        public void Run(Func<Task> write, Action<string> log)
        {
            lock (_gate)
                _last = _last.ContinueWith(async _ =>
                {
                    try { await write().ConfigureAwait(false); }
                    catch (Exception e) { log($"npc_barter: write failed: {e.Message}"); }
                }, TaskScheduler.Default).Unwrap();
        }

        public Task Flush() { lock (_gate) return _last; }
    }

    /// <summary>Where failed barter writes are reported.</summary>
    public static Action<string> Log { get; set; } = static m => Console.Error.WriteLine(m);

    private static Writer Of(GameWorld w) => Writers.GetValue(w, _ => new Writer());

    /// <summary>Waits for the queued row writes (shutdown, tests).</summary>
    public static Task FlushAsync(GameWorld w) => Of(w).Flush();

    private static void Save(GameWorld w, string name, int index, uint stock)
    {
        if (w.BarterShops is not { } store) return;
        var row = new BarterStockRow(name, index, (int)Math.Min(stock, int.MaxValue));
        Of(w).Run(() => store.SaveAsync(row), Log);
    }

    private static void Delete(GameWorld w, string name, int index)
    {
        if (w.BarterShops is not { } store) return;
        Of(w).Run(() => store.DeleteAsync(name, index), Log);
    }

    /// <summary>
    /// BarterDatabase::loadingFinished, the NPC part: one NPCTYPE_BARTER NPC per barter (on its map, or floating), with
    /// the file's stock. Returns the NPCs made.
    /// </summary>
    public static List<Npc> CreateNpcs(GameWorld w, Action<string> log)
    {
        var made = new List<Npc>();
        foreach (var barter in w.Data.Barters.All)
        {
            var (name, exName) = ParseName(barter.Name);
            if (exName.Length == 0 || exName.Contains("::", StringComparison.Ordinal))
            {
                var invalid = $"0_-1_{barter.X}_{barter.Y}";
                log($"npc_parsename: Invalid unique name. Renaming '{exName}' to '{invalid}'.");
                exName = invalid;
            }
            if (w.Npcs.ByExName(exName) is not null)
            {
                // npc_parsename: duplicate unique name, generate new one (the map id is -1 here: ro_server has none)
                var i = 0;
                string newName;
                do newName = $"{++i}_-1_{barter.X}_{barter.Y}"; while (w.Npcs.ByExName(newName) is not null);
                log($"npc_parsename: Duplicate unique name. Renaming '{exName}' to '{newName}'.");
                exName = newName;
            }
            var nd = w.AddNpc(new NpcSpawn
            {
                Subtype = NpcSubtype.Barter, Map = barter.Map ?? "-", X = barter.X, Y = barter.Y, Dir = barter.Dir,
                Name = System.Text.Encoding.Latin1.GetBytes(name), ExName = exName, Class = barter.Sprite,
                Barter = barter, Source = "npc/barters.yml",
            });
            lock (nd)
                foreach (var item in barter.Items.Values)
                    if (item.StockLimited) nd.BarterStock[item.Index] = item.Stock;
            made.Add(nd);
        }
        w.BarterNpcsMade = true;
        return made;
    }

    /// <summary>
    /// barter_db.reload (@reloadbarterdb, atcommand.cpp:4560-4567): clear() destroys every s_npc_barter, whose destructor
    /// unloads its NPC (npc.cpp:875-889), then load() reads npc/barters.yml again and loadingFinished makes the NPCs and
    /// takes the stock from table barter (npc.cpp:745-872). False when the barter NPCs were never made (no NPCs loaded)
    /// or the data has no files to read.
    /// </summary>
    // Ported from rathena src/map/npc.cpp:745-889 and src/common/database.hpp TypesafeYamlDatabase reload (commit 1c33058), GPL-3.0
    public static async Task<bool> ReloadAsync(GameWorld w, Action<string> log)
    {
        if (!w.BarterNpcsMade || w.Data.Paths is not { } paths) return false;
        foreach (var nd in w.Npcs.All.Where(n => n.Subtype == NpcSubtype.Barter && n.Spawn.Barter is not null).ToList())
            w.UnloadNpc(nd); // npc_unload(nd, true)
        await FlushAsync(w).ConfigureAwait(false); // the stock rows written so far are what the new NPCs read back
        var data = w.Data;
        data.Barters = BarterDb.Load(paths, data.Items, m => data.Maps.TryGetValue(m, out var c) ? (c.Width, c.Height) : null,
            data.Battle.Get("feature.barter", 1) != 0, data.Battle.Get("feature.barter_extended", 1) != 0, log);
        CreateNpcs(w, log);
        await StartAsync(w).ConfigureAwait(false);
        return true;
    }

    /// <summary>npc_parsename: "Display::Unique", or the whole name is both (NPC_NAME_LENGTH 50, mmo.hpp:157).</summary>
    private static (string Name, string ExName) ParseName(string s)
    {
        const int len = 50;
        var p = s.IndexOf("::", StringComparison.Ordinal);
        static string Cut(string v) => v.Length > len ? v[..len] : v;
        return p >= 0 ? (p > len ? s[..len] : s[..p], Cut(s[(p + 2)..])) : (Cut(s), Cut(s));
    }

    /// <summary>
    /// BarterDatabase::loadingFinished, the SQL part: an item with a limited stock takes the amount kept in table barter
    /// and the row is written again; the row of an item without a limit is deleted.
    /// </summary>
    public static async Task StartAsync(GameWorld w)
    {
        if (w.BarterShops is not { } store) return;
        var rows = (await store.LoadAllAsync().ConfigureAwait(false)).ToDictionary(r => (r.Name, r.Index));
        foreach (var nd in w.Npcs.All.Where(n => n.Subtype == NpcSubtype.Barter && n.Spawn.Barter is not null).ToList())
        {
            var barter = nd.Spawn.Barter!;
            foreach (var item in barter.Items.Values)
            {
                if (!item.StockLimited)
                {
                    Delete(w, barter.Name, item.Index);
                    continue;
                }
                uint stock;
                lock (nd)
                {
                    // Previous amount found
                    if (rows.TryGetValue((barter.Name, item.Index), out var row)) nd.BarterStock[item.Index] = (uint)Math.Max(row.Amount, 0);
                    stock = nd.BarterStock[item.Index];
                }
                Save(w, barter.Name, item.Index, stock); // Save or refresh the amount
            }
        }
        await FlushAsync(w).ConfigureAwait(false);
    }

    /// <summary>pc_setpos: sd->state.barter_open = sd->state.barter_extended_open = false.</summary>
    public static void WindowsClosed(Player p)
    {
        var st = NpcPlayerState.Of(p);
        st.BarterOpen = false;
        st.BarterExtendedOpen = false;
    }

    /// <summary>npc_click / callshop on an NPCTYPE_BARTER: the normal or the extended window.</summary>
    public static void Open(Player p, Npc nd, GameData data)
    {
        if (nd.Spawn.Barter is { Extended: true }) OpenExtended(p, nd, data);
        else OpenNormal(p, nd, data);
    }

    private static long StockOf(Npc nd, BarterItem item)
    {
        if (!item.StockLimited) return -1;
        lock (nd) return nd.BarterStock.GetValueOrDefault(item.Index);
    }

    /// <summary>clif_barter_open: nothing when the window is already open or the shop is not in barter_db.</summary>
    public static void OpenNormal(Player p, Npc nd, GameData data)
    {
        var st = NpcPlayerState.Of(p);
        if (nd.Subtype != NpcSubtype.Barter || nd.Spawn.Barter is not { Extended: false } || st.BarterOpen) return;
        if (data.Barters.Find(nd.ExName) is not { } barter) return;
        st.BarterOpen = true;
        var packet = new ZcNpcBarterMarketIteminfo();
        foreach (var item in barter.Items.Values)
        {
            if (data.Items.Get(item.ItemId) is not { } id) continue;
            var sub = new ZcNpcBarterMarketIteminfoSub
            {
                ItemId = (uint)id.Id,
                ItemType = (byte)id.ClientType,
                Amount = (uint)StockOf(nd, item), // -1: no limit
                Weight = (uint)id.Weight,
                Index = (uint)item.Index,
                ViewSprite = (ushort)id.View,
                Location = InventoryOps.EquipPoint(p, data, id), // pc_equippoint_sub
            };
            // It is a normal barter: the first requirement only
            if (item.Requirements.Values.FirstOrDefault() is { } req)
            {
                sub.CurrencyItemId = (uint)req.ItemId;
                sub.CurrencyAmount = (uint)req.Amount;
            }
            packet.Items.Add(sub);
        }
        p.Send(packet);
    }

    /// <summary>clif_barter_extended_open.</summary>
    public static void OpenExtended(Player p, Npc nd, GameData data)
    {
        var st = NpcPlayerState.Of(p);
        if (nd.Subtype != NpcSubtype.Barter || nd.Spawn.Barter is not { Extended: true } || st.BarterExtendedOpen) return;
        if (data.Barters.Find(nd.ExName) is not { } barter) return;
        st.BarterExtendedOpen = true;
        var packet = new ZcNpcExpandedBarterMarketIteminfo();
        foreach (var item in barter.Items.Values)
        {
            if (data.Items.Get(item.ItemId) is not { } id) continue;
            var sub = new ZcNpcExpandedBarterMarketIteminfoSub
            {
                ItemId = (uint)id.Id,
                ItemType = (ushort)id.ClientType,
                Amount = (uint)StockOf(nd, item),
                Weight = (uint)id.Weight,
                Index = (uint)item.Index,
                Zeny = item.Price,
                ViewSprite = (ushort)id.View,
                Location = InventoryOps.EquipPoint(p, data, id),
                RefineLevel = (uint)item.Refine,
            };
            foreach (var req in item.Requirements.Values)
                sub.Currencies.Add(new ZcNpcExpandedBarterMarketIteminfoCurrency
                {
                    ItemId = (uint)req.ItemId,
                    RefineLevel = (ushort)Math.Max(req.Refine, 0),
                    Amount = (uint)req.Amount,
                    ItemType = (ushort)(data.Items.Get(req.ItemId)?.ClientType ?? ItemType.Etc),
                });
            packet.Items.Add(sub);
        }
        packet.ItemsCount = packet.Items.Count;
        p.Send(packet);
    }

    /// <summary>clif_parse_barter_close / clif_parse_barter_extended_close.</summary>
    public static void Close(Player p, bool extended)
    {
        var st = NpcPlayerState.Of(p);
        if (extended ? !st.BarterExtendedOpen : !st.BarterOpen) return;
        st.ShopId = 0;
        if (extended) st.BarterExtendedOpen = false;
        else st.BarterOpen = false;
    }

    /// <summary>
    /// clif_parse_barter_buy / clif_parse_barter_extended_buy: the list is checked (each shop index and each item once),
    /// npc_barter_purchase runs and ZC_PC_PURCHASE_RESULT answers. Null when the packet is ignored (no answer).
    /// </summary>
    public static byte? Buy(MapInstance map, Player p, IReadOnlyList<BarterLine> lines, bool extended)
    {
        var st = NpcPlayerState.Of(p);
        // No shop open
        if (st.ShopId == 0 || (extended ? !st.BarterExtendedOpen : !st.BarterOpen)) return null;
        var nd = map.FindNpc(st.ShopId) ?? map.World?.Npcs.Get(st.ShopId);
        // Unknown shop, not a barter, the other kind of barter
        if (nd is null || nd.Subtype != NpcSubtype.Barter || nd.Spawn.Barter is null || nd.Spawn.Barter.Extended != extended) return null;
        if (map.Data is not { } data || data.Barters.Find(nd.ExName) is not { } barter) return null;
        // Empty purchase list
        if (lines.Count == 0) return null;
        // Make sure each shop index and target item id is only used once
        var purchases = new List<(BarterItem Item, uint Amount)>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            if (!barter.Items.TryGetValue((ushort)lines[i].ShopIndex, out var item)) return null; // Invalid shop index
            for (var j = i + 1; j < lines.Count; j++)
            {
                if (lines[i].ShopIndex == lines[j].ShopIndex) return null; // Same shop index
                if (!barter.Items.TryGetValue((ushort)lines[j].ShopIndex, out var item2)) return null;
                if (item.ItemId == item2.ItemId) return null; // Same target item id
            }
            purchases.Add((item, lines[i].Amount));
        }
        var result = Purchase(map.World, data, p, nd, barter, purchases);
        p.Send(new ZcPcPurchaseResult { Result = result }); // clif_npc_buy_result
        return result;
    }

    /// <summary>
    /// npc_barter_purchase, with the stock changed under a lock on the NPC and every change written in one transaction.
    /// </summary>
    public static byte Purchase(GameWorld? world, GameData data, Player p, Npc nd, Barter barter, IReadOnlyList<(BarterItem Item, uint Amount)> purchases)
    {
        lock (nd)
        {
            var stockBefore = new Dictionary<int, uint>(nd.BarterStock);
            byte result = FailExchangeFailed;
            var changed = false;
            var ok = EconomyCommit.Run(world?.Economy, [p], () =>
            {
                (result, changed) = Exchange(data, p, nd, purchases);
                return changed;
            });
            if (changed && !ok)
            {
                // the database write failed: memory was put back, so is the stock
                nd.BarterStock.Clear();
                foreach (var (k, v) in stockBefore) nd.BarterStock[k] = v;
                return FailExchangeFailed;
            }
            if (changed && world is not null)
                foreach (var (item, _) in purchases)
                    if (item.StockLimited && nd.BarterStock.TryGetValue(item.Index, out var left) && stockBefore.GetValueOrDefault(item.Index) != left)
                        Save(world, barter.Name, item.Index, left);
            return result;
        }
    }

    private static bool Usable(InventoryItem it, int nameId, int refine, bool hideFav) =>
        it.NameId == nameId
        && it.Equip == 0 // Equipped items are not taken into account
        && it.EquipSwitch == 0 // Items in equip switch are not taken into account
        && !(hideFav && it.Favorite) // Server is configured to hide favorite items on selling
        && (refine < 0 || it.Refine == refine); // If necessary, check if the refine rate matches

    /// <summary>npc_barter_purchase: (result, whether anything changed).</summary>
    private static (byte Result, bool Changed) Exchange(GameData data, Player p, Npc nd, IReadOnlyList<(BarterItem Item, uint Amount)> purchases)
    {
        long requiredZeny = 0, requiredWeight = 0, reducedWeight = 0;
        var requiredSlots = 0;
        var requiredItems = new Dictionary<int, long>(); // by inventory index
        var inventory = p.Inventory.OrderBy(i => i.Index).ToList();
        var hideFav = data.Battle.Get("hide_fav_sell", 0) != 0;
        var bought = new List<(BarterItem Item, uint Amount, ItemData Data)>(purchases.Count);

        foreach (var (item, amount) in purchases)
        {
            if (data.Items.Get(item.ItemId) is not { } d) return (FailExchangeFailed, false);
            if (item.StockLimited && nd.BarterStock.GetValueOrDefault(item.Index) < amount) return (FailStockEmpty, false);
            var check = amount > int.MaxValue ? NpcShop.AddCheck.OverAmount : NpcShop.CheckAddItem(p, d, (int)amount);
            if (check == NpcShop.AddCheck.OverAmount) return ((byte)PurchaseResult.FailCount, false);
            if (check == NpcShop.AddCheck.New) requiredSlots += InventoryOps.IsStackable(d) ? 1 : (int)amount; // inventorySlotNeeded
            requiredZeny += (long)item.Price * amount;
            requiredWeight += (long)d.Weight * amount;

            foreach (var req in item.Requirements.Values)
            {
                if (data.Items.Get(req.ItemId) is not { } id) return (FailExchangeFailed, false);
                var need = (long)req.Amount * amount;
                if (InventoryOps.IsStackable(id))
                {
                    var slot = inventory.FirstOrDefault(it => Usable(it, req.ItemId, req.Refine, hideFav));
                    if (slot is null) return (FailGoods, false); // Required item not found
                    // Found a match, accumulate required amount; check if there are still enough items available
                    requiredItems[slot.Index] = requiredItems.GetValueOrDefault(slot.Index) + need;
                    if (requiredItems[slot.Index] > slot.Amount) return (FailGoods, false);
                }
                else
                {
                    if (need > inventory.Count) return (FailGoods, false);
                    for (long n = 0; n < need; n++)
                    {
                        // Found a match, since it is not stackable, check if it was already taken
                        var slot = inventory.FirstOrDefault(it => Usable(it, req.ItemId, req.Refine, hideFav) && !requiredItems.ContainsKey(it.Index));
                        if (slot is null && req.Refine >= 0)
                        {
                            // Maybe the refine level did not match: try a higher refine level, from the next lowest up
                            for (var refine = req.Refine + 1; refine <= GameConstants.MaxRefine && slot is null; refine++)
                            {
                                var r = refine;
                                slot = inventory.FirstOrDefault(it => Usable(it, req.ItemId, r, hideFav) && !requiredItems.ContainsKey(it.Index));
                            }
                        }
                        if (slot is null) return (FailGoods, false); // No matching entry found
                        requiredItems[slot.Index] = 1; // Mark it as taken
                    }
                }
                reducedWeight += need * id.Weight;
            }
            bought.Add((item, amount, d));
        }

        if (p.Character.Zeny < requiredZeny) return ((byte)PurchaseResult.FailMoney, false); // Check if there is enough Zeny
        if (p.Status.Weight + requiredWeight - reducedWeight > p.Status.MaxWeight) return ((byte)PurchaseResult.FailWeight, false);
        if (NpcShop.InventoryBlank(p) < requiredSlots) return ((byte)PurchaseResult.FailCount, false);

        foreach (var (index, amount) in requiredItems.OrderBy(e => e.Key))
            if (!InventoryOps.Delete(p, data, index, (int)amount)) return (FailExchangeFailed, true); // pc_delitem(.., 0, 0, LOG_TYPE_BARTER)
        if (requiredZeny > 0) Experience.PayZeny(p, (int)requiredZeny);

        foreach (var (item, amount, d) in bought)
        {
            if (item.StockLimited) nd.BarterStock[item.Index] = nd.BarterStock.GetValueOrDefault(item.Index) - amount;
            if (InventoryOps.IsStackable(d))
            {
                if (InventoryOps.Add(p, data, new InventoryItem { NameId = d.Id, Identify = true }, (int)amount) != AddItemResult.Success)
                    return (FailExchangeFailed, true);
            }
            else if (d.Type == ItemType.PetEgg)
            {
                for (var i = 0u; i < amount; i++)
                    if (!PetPort.CreateEgg(p, data, d.Id)) return (FailExchangeFailed, true);
            }
            else
            {
                for (var i = 0u; i < amount; i++)
                    if (InventoryOps.Add(p, data, new InventoryItem { NameId = d.Id, Identify = true, Refine = (byte)item.Refine }, 1) != AddItemResult.Success)
                        return (FailExchangeFailed, true);
            }
        }
        return ((byte)PurchaseResult.Succeed, true);
    }
}
