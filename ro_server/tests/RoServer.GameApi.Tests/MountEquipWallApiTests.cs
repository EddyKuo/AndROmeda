// Batch 6 continuation: the mount setters (pc_setoption), getequiprefinecost, nude, delequip, the invisible walls,
// openauction, classchange and the rental timer. Expected values come from rathena src/map/pc.cpp, script.cpp and
// map.cpp (commit 1c33058) and db/re/refine.yml.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class MountEquipWallApiTests
{
    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }
    private static void ClearSent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) c.Sent.Clear(); }

    private static T On<T>(Player p, Func<T> job) => p.Map!.Actor.Ask(job).GetAwaiter().GetResult();

    [Fact]
    public void SetMountFollowsPcSetoption()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Mount1");
        var ctx = TestWorld.Npc(p);
        // setfalcon without HT_FALCON: nothing
        Assert.True(w.Api.Unit.SetMount(ctx, Mount.Falcon, true, 0).Ok);
        Assert.Equal(0, p.Character.Option & 0x10);
        p.Skills[127] = 1; // HT_FALCON
        ClearSent(p);
        w.Api.Unit.SetMount(ctx, Mount.Falcon, true, 0);
        Assert.Equal(0x10, p.Character.Option & 0x10);
        var sent = Sent(p);
        Assert.Contains(sent.OfType<ZcStateChange>(), s => (s.EffectState & 0x10) != 0); // clif_changeoption
        Assert.Contains(sent.OfType<ZcMsgStateChange3>(), s => s.Index == 28 && s.State == 1); // EFST_FALCON on
        w.Api.Unit.SetMount(ctx, Mount.Falcon, false, 0);
        Assert.Equal(0, p.Character.Option & 0x10);
        Assert.Contains(Sent(p).OfType<ZcMsgStateChange>(), s => s.Index == 28 && s.State == 0);

        // setriding with KN_RIDING: EFST_RIDING
        p.Skills[63] = 1;
        w.Api.Unit.SetMount(ctx, Mount.Riding, true, 0);
        Assert.Equal(0x20, p.Character.Option & 0x20);
        Assert.Contains(Sent(p).OfType<ZcMsgStateChange3>(), s => s.Index == 27);
        w.Api.Unit.SetMount(ctx, Mount.Riding, false, 0);
        Assert.Equal(0, p.Character.Option & 0x20);

        // setmadogear: a Novice gets nothing even with NC_MADOLICENCE; a Mechanic gets OPTION_MADOGEAR and SC_MADOGEAR
        p.Skills[2255] = 1;
        w.Api.Unit.SetMount(ctx, Mount.Madogear, true, 0);
        Assert.Equal(0, p.Character.Option & 0x400000);
        p.Character.Class = 4058; // JOB_MECHANIC
        w.Api.Unit.SetMount(ctx, Mount.Madogear, true, 2);
        Assert.Equal(0x400000, p.Character.Option & 0x400000);
        var mado = w.World.Data.StatusChanges.IdOf("SC_MADOGEAR");
        Assert.True(On(p, () => p.Sc.Has(mado)));
        w.Api.Unit.SetMount(ctx, Mount.Madogear, false, 0);
        Assert.Equal(0, p.Character.Option & 0x400000);
        Assert.False(On(p, () => p.Sc.Has(mado)));

        // setdragon: 0 for a non-Rune Knight; a Rune Knight with RK_DRAGONTRAINING mounts (color 3: OPTION_DRAGON3), then releases
        Assert.False(w.Api.Unit.SetMount(ctx, Mount.Dragon, true, 0).Value);
        p.Character.Class = 4054; // JOB_RUNE_KNIGHT
        p.Skills[2007] = 1;
        Assert.True(w.Api.Unit.SetMount(ctx, Mount.Dragon, true, 3).Value);
        Assert.Equal(0x01000000, p.Character.Option & 0x07880000);
        Assert.True(w.Api.Unit.SetMount(ctx, Mount.Dragon, true, 3).Value);
        Assert.Equal(0, p.Character.Option & 0x07880000);
        Assert.True(w.Api.Unit.SetMount(ctx, Mount.Dragon, true, 9).Value); // unknown color: green
        Assert.Equal(0x00080000, p.Character.Option & 0x07880000);
    }

    private static InventoryItem Wear(Player p, int nameId, EquipPos pos)
    {
        var it = p.Inventory.Last(i => i.NameId == nameId && i.Equip == 0);
        it.Equip = (uint)pos;
        return it;
    }

    [Fact]
    public void RefineCostNudeAndDelequip()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Equip1");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(1201, 1)).Ok); // Knife: weapon level 1
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(2301, 1)).Ok); // Cotton Shirt
        Wear(p, 1201, EquipPos.HandR);
        Wear(p, 2301, EquipPos.Armor);
        // refine.yml Weapon level 1, refine 0 -> 1: Normal Phracon (1010) for 50 zeny, HD 20000 zeny
        Assert.Equal(1010, w.Api.Unit.EquipRefineCost(ctx, EquipSlots.HandR, 0, 0).Value);
        Assert.Equal(50, w.Api.Unit.EquipRefineCost(ctx, EquipSlots.HandR, 0, 1).Value);
        Assert.Equal(20000, w.Api.Unit.EquipRefineCost(ctx, EquipSlots.HandR, 1, 1).Value);
        Assert.Equal(-1, w.Api.Unit.EquipRefineCost(ctx, EquipSlots.HandR, 3, 0).Value); // REFINE_COST_MAX
        Assert.Equal(-1, w.Api.Unit.EquipRefineCost(ctx, EquipSlots.HeadTop, 0, 0).Value); // nothing worn
        Assert.Equal(-1, w.Api.Unit.EquipRefineCost(ctx, 99, 0, 0).Value); // !equip_index_check
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.EquipRefineCost(ctx, EquipSlots.HandR, 0, 2).Code);

        // delequip: taken off and deleted (ZC_DELETE_ITEM_FROM_BODY deleteType 2); an empty slot is NotFound
        var shirt = p.Inventory.Single(i => i.NameId == 2301);
        Assert.True(w.Api.Unit.DeleteEquip(ctx, EquipSlots.Armor).Value);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == 2301 && i.Amount > 0);
        Assert.Contains(Sent(p).OfType<ZcDeleteItemFromBody>(), d => d.Index == shirt.Index + 2 && d.DeleteType == 2);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.DeleteEquip(ctx, EquipSlots.Armor).Code);

        // nude: everything worn comes off
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(2301, 1)).Ok);
        Wear(p, 2301, EquipPos.Armor);
        ClearSent(p);
        Assert.True(w.Api.Unit.Nude(ctx).Ok);
        Assert.All(p.Inventory, i => Assert.Equal(0u, i.Equip));
        Assert.Equal(2, Sent(p).OfType<ZcReqTakeoffEquipAck>().Count(a => a.Flag == 0)); // the knife and the shirt
    }

    [Fact]
    public void WallsFollowMapIwall()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Wall1");
        var gm = new CallContext(Caller.System);
        var map = w.World.Map("prontera")!;
        // map_iwall_nextxy: dir 6 (east) goes right, dir 0 (north) keeps x and goes up
        Assert.Equal((12, 5), Walls.NextXy(10, 5, 6, 2));
        Assert.Equal((10, 7), Walls.NextXy(10, 5, 0, 2));
        Assert.Equal((8, 3), Walls.NextXy(10, 5, 3, 2)); // south-west: x-pos, y-pos
        ClearSent(p);
        Assert.True(w.Api.Unit.SetWall(gm, "prontera", 150, 185, 3, 6, false, "W1").Ok);
        Assert.True(w.Api.Unit.WallExists(gm, "W1").Value);
        Assert.False(On(p, () => map.Cells.Walkable(150, 185) || map.Cells.Walkable(152, 185)));
        Assert.True(On(p, () => map.Cells.Walkable(153, 185)));
        var cells = Sent(p).OfType<ZcUpdateMapinfo>().ToList();
        Assert.Equal(3, cells.Count);
        Assert.All(cells, c => Assert.Equal(1, c.Type)); // not walkable, not shootable: gat 1
        // the name is taken: nothing changes
        Assert.True(w.Api.Unit.SetWall(gm, "prontera", 150, 186, 3, 6, true, "W1").Ok);
        Assert.True(On(p, () => map.Cells.Walkable(150, 186)));
        Assert.True(w.Api.Unit.RemoveWall(gm, "W1").Ok);
        Assert.True(On(p, () => map.Cells.Walkable(150, 185) && map.Cells.Shootable(151, 185)));
        Assert.False(w.Api.Unit.WallExists(gm, "W1").Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.RemoveWall(gm, "W1").Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.SetWall(gm, "no_such_map", 1, 1, 1, 0, false, "W2").Code);
    }

    [Fact]
    public void OpenauctionAndClasschange()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Auction1");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.OpenAuction(ctx).Ok);
        var msg = Sent(p).OfType<ZcNpcChat>().Single();
        Assert.Equal(0x0000FFu, msg.Color); // COLOR_RED 0xFF0000 as BGR
        Assert.Equal(w.World.Data.Msg(517), System.Text.Encoding.Latin1.GetString(msg.Message));

        var nd = w.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "prontera", X = 155, Y = 190, Name = "Look"u8.ToArray(),
            ExName = "Look#" + Guid.NewGuid().ToString("N")[..6], Class = 100,
        });
        On(p, () => 0); // AddNpc posts the placement to the map
        ClearSent(p);
        var npcCtx = new CallContext(Caller.Npc(nd.Id), p.CharId);
        Assert.True(w.Api.Npc.ClassChange(npcCtx, 0, 1002, false).Ok);
        Assert.Contains(Sent(p).OfType<ZcNpcspriteChange>(), s => s.Gid == (uint)nd.Id && s.ClassId == 1002);
        ClearSent(p);
        Assert.True(w.Api.Npc.ClassChange(npcCtx, nd.Id, 4001, true).Ok); // a player job: nothing is sent
        Assert.Empty(Sent(p).OfType<ZcNpcspriteChange>());
        Assert.Equal(ResultCode.NotFound, w.Api.Npc.ClassChange(npcCtx, 99_999_999, 1002, false).Code);
    }

    [Fact]
    public void RentalsAreAnnouncedAndExpire()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Rent1");
        var ctx = TestWorld.Npc(p);
        ClearSent(p);
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(1201, 1, null, 0, 600)).Ok);
        var counter = Sent(p).OfType<ZcCashTimeCounter>().Single(); // clif_rental_time from pc_additem
        Assert.Equal((1201u, true), (counter.ItemId, counter.Seconds is > 590 and <= 600));
        var rental = p.Inventory.Single(i => i.NameId == 1201);
        // pc_inventory_rentals once it is due: clif_rental_expired and the item is gone
        rental.ExpireTime = DateTime.UtcNow.AddSeconds(-1);
        ClearSent(p);
        On(p, () => { Rentals.Check(p, p.Map!); return 0; });
        Assert.Contains(Sent(p).OfType<ZcCashItemDelete>(), d => d.ItemId == 1201 && d.Index == rental.Index + 2);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == 1201 && i.Amount > 0);
    }

    [Fact]
    public void JobnameRoclassReadbookQuestUiStopwalkAndGetexp2()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Misc1");
        var ctx = TestWorld.Npc(p);
        var data = w.World.Data;
        // job_name: msg 625 - JOB_RUNE_KNIGHT + class_; anything unknown is 655
        Assert.Equal("Rune Knight", w.Api.Unit.JobName(ctx, 4054).Value!.ToString());
        Assert.Equal(data.Msg(655), w.Api.Unit.JobName(ctx, 99999).Value!.ToString());
        // pc_mapid2jobid: MAPID_BARDDANCER is JOB_BARD (19) for sex 1, JOB_DANCER (20) for sex 0; -1 for no class
        var bardDancer = data.Jobs.MapIdOf("BARDDANCER")!.Value;
        Assert.Equal(19, w.Api.Unit.JobOfMapId(ctx, bardDancer, 1).Value);
        Assert.Equal(20, w.Api.Unit.JobOfMapId(ctx, bardDancer, 0).Value);
        Assert.Equal(p.Character.Sex == "F" ? 20 : 19, w.Api.Unit.JobOfMapId(ctx, bardDancer, -1).Value);
        Assert.Equal(-1, w.Api.Unit.JobOfMapId(ctx, 0x7fff0000, 1).Value);

        ClearSent(p);
        Assert.True(w.Api.Unit.ReadBook(ctx, 7, 2).Ok);
        Assert.Contains(Sent(p).OfType<ZcReadBook>(), b => (b.BookId, b.Page) == (7u, 2u));
        Assert.True(w.Api.Unit.OpenQuestUi(ctx, 0).Value);
        Assert.False(w.Api.Unit.OpenQuestUi(ctx, 1234567).Value); // not in the log: warned, the window still opens
        Assert.Equal(2, Sent(p).OfType<ZcUiOpen>().Count(u => u.UiType == 6)); // OUT_UI_QUEST

        // unitstopwalk: a standing player is "not walking" unless USW_FORCE_STOP
        Assert.False(w.Api.Unit.StopWalk(ctx, 0, 0).Value);
        Assert.True(w.Api.Unit.StopWalk(ctx, 0, 8).Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.StopWalk(ctx, 99_999_999, 0).Code);

        // getexp2: gains without quest_exp_rate, losses through pc_lostexp (never below 0)
        p.Character.Hp = 10; // pc_gainexp skips the dead
        p.Character.BaseExp = 1;
        p.Character.JobExp = 5;
        Assert.True(w.Api.Unit.ChangeExp(ctx, 3, -2).Ok);
        Assert.Equal((4L, 3L), (p.Character.BaseExp, p.Character.JobExp));
        Assert.True(w.Api.Unit.ChangeExp(ctx, -100, 0).Ok);
        Assert.Equal(0L, p.Character.BaseExp);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.ChangeExp(ctx, 0, 0).Code);
    }

    [Fact]
    public void ItemGroupCheckcellAndBaseExpRatio()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Misc2");
        var ctx = TestWorld.Npc(p);
        var data = w.World.Data;
        // getgroupitem: IG_BLUEBOX gives one random item; an unknown group is NotFound
        var before = p.Inventory.Count;
        Assert.True(w.Api.Unit.GiveItemGroup(ctx, data.ItemGroups.Names["IG_BLUEBOX"], true).Ok);
        Assert.True(p.Inventory.Count > before);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.GiveItemGroup(ctx, 987654, false).Code);

        // checkcell: a wall set by setcell, the edge row counts as CELL_CHKNOPASS, an unknown map is 0
        var gm = new CallContext(Caller.System);
        Assert.Equal(1, w.Api.Unit.GetCell(gm, "prontera", 156, 191, 4).Value); // CELL_CHKPASS
        Assert.Equal(0, w.Api.Unit.GetCell(gm, "prontera", 156, 191, 1).Value); // CELL_CHKWALL
        Assert.Equal(0, w.Api.Unit.GetCell(gm, "prontera", 156, 191, 0).Value); // CELL_GETTYPE: gat 0
        Assert.True(w.Api.Unit.SetWall(gm, "prontera", 156, 191, 1, 0, true, "CC").Ok);
        Assert.Equal((5, 1, 0), (w.Api.Unit.GetCell(gm, "prontera", 156, 191, 0).Value, w.Api.Unit.GetCell(gm, "prontera", 156, 191, 3).Value,
            w.Api.Unit.GetCell(gm, "prontera", 156, 191, 1).Value)); // shootable, not walkable: a cliff (gat 5)
        Assert.Equal(1, w.Api.Unit.GetCell(gm, "prontera", -1, 5, 6).Value);
        Assert.Equal(0, w.Api.Unit.GetCell(gm, "prontera", -1, 5, 4).Value);
        Assert.Equal(0, w.Api.Unit.GetCell(gm, "no_such_map", 1, 1, 6).Value);

        // getbaseexp_ratio: percent of job_db base_exp[level - 1]
        var need = data.Jobs.Get(p.Character.Class)!.BaseExp[9];
        Assert.Equal((long)(need * 50 / 100.0), w.Api.Unit.BaseExpRatio(ctx, 50, 10).Value);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.BaseExpRatio(ctx, 101, 0).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.BaseExpRatio(ctx, 50, 9999).Code);
    }
}
