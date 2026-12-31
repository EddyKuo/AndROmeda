// @autotrade on the network side: the closing connection of an autotrader, the character without a client, and the
// autotraders that come back when the server starts. Ported from rathena src/map/clif.cpp:25684-25688 (eof with
// state.autotrade: the session goes, the character stays), src/map/vending.cpp:595-690 (do_init_vending_autotrade:
// pc_setnewpc with state.autotrade = 1|2, chrif_authreq), src/map/intif.cpp:3511-3515 (TABLE_CART:
// clif_parse_LoadEndAck(fd 0) and the pc_autotrade_timer after feature.autotrade_open_delay), src/map/pc.cpp:14851-14869
// (pc_autotrade_timer: vending_reopen, map_quit when no shop opened), src/map/buyingstore.cpp:596-760 (buyingstore_reopen,
// do_init_buyingstore_autotrade: state.autotrade = 1|4) and src/map/clif.cpp:10981, 11132 (no NPC events
// for an autotrader) (commit 1c33058), GPL-3.0. The rules are RoServer.Core/Items/Autotrade.cs.
//
// Differences: the autotrader enters through the same steps as a login without the client packets that need an
// answer (no CZ_NOTIFY_ACTORINIT): the inventory, then on its map queue LoadEnd, map.Add, the cart and the saved status
// changes; PlayerLogin / PlayerMapLoaded events, quests and the guild notice of clif_parse_LoadEndAck are not run.
using RoServer.Bootstrap;
using RoServer.Core;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed partial class MapServer
{
    /// <summary>The client of an autotrader: sends nowhere; Disconnect (a sale that empties the shop, the timeout, @kick, a new login) leaves.</summary>
    private sealed class AutotradeClient(MapServer server) : IClient
    {
        private int _gone;
        public Player? Player { get; set; }

        public void Send(IPacket packet) { }

        public void Disconnect()
        {
            if (Player is not { } p || Interlocked.Exchange(ref _gone, 1) != 0) return;
            AutotradeState.Of(p).Flags = 0; // map_quit of an autotrader
            server._running.Add(Task.Run(async () =>
            {
                try { await server.LeaveAsync(new Session { Player = p, ConnectNew = false }); }
                catch (Exception ex) { Console.Error.WriteLine($"map: {p.Character.Name}: leaving failed: {ex}"); } // no connection reports it
            }));
        }
    }

    /// <summary>
    /// clif.cpp:25684-25688: the connection of a player in autotrade closed; the character stays on its map with a client
    /// that sends nowhere and is saved (chrif_save CSAVE_AUTOTRADE writes the shop with autotrade = 1). False: not autotrading.
    /// </summary>
    private bool KeepAutotrader(Session s)
    {
        if (s.Player is not { } p || !Autotrade.IsOn(p)) return false;
        p.ReplaceClient(new AutotradeClient(this) { Player = p });
        Console.WriteLine($"map: Character '{p.Character.Name}' logged off (using @autotrade).");
        Post(p, map => SaveInBackground(p, map));
        return true;
    }

    /// <summary>
    /// do_init_vending_autotrade: the stored autotrade shops come back (call before the map port opens). Each opens again
    /// after feature.autotrade_open_delay; its rows (IAutotradeStore.LoadShopsAsync) stay until the save that follows
    /// replaces them, and go when the character cannot be loaded. After an error they stay for the next start. Returns how
    /// many characters were loaded.
    /// </summary>
    public async Task<int> RestoreAutotradersAsync(IReadOnlyList<AutotradeShop> shops, IAccountStore accounts, IAutotradeStore store)
    {
        Vending.IdsAfter(shops.Select(s => s.Id).DefaultIfEmpty().Max());
        var loaded = 0;
        var items = 0;
        foreach (var shop in shops)
        {
            try
            {
                if (!await RestoreAutotraderAsync(shop, accounts))
                {
                    await store.RemoveShopAsync(shop.Id);
                    continue;
                }
                loaded++;
                items += shop.Items.Count;
            }
            catch (Exception ex) { Console.Error.WriteLine($"vending_reopen: load failed for autotrader CID={shop.CharId}/AID={shop.AccountId}: {ex.Message}"); }
        }
        if (shops.Count > 0) Console.WriteLine($"map: Done loading '{loaded}' vending autotraders with '{items}' items.");
        return loaded;
    }

    private Task<bool> RestoreAutotraderAsync(AutotradeShop shop, IAccountStore accounts) =>
        RestoreAsync(shop.AccountId, shop.CharId, p => Autotrade.MarkLoading(p, world.Data.Battle, shop, null), accounts, (map, p) =>
        {
            var fail = Autotrade.Reopen(world, map, p, Autotrade.WithOverrides(shop, world.Data.Battle));
            if (fail == 0)
                Console.WriteLine($"map: Vending loaded for '{p.Character.Name}' with '{VendingState.Of(p).Entries.Count}' items at {map.Name} ({p.X},{p.Y})");
            else
                Console.Error.WriteLine($"vending_reopen: (Error:{fail}) Load failed for autotrader '{p.Character.Name}' (CID={p.CharId}/AID={p.AccountId})");
            return fail;
        });

    /// <summary>
    /// do_init_buyingstore_autotrade: the stored autotrade buying stores come back (call before the map port opens), like
    /// RestoreAutotradersAsync; each opens again by buyingstore_reopen. Returns how many characters were loaded.
    /// </summary>
    public async Task<int> RestoreBuyingAutotradersAsync(IReadOnlyList<AutotradeBuyingStore> stores, IAccountStore accounts, IAutotradeStore tables)
    {
        BuyingStore.IdsAfter(stores.Select(s => s.Id).DefaultIfEmpty().Max());
        var loaded = 0;
        var items = 0;
        foreach (var store in stores)
        {
            try
            {
                var ok = await RestoreAsync(store.AccountId, store.CharId, p => Autotrade.MarkLoading(p, world.Data.Battle, null, store), accounts, (map, p) =>
                {
                    var fail = Autotrade.ReopenBuying(world, map, p, Autotrade.WithOverrides(store, world.Data.Battle));
                    if (fail == 0)
                        Console.WriteLine($"map: Buyingstore loaded for '{p.Character.Name}' with '{store.Items.Count}' items at {map.Name} ({p.X},{p.Y})");
                    else
                        Console.Error.WriteLine($"buyingstore_reopen: (Error:{fail}) Load failed for autotrader '{p.Character.Name}' (CID={p.CharId}/AID={p.AccountId})");
                    return fail;
                });
                if (!ok)
                {
                    await tables.RemoveBuyingStoreAsync(store.Id);
                    continue;
                }
                loaded++;
                items += store.Items.Count;
            }
            catch (Exception ex) { Console.Error.WriteLine($"buyingstore_reopen: load failed for autotrader CID={store.CharId}/AID={store.AccountId}: {ex.Message}"); }
        }
        if (stores.Count > 0) Console.WriteLine($"map: Done loading '{loaded}' buyingstore autotraders with '{items}' items.");
        return loaded;
    }

    /// <summary>
    /// The character of a stored shop enters without a client; after feature.autotrade_open_delay reopen opens the shop
    /// (pc_autotrade_timer: vending_reopen / buyingstore_reopen). A failure (non-zero) lets the character leave (map_quit).
    /// False: the character cannot be loaded (deleted, on no map, its account already online).
    /// </summary>
    private async Task<bool> RestoreAsync(int accountId, int charId, Action<Player> markLoading, IAccountStore accounts, Func<MapInstance, Player, int> reopen)
    {
        if (world.OnlineByAccount(accountId) is not null) return false;
        if (await accounts.GetAsync(accountId) is not { } account) return false;
        var ch = await chars.GetAsync(charId);
        if (ch is null || ch.AccountId != accountId) return false;
        // chmapif_parse_reqauth of an autotrader (chrif_authreq with autotrade): char_set_char_online writes last_login
        // (char_mapif.cpp:1033-1048, char.cpp:121-124)
        await chars.SetLastLoginAsync(ch.CharId);
        var map = world.Map(ch.LastMap);
        if (map is null || !map.Cells.Walkable(ch.LastX, ch.LastY)) return false;
        var client = new AutotradeClient(this);
        var p = new Player(client, accountId, account.GroupId, ch) { PendingMap = map };
        Core.World.EnterSequence.KeepHideOnlyWithTheCommand(p, world.Data); // pc_authok (pc.cpp:2180-2182)
        markLoading(p); // pc_setnewpc: state.autotrade = 1|2 or 1|4, at_monsterignore
        await players.LoadAsync(p);
        var (cartType, cartItems) = world.Market.LoadCart(ch.CharId);
        Cart.Load(p, world.Data, cartType, cartItems);
        if (!world.TryAddOnline(p)) return false;
        client.Player = p;
        await world.Social.LoginAsync(p); // pc_authok: friend list, party_member_joined
        await world.Guilds.MemberJoinedAsync(p);
        EnterSequence.InventoryReceived(p, world.Data); // status_calc_pc(SCO_FIRST|SCO_FORCE)
        var delay = world.Data.Battle.Get("feature.autotrade_open_delay", 5000);
        map.Actor.Post(() =>
        {
            // clif_parse_LoadEndAck(sd->fd = 0): the parts that are not answers to a client
            EnterSequence.LoadEnd(p, world.Data, connectNew: true, spawn: () => map.Add(p, spawned: true));
            Cart.OnLoadEnd(p, world.Data);
            Core.Status.ScData.ApplyLoaded(map, p);
            p.ConnectNew = false; // the end of clif_parse_LoadEndAck (clif.cpp:11181)
            // pc_autotrade_timer
            map.Actor.AddTimer(map.Now + delay, _ =>
            {
                if (p.Map != map) return;
                if (reopen(map, p) == 0)
                {
                    SaveInBackground(p, map); // Immediate save
                    return;
                }
                Autotrade.Quit(p);
            });
        });
        return true;
    }
}
