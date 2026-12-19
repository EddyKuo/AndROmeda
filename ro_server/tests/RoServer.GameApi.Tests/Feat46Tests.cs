// feat46: the windows pc_cant_act2 was missing (opt1, refine, stylist, inventory expansion) and the inventory expansion
// window itself. Expected values follow rathena (commit 1c33058), GPL-3.0: pc.hpp:1156-1168 (pc_cant_act2 / pc_cant_act),
// clif.cpp:23017-23194 (clif_inventory_expansion_*), itemdb.hpp:113-115, pc.cpp:6955-6957 (pc_setpos).
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed partial class Feat46Tests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private Task<T> Run<T>(Player p, Func<Core.World.MapInstance, T> job)
    {
        var map = p.Map!;
        return map.Actor.Ask(() => job(map));
    }

    private Task Run(Player p, Action<Core.World.MapInstance> job) => Run(p, map => { job(map); return 0; });

    private static List<IPacket> Sent(Player p)
    {
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) return [.. sent];
    }

    private static void ClearSent(Player p)
    {
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) sent.Clear();
    }

    private void Give(Player p, int nameId, int amount = 1) =>
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(nameId, amount)).Ok);

    [Fact]
    public async Task CantAct2CoversOpt1AndTheRefineStylistAndExpansionWindows()
    {
        var p = _w.AddPlayer("CantAct46");
        Assert.False(await Run(p, _ => NpcClick.CantAct2(p)));

        // sd->sc.opt1 && sd->sc.opt1 != OPT1_BURNING
        await Run(p, map => Core.Status.StatusChange.Start(map, p, p, Core.Status.Sc.Freeze, 10000, 1, 10000, Core.Status.ScStart.NoAvoid | Core.Status.ScStart.NoRateDef));
        var opt1 = await Run(p, _ => p.Sc.Opt1);
        Assert.NotEqual(0, opt1);
        Assert.True(await Run(p, _ => NpcClick.CantAct2(p)));
        await Run(p, map => Core.Status.StatusChange.End(map, p, Core.Status.Sc.Freeze));
        Assert.False(await Run(p, _ => NpcClick.CantAct2(p)));

        RefineState.Of(p).UiOpen = true; // state.refineui_open
        Assert.True(await Run(p, _ => NpcClick.CantAct2(p)));
        RefineState.Of(p).UiOpen = false;

        await Run(p, _ => Stylist.Open(p)); // state.stylist_open
        Assert.True(await Run(p, _ => NpcClick.CantAct2(p)));
        await Run(p, _ => Stylist.Close(p));
        Assert.False(await Run(p, _ => NpcClick.CantAct2(p)));

        Give(p, InventoryExpansion.Item);
        await Run(p, map => InventoryExpansion.Request(map, p)); // state.inventory_expansion_confirmation
        Assert.Equal(InventoryExpansion.Item, InventoryExpansion.Confirmation(p));
        Assert.True(await Run(p, _ => NpcClick.CantAct2(p)));
        await Run(p, _ => InventoryExpansion.Reject(p));
        Assert.False(await Run(p, _ => NpcClick.CantAct2(p)));
    }

    [Fact]
    public async Task OpenStylistRefusesNpcClicksWithMsiBusy()
    {
        var p = _w.AddPlayer("Busy46");
        await Run(p, _ => Stylist.Open(p));
        ClearSent(p);
        await Run(p, map => NpcClick.Contact(map, p, 0));
        Assert.Contains(Sent(p), x => x is ZcMsg { MsgId: NpcClick.MsiBusy });
    }

    [Fact]
    public async Task InventoryExpansionAsksThenUsesTheFirstItemAndAddsTenSlots()
    {
        var p = _w.AddPlayer("Expand46");
        ClearSent(p);
        await Run(p, map => InventoryExpansion.Request(map, p));
        // no coupon: MISSING_ITEM with item id 0
        Assert.Contains(Sent(p), x => x is ZcAckOpenMsgboxExtendBodyitemSize { Result: InventoryExpansion.MissingItem, ItemId: 0 });

        Give(p, InventoryExpansion.Item);
        Give(p, InventoryExpansion.ItemDis);
        ClearSent(p);
        await Run(p, map => InventoryExpansion.Request(map, p));
        // the std::map order: ITEMID_INVENTORY_EX_DIS (25792) before ITEMID_INVENTORY_EX (25793)
        Assert.Contains(Sent(p), x => x is ZcAckOpenMsgboxExtendBodyitemSize { Result: InventoryExpansion.AskConfirmation, ItemId: (uint)InventoryExpansion.ItemDis });

        // a second request while asking: pc_cant_act -> BUSY, the confirmation stays
        ClearSent(p);
        await Run(p, map => InventoryExpansion.Request(map, p));
        Assert.Contains(Sent(p), x => x is ZcAckOpenMsgboxExtendBodyitemSize { Result: InventoryExpansion.Busy, ItemId: (uint)InventoryExpansion.ItemDis });

        ClearSent(p);
        await Run(p, map => InventoryExpansion.Confirm(map, p));
        Assert.Equal(110, p.Character.InventorySlots);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == InventoryExpansion.ItemDis);
        Assert.Equal(0, InventoryExpansion.Confirmation(p));
        var sent = Sent(p);
        var del = sent.FindIndex(x => x is ZcDeleteItemFromBody { Count: 1 });
        var ack = sent.FindIndex(x => x is ZcAckExtendBodyitemSize { Result: InventoryExpansion.Success });
        var info = sent.FindIndex(x => x is ZcExtendBodyitemSize { ExpansionSize: 10 });
        Assert.True(del >= 0 && del < ack && ack < info, string.Join(",", sent.Select(x => x.GetType().Name)));

        // the window is closed: another confirm does nothing
        ClearSent(p);
        await Run(p, map => InventoryExpansion.Confirm(map, p));
        Assert.Empty(Sent(p));
    }

    [Fact]
    public async Task InventoryExpansionStopsAtTheMaximum()
    {
        var p = _w.AddPlayer("ExpandMax46");
        Give(p, InventoryExpansion.Item);
        p.Character.InventorySlots = 195;
        ClearSent(p);
        await Run(p, map => InventoryExpansion.Request(map, p));
        // the item is there but 195 + 10 > MAX_INVENTORY: no confirmation was set, and rathena checks that before
        // found_over_limit (clif.cpp:23097-23106), so the answer is MISSING_ITEM
        Assert.Contains(Sent(p), x => x is ZcAckOpenMsgboxExtendBodyitemSize { Result: InventoryExpansion.MissingItem, ItemId: 0 });
        Assert.Equal(0, InventoryExpansion.Confirmation(p));

        p.Character.InventorySlots = 200;
        ClearSent(p);
        await Run(p, map => InventoryExpansion.Request(map, p));
        Assert.Contains(Sent(p), x => x is ZcAckOpenMsgboxExtendBodyitemSize { Result: InventoryExpansion.MaximumReached });
    }

    [Fact]
    public async Task AWarpClosesTheStylistAndTheExpansionWindow()
    {
        var p = _w.AddPlayer("ExpandWarp46");
        Give(p, InventoryExpansion.Item);
        await Run(p, map => InventoryExpansion.Request(map, p));
        await Run(p, _ => Stylist.Open(p));
        Assert.True((await _w.Api.Movement.Warp(TestWorld.Npc(p), new MapPosition("prontera", 150, 180))).Ok);
        Assert.Equal(0, InventoryExpansion.Confirmation(p)); // pc.cpp:6957
        Assert.False(Stylist.IsOpen(p)); // pc.cpp:6956
    }

    [Fact]
    public void LoginSendsTheExpandedSlots()
    {
        var p = _w.AddPlayer("ExpandLogin46");
        p.Character.InventorySlots = 130;
        Assert.Equal(30, InventoryExpansion.Info(p).ExpansionSize); // clif_inventory_expansion_info (pc.cpp:2238)
    }
}

public sealed partial class Feat46Tests
{
    // clif.cpp:12129-12132 / 12176-12179 (equip, unequip: pc_cant_act2 unless storage_flag or opt1) and 12051 (drop:
    // pc_cant_act2 || npc_id, then the fail ack clif_dropitem(sd, index, 0))
    [Fact]
    public async Task EquipAndDropRespectPcCantAct2()
    {
        var p = _w.AddPlayer("CantEquip46");
        p.Character.Hp = p.Character.MaxHp = 100;
        Give(p, 1201); // Knife
        Give(p, 501, 3); // Red Potion
        var knife = p.Inventory.First(i => i.NameId == 1201);
        var potion = p.Inventory.First(i => i.NameId == 501);
        await Run(p, _ => Stylist.Open(p));
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, knife.Index, 2));
        Assert.Equal(0u, knife.Equip); // stylist_open: dropped
        ClearSent(p);
        Assert.False(await Run(p, _ => FloorItems.Drop(p, _w.World.Data, potion.Index, 1)));
        Assert.Equal(3, potion.Amount);
        Assert.Contains(Sent(p), x => x is ZcItemThrowAck { Count: 0 });

        // with the storage open the equip goes through (storage_flag), the drop still does not
        StorageState.Of(p).Open = true;
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, knife.Index, 2));
        Assert.Equal(2u, knife.Equip);
        StorageState.Of(p).Open = false;
        await Run(p, _ => Stylist.Close(p));
        Assert.True(await Run(p, _ => FloorItems.Drop(p, _w.World.Data, potion.Index, 1)));
        Assert.Equal(2, potion.Amount);
    }

    [Fact]
    public async Task AnAttackRequestIsRefusedWhileAWindowIsOpen()
    {
        var p = _w.AddPlayer("CantAttack46");
        var target = _w.AddPlayer("Target46", x: 157);
        await Run(p, _ => Stylist.Open(p)); // pc_cant_act (clif.cpp:11720-11721)
        await Run(p, map => Core.Battle.Combat.ActionRequest(map, p, 7, target.Id));
        Assert.Equal(0, await Run(p, _ => p.Target)); // unit_attack never ran
    }
}
