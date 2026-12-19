// Marketshop stock persistence (NPCTYPE_MARKETSHOP, table market).
// Ported from rathena src/map/npc.cpp (commit 1c33058), GPL-3.0:
//  - 4794-4800 npc_market_tosql, 4808-4819 npc_market_delfromsql_
//  - 4824-4884 npc_market_checkall_sub, 4906-4915 npc_market_checkall, 4920-4966 npc_market_fromsql
//  - 4213-4219 npc_parse_shop (a marketshop's items are written as parsed)
//
// Differences on purpose:
// - The writes go to IMarketShopStore one after the other on a background queue (rathena writes on the map
//   thread with a blocking query); a failed write is logged and the stock in memory stays.
// - fromsql + the parse-time writes + checkall run once after the NPCs are registered (Start), in that order
//   of effect: the script's items are written, then the rows read before were applied back and written.
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Economy;

/// <summary>One row of table market.</summary>
public sealed record MarketShopRow(string Name, int ItemId, int Price, int Amount, int Flag);

/// <summary>Where the market rows live (RoServer.Host: PostgreSQL; tests: memory).</summary>
public interface IMarketShopStore
{
    Task<IReadOnlyList<MarketShopRow>> LoadAllAsync();
    Task SaveAsync(MarketShopRow row);
    /// <summary>itemId null: every row of the NPC (npc_market_clearfromsql).</summary>
    Task DeleteAsync(string name, int? itemId);
}

/// <summary>Keeps the rows in memory (tests, servers without a database).</summary>
public sealed class MemoryMarketShopStore : IMarketShopStore
{
    private readonly Dictionary<(string, int), MarketShopRow> _rows = [];

    public Task<IReadOnlyList<MarketShopRow>> LoadAllAsync()
    {
        lock (_rows) return Task.FromResult<IReadOnlyList<MarketShopRow>>([.. _rows.Values.OrderBy(r => r.Name, StringComparer.Ordinal)]);
    }

    public Task SaveAsync(MarketShopRow row)
    {
        lock (_rows) _rows[(row.Name, row.ItemId)] = row;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string name, int? itemId)
    {
        lock (_rows)
            foreach (var k in _rows.Keys.Where(k => k.Item1 == name && (itemId is null || k.Item2 == itemId)).ToList())
                _rows.Remove(k);
        return Task.CompletedTask;
    }
}

public static class NpcMarket
{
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
                    catch (Exception e) { log($"npc_market: write failed: {e.Message}"); }
                }, TaskScheduler.Default).Unwrap();
        }

        public Task Flush() { lock (_gate) return _last; }
    }

    /// <summary>Where market writes are reported when they fail.</summary>
    public static Action<string> Log { get; set; } = static m => Console.Error.WriteLine(m);

    private static Writer Of(GameWorld w) => Writers.GetValue(w, _ => new Writer());

    /// <summary>npc_market_tosql: REPLACE the row of one item.</summary>
    public static void ToSql(GameWorld w, Npc nd, NpcShopItem it)
    {
        if (w.MarketShops is not { } store) return;
        var row = new MarketShopRow(nd.ExName, it.ItemId, it.Price, it.Qty, it.Flag);
        Of(w).Run(() => store.SaveAsync(row), Log);
    }

    /// <summary>npc_market_delfromsql_.</summary>
    public static void DelFromSql(GameWorld w, string exName, int? itemId)
    {
        if (w.MarketShops is not { } store) return;
        Of(w).Run(() => store.DeleteAsync(exName, itemId), Log);
    }

    /// <summary>Waits for the queued writes (shutdown, tests).</summary>
    public static Task FlushAsync(GameWorld w) => Of(w).Flush();

    /// <summary>
    /// npc_market_fromsql, the writes of npc_parse_shop and npc_market_checkall after the NPCs are registered:
    /// stock and price kept in table market win over the script's (the stock only for an item with a limited stock).
    /// </summary>
    public static async Task StartAsync(GameWorld w, Action<string> log)
    {
        if (w.MarketShops is not { } store) return;
        var rows = await store.LoadAllAsync().ConfigureAwait(false);
        var byName = new Dictionary<string, List<MarketShopRow>>(StringComparer.Ordinal);
        foreach (var r in rows)
        {
            if (w.Data.Items.Get(r.ItemId) is not { } id)
            {
                log($"npc_market_fromsql: Invalid sell item in table 'market' (id '{r.ItemId}').");
                continue;
            }
            var row = r;
            if (r.Price * 0.75 < id.Sell * 1.24) // Exploit possible: you can buy and sell back with profit
            {
                log($"npc_market_fromsql: Item {id.Name} [{r.ItemId}] discounted buying price ({r.Price}->{(int)(r.Price * 0.75)}) is less than overcharged selling price ({id.Sell}->{(int)(id.Sell * 1.24)}) in table 'market'. Assigning to current sell value.");
                row = r with { Price = id.Sell };
            }
            if (!byName.TryGetValue(r.Name, out var list)) byName[r.Name] = list = [];
            list.Add(row);
        }
        // npc_parse_shop: every marketshop's items as the script has them
        foreach (var nd in w.Npcs.All.Where(n => n.Subtype == NpcSubtype.Shop && n.Spawn.ShopType == NpcShopType.MarketShop))
            foreach (var it in nd.Shop) ToSql(w, nd, it);
        if (byName.Count == 0) return;
        log($"Checking '{byName.Count}' NPC Markets...");
        foreach (var (name, list) in byName) CheckOne(w, name, list, log);
        log($"Done checking '{byName.Count}' NPC Markets.");
    }

    /// <summary>npc_market_checkall_sub.</summary>
    private static void CheckOne(GameWorld w, string name, List<MarketShopRow> market, Action<string> log)
    {
        var nd = w.Npcs.ByExName(name);
        if (nd is null)
        {
            log($"npc_market_checkall_sub: NPC '{name}' not found, removing...");
            DelFromSql(w, name, null);
            return;
        }
        if (nd.Subtype != NpcSubtype.Shop || nd.Spawn.ShopType != NpcShopType.MarketShop || nd.Shop.Count == 0)
        {
            log($"npc_market_checkall_sub: NPC '{nd.ExName}' is not proper for market, removing...");
            DelFromSql(w, nd.ExName, null);
            return;
        }
        foreach (var list in market)
        {
            var shop = nd.Shop;
            var j = -1;
            for (var k = 0; k < shop.Count; k++) if (shop[k].ItemId == list.ItemId) { j = k; break; }
            if (j >= 0) // Reloading stock from `market` table
            {
                var qty = shop[j].Qty > -1 ? list.Amount : shop[j].Qty;
                nd.SetShopEntry(j, shop[j] with { Price = list.Price, Qty = qty, Flag = list.Flag });
                ToSql(w, nd, nd.Shop[j]);
                continue;
            }
            if ((list.Flag & 1) != 0) // Item added by npcshopitem/npcshopadditem, add new entry
            {
                // rathena reads qty of the new (uninitialised) entry; the row's amount is taken here (inference)
                var added = new NpcShopItem(list.ItemId, list.Price, list.Amount, list.Flag);
                nd.SetShop([.. shop, added]);
                ToSql(w, nd, added);
            }
            else // Removing "out-of-date" entry
            {
                log($"npc_market_checkall_sub: NPC '{nd.ExName}' does not sell item {list.ItemId} (qty {list.Amount}), deleting...");
                DelFromSql(w, nd.ExName, list.ItemId);
            }
        }
    }
}
