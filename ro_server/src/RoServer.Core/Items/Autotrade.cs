// @autotrade: a shop that stays open after its owner logs off, and comes back when the server starts again.
// Ported from rathena src/map/atcommand.cpp:6822-6864 (ACMD_FUNC(autotrade)), src/map/pc.cpp:14851-14869
// (pc_autotrade_timer), src/map/vending.cpp:58-73 (vending_closevending), 277-282 (an autotrader with nothing left
// quits), 298-420 (vending_openvending: the vendings / vending_items rows), 519-590 (vending_reopen), 595-690
// (do_init_vending_autotrade), 738-746 (vending_update), src/map/status.cpp:13780-13788 (SC_AUTOTRADE runs out) and
// src/map/clif.cpp:25684-25688 (the connection of an autotrader closes, the character stays) (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - The vendings / vending_items rows are written with the owner's save (Host Persistence/AutotradeStore.cs, called
//   by PlayerStore and so by every purchase's Market.Run transaction), not by separate queries in vending_openvending,
//   vending_purchasereq, vending_update and vending_closevending. A save without an open shop deletes the rows, which
//   is what vending_closevending does.
// - rathena's map server finalize runs map_quit for everyone, which closes the shops and deletes the rows, so its
//   autotraders only come back after a crash. Here a clean stop saves the autotraders with their shops (GameServer
//   SaveAllAsync) and they come back on the next start, which is what this feature is for.
// - do_init_vending_autotrade empties the tables as soon as it has read them, so a crash before
//   feature.autotrade_open_delay is over loses every shop. Here the rows of a shop stay until it is open again or
//   cannot open (Capture gives the stored shop until then), and the ids of new shops start after the stored ones, not
//   at 1 again (Vending.IdsAfter), so that no new shop takes the place of a stored one (code review R9-3).
// - cartinventory_id is the cart item's database row id (rathena's cart_inventory id).
// Buying stores: src/map/buyingstore.cpp:116-240 (buyingstore_create: the buyingstores / buyingstore_items rows),
// 446-450 (buyingstore_trade: the limit), 596-655 (buyingstore_reopen), 660-760 (do_init_buyingstore_autotrade), with
// the same differences.
// The stored sit value sits the character down again (vending.cpp:565-569, buyingstore.cpp:630-634, Units/Sitting.cs).
// Left out: channel_pcquit (no channels), npc_event_dequeue and
// pc_cleareventtimer (a character without a client has no queued events here).
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>One row of vending_items: the place in the list, the cart item's row id, how many and the price.</summary>
public sealed record AutotradeItem(int Index, long CartDbId, int Amount, int Price);

/// <summary>One row of vendings with its items (rathena s_autotrader).</summary>
public sealed record AutotradeShop(int Id, int AccountId, int CharId, string Sex, string Map, int X, int Y, byte[] Title,
    int BodyDirection, int HeadDirection, int Sit, int Autotrade, IReadOnlyList<AutotradeItem> Items);

/// <summary>One row of buyingstore_items: the place in the list, the wanted item, how many and the price.</summary>
public sealed record AutotradeBuyingItem(int Index, int ItemId, int Amount, int Price);

/// <summary>One row of buyingstores with its items (rathena s_autotrader of buyingstore_autotrader_db).</summary>
public sealed record AutotradeBuyingStore(int Id, int AccountId, int CharId, string Sex, string Map, int X, int Y, byte[] Title, int Limit,
    int BodyDirection, int HeadDirection, int Sit, int Autotrade, IReadOnlyList<AutotradeBuyingItem> Items);

/// <summary>sd->state.autotrade: 1 @autotrade, 2 reopen the vending shop once loaded, 4 reopen the buying store.</summary>
public sealed class AutotradeState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, AutotradeState> States = new();

    public static AutotradeState Of(Player p) => States.GetValue(p, _ => new AutotradeState());

    private volatile int _flags;
    public int Flags { get => _flags; set => _flags = value; }
    /// <summary>The sit value of the vendings row (the character is sat down again when the shop reopens).</summary>
    public int Sit { get; set; }
    /// <summary>The stored shop or buying store that opens again: what a save writes while Flags has 2 or 4.</summary>
    public AutotradeShop? StoredShop { get; set; }
    public AutotradeBuyingStore? StoredBuyingStore { get; set; }
}

public static class Autotrade
{
    public const int On = 1, ReopenVending = 2, ReopenBuyingStore = 4;

    /// <summary>The character is autotrading (sd->state.autotrade != 0).</summary>
    public static bool IsOn(Player p) => (AutotradeState.Of(p).Flags & On) != 0;

    /// <summary>
    /// ACMD_FUNC(autotrade): returns 0, or the map_msg id of the refusal (1179 not on this map, 1180 dead, 549 no shop).
    /// On success the client is told (clif_authfail_fd 15) and its connection closed; the character stays
    /// (MapServer keeps it with a client that sends nowhere and saves it: chrif_save CSAVE_AUTOTRADE).
    /// at_logout_event (NPCE_LOGOUT) is the caller's (the Game API facade publishes PlayerLogout).
    /// </summary>
    public static int Start(MapInstance map, Player p, int timeoutMinutes)
    {
        var data = map.Data!;
        var flag = map.World?.MapFlags.Get(map.Name, MapFlags.Autotrade) ?? 0;
        if (flag != data.Battle.Get("at_mapflag", 0)) return 1179; // Autotrade is not allowed on this map.
        if (p.IsDead) return 1180; // You cannot autotrade when dead.
        if (!VendingState.Of(p).Open && !BuyingStoreState.Of(p).Open) return 549; // You should have a shop open to use @autotrade.
        AutotradeState.Of(p).Flags = On;
        if (data.Battle.Get("at_monsterignore", 0) != 0) ScriptUnits.SetBlock(p, ScriptUnits.PcBlockImmune, true);
        // vending_update / buyingstore_update: the row is written by the save the closing connection makes
        var limit = data.Battle.Get("at_timeout", 0);
        if (limit != 0)
            StatusChange.Start(map, null, p, Sc.Autotrade, 10000, 0, (long)(timeoutMinutes > 0 ? Math.Min(timeoutMinutes, limit) : limit) * 60000);
        p.Send(new ScNotifyBan { ErrorCode = 15 }); // clif_authfail_fd(sd->fd, 15)
        p.Client.Disconnect();
        return 0;
    }

    /// <summary>The autotrade ends and the character leaves (state.autotrade = 0; map_quit). Safe on any actor.</summary>
    public static void Quit(Player p)
    {
        AutotradeState.Of(p).Flags = 0;
        p.Client.Disconnect();
    }

    /// <summary>status_change_end SC_AUTOTRADE by its timer: the shop closes and the character leaves.</summary>
    public static void TimedOut(Player p)
    {
        if (!IsOn(p)) return;
        Vending.Close(p); // Vending is not automatically closed for autovenders
        BuyingStore.Close(p); // map_quit: buyingstore_close (map.cpp:2228; the rows go with the save that follows)
        Quit(p);
    }

    /// <summary>vending_purchasereq: an autotrader with nothing left closes the shop and leaves.</summary>
    public static void AfterSale(Player vsd)
    {
        if (!IsOn(vsd) || VendingState.Of(vsd).Entries.Count != 0) return;
        Vending.Close(vsd);
        Quit(vsd);
    }

    /// <summary>
    /// The vendings row of an open shop as vending_openvending / vending_update write it, or null when no shop is open
    /// (vending_closevending deletes the rows). Call where the player's state is read (its map queue). Sold out
    /// entries and cart items without a row yet are not written. A stored shop that is not open again yet is as it was.
    /// </summary>
    public static AutotradeShop? Capture(Player p, MapInstance? map)
    {
        var st = VendingState.Of(p);
        if (!st.Open) return AutotradeState.Of(p) is var at && (at.Flags & ReopenVending) != 0 ? at.StoredShop : null;
        var cart = CartState.Of(p);
        var items = new List<AutotradeItem>();
        foreach (var e in st.Entries)
        {
            if (e.Amount <= 0 || cart.Items.FirstOrDefault(i => i.Index == e.CartIndex) is not { DbId: > 0 } it) continue;
            items.Add(new AutotradeItem(items.Count, it.DbId, e.Amount, e.Price));
        }
        var name = (map ?? p.Map ?? p.PendingMap)?.Name ?? p.Character.LastMap;
        return new AutotradeShop(st.VenderId, p.AccountId, p.CharId, p.Character.Sex == "F" ? "F" : "M", name, p.X, p.Y, st.Title,
            (int)p.Dir, p.HeadDir, Sitting.IsSitting(p) ? 1 : 0, IsOn(p) ? 1 : 0, items);
    }

    /// <summary>
    /// The buyingstores row of an open buying store as buyingstore_create / buyingstore_trade write it, or null when none
    /// is open (buyingstore_close deletes the rows). Call on the player's map queue. A stored one that is not open again
    /// yet is as it was.
    /// </summary>
    public static AutotradeBuyingStore? CaptureBuyingStore(Player p, MapInstance? map)
    {
        var st = BuyingStoreState.Of(p);
        if (!st.Open) return AutotradeState.Of(p) is var at && (at.Flags & ReopenBuyingStore) != 0 ? at.StoredBuyingStore : null;
        var items = st.Items.Select((it, i) => new AutotradeBuyingItem(i, it.ItemId, it.Amount, it.Price)).ToList();
        var name = (map ?? p.Map ?? p.PendingMap)?.Name ?? p.Character.LastMap;
        return new AutotradeBuyingStore(st.BuyerId, p.AccountId, p.CharId, p.Character.Sex == "F" ? "F" : "M", name, p.X, p.Y, st.Title,
            st.ZenyLimit, (int)p.Dir, p.HeadDir, Sitting.IsSitting(p) ? 1 : 0, IsOn(p) ? 1 : 0, items);
    }

    /// <summary>do_init_buyingstore_autotrade: the feature.autotrade_* overrides (-1 keeps the stored value).</summary>
    public static AutotradeBuyingStore WithOverrides(AutotradeBuyingStore store, Data.BattleConfig battle)
    {
        var o = WithOverrides(new AutotradeShop(0, 0, 0, "M", "", 0, 0, [], store.BodyDirection, store.HeadDirection, store.Sit, 1, []), battle);
        return store with { BodyDirection = o.BodyDirection, HeadDirection = o.HeadDirection, Sit = o.Sit };
    }

    /// <summary>
    /// buyingstore_reopen on the player's map queue once it is on the map: buyingstore_setup and buyingstore_create
    /// from the stored rows. Returns the failing code (0 opened); on anything else the caller lets the character leave.
    /// </summary>
    public static int ReopenBuying(GameWorld world, MapInstance map, Player p, AutotradeBuyingStore store)
    {
        if (store.Items.Count == 0) return -1;
        var st = AutotradeState.Of(p);
        st.Flags = On; // sd->state.autotrade = 1
        st.Sit = store.Sit;
        int fail;
        // Open the buyingstore again
        if ((fail = BuyingStore.Setup(world, p, store.Items.Count)) != 0) return fail;
        if ((fail = BuyingStore.Create(world, p, store.Limit, true, store.Title, [.. store.Items.Select(i => (i.ItemId, i.Amount, i.Price))])) != 0) return fail;
        // Make buyer look perfect
        p.SetDirection((Dir)(store.BodyDirection & 7), store.HeadDirection);
        map.SendArea(p.X, p.Y, new ZcChangeDirection { SrcId = (uint)p.Id, HeadDir = (ushort)p.HeadDir, Dir = (byte)p.Dir }, p); // AREA_WOS
        if (st.Sit != 0)
        {
            Sitting.SetSit(map, p);
            Sitting.SkillSit(map, p, true);
            Sitting.NotifySit(map, p);
        }
        return 0;
    }

    /// <summary>
    /// do_init_vending_autotrade: the feature.autotrade_* overrides for a stored shop (direction, head direction, sit;
    /// -1 keeps the stored value).
    /// </summary>
    public static AutotradeShop WithOverrides(AutotradeShop shop, Data.BattleConfig battle)
    {
        var dir = battle.Get("feature.autotrade_direction", 4);
        var head = battle.Get("feature.autotrade_head_direction", 0);
        var sit = battle.Get("feature.autotrade_sit", 1);
        return shop with
        {
            BodyDirection = dir >= 0 ? dir : shop.BodyDirection,
            HeadDirection = head >= 0 ? head : shop.HeadDirection,
            Sit = sit >= 0 ? sit : shop.Sit,
        };
    }

    /// <summary>
    /// pc_setnewpc for an autotrader (state.autotrade = 1|2 for its stored shop, 1|4 for its stored buying store) and the
    /// at_monsterignore block.
    /// </summary>
    public static void MarkLoading(Player p, Data.BattleConfig battle, AutotradeShop? shop, AutotradeBuyingStore? store)
    {
        var st = AutotradeState.Of(p);
        (st.StoredShop, st.StoredBuyingStore) = (shop, store);
        st.Flags = On | (shop is not null ? ReopenVending : 0) | (store is not null ? ReopenBuyingStore : 0);
        ScriptUnits.SetBlock(p, ScriptUnits.PcBlockImmune, battle.Get("at_monsterignore", 0) != 0);
    }

    /// <summary>
    /// pc_autotrade_timer + vending_reopen, on the player's map queue once it is on the map: the shop opens again from the
    /// stored rows (items found by their cart row; non-stackable items one each). Returns vending_openvending's code
    /// (0 opened); on anything else the caller lets the character leave (map_quit).
    /// </summary>
    public static int Reopen(GameWorld world, MapInstance map, Player p, AutotradeShop shop)
    {
        var data = world.Data;
        var cart = CartState.Of(p);
        var list = new List<(int Index, int Amount, int Price)>();
        foreach (var e in shop.Items)
        {
            // Find item position in cart
            if (cart.Items.FirstOrDefault(i => i.DbId == e.CartDbId) is not { } it) continue;
            var stackable = data.Items.Get(it.NameId) is { } d && InventoryOps.IsStackable(d);
            list.Add((it.Index + 2, stackable ? e.Amount : 1, e.Price));
        }
        var st = AutotradeState.Of(p);
        st.Flags = On; // sd.state.autotrade = 1
        st.Sit = shop.Sit;
        VendingState.Of(p).Prevend = 1; // Set him into a hacked prevend state
        var fail = Vending.OpenShop(world, p, shop.Title, list);
        if (fail != 0) return fail;
        // Make vendor look perfect
        p.SetDirection((Dir)(shop.BodyDirection & 7), shop.HeadDirection);
        map.SendArea(p.X, p.Y, new ZcChangeDirection { SrcId = (uint)p.Id, HeadDir = (ushort)p.HeadDir, Dir = (byte)p.Dir }, p); // AREA_WOS
        if (st.Sit != 0)
        {
            Sitting.SetSit(map, p);
            Sitting.SkillSit(map, p, true);
            Sitting.NotifySit(map, p);
        }
        return 0;
    }
}
