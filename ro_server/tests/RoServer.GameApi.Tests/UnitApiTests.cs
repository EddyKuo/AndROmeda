// The Unit group of the Game API (Core/Api/UnitApiService*.cs) over a real world.
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.GameApi.Tests;

public sealed class UnitApiTests
{
    [Fact]
    public void PcBlockGroupLevelAndRental()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit1", group: 99);
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.SetPcBlock(ctx, ScriptUnits.PcBlockMove, true).Ok);
        Assert.Equal(ScriptUnits.PcBlockMove, w.Api.Unit.GetPcBlock(ctx).Value);
        Assert.Equal(w.World.Data.Groups.Level(99), w.Api.Unit.GroupLevel(ctx).Value);
        Assert.Equal(0, w.Api.Unit.CountRental(ctx, 501).Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.CountRental(ctx, 1).Code);
        Assert.Equal(ResultCode.NoSubject, w.Api.Unit.GetPcBlock(new CallContext(Caller.Npc(1))).Code);
    }

    [Fact]
    public void GainExpRejectsZeroAndNegative()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit2");
        p.Character.Hp = 10; // pc_gainexp skips the dead
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.GainExp(ctx, 0, 0).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.GainExp(ctx, -1, 1).Code);
        Assert.True(w.Api.Unit.GainExp(ctx, 3, 2).Ok);
        Assert.Equal((3L, 2L), (p.Character.BaseExp, p.Character.JobExp));
    }

    [Fact]
    public async Task TalkKillAndGetDataFindUnitsById()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit3");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.Talk(ctx, p.AccountId, new TextBytes("hi"u8.ToArray()), true).Ok);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.Talk(ctx, 123, new TextBytes("x"u8.ToArray()), false).Code);
        Assert.Equal(ResultCode.Unavailable, w.Api.Unit.GetData(ctx, p.AccountId).Code); // BL_PC: unknown object type
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.GetData(ctx, 123).Code);
        var map = w.World.Map("prontera")!;
        Assert.True(await map.Actor.Ask(() => ((FakeClient)p.Client).Sent.OfType<ZcNotifyPlayerchat>().Any()));
    }

    [Fact]
    public void SetCellOnALoadedMap()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit4");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.SetCell(ctx, "prontera", 150, 190, 151, 191, 0, false).Ok);
        Assert.False(w.World.Map("prontera")!.Cells.Walkable(150, 190));
        Assert.False(w.World.Cells("prontera")!.Walkable(150, 190)); // readers of the loaded map see the change
        using (var other = new TestWorld()) // each world's map has its own cell layer over the shared map cache
        {
            Assert.True(other.World.Map("prontera")!.Cells.Walkable(150, 190));
            Assert.True(Shared.Data.Maps["prontera"].Walkable(150, 190));
        }
        Assert.True(w.Api.Unit.SetCell(ctx, "prontera", 150, 190, 151, 191, 0, true).Ok);
        Assert.True(w.World.Map("prontera")!.Cells.Walkable(150, 190));
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.SetCell(ctx, "prontera", 1, 1, 1, 1, 42, true).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.SetCell(ctx, "nowhere", 1, 1, 1, 1, 0, true).Code);
    }

    [Fact]
    public async Task StatusStartEndAndClassStatuses()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit5");
        p.Character.Hp = 10;
        var ctx = TestWorld.Npc(p);
        var map = w.World.Map("prontera")!;
        var blessing = w.World.Data.StatusChanges.IdOf("BLESSING");
        Assert.True(w.Api.Unit.StartStatus(ctx, 0, blessing, 60000, 5, 0, 0, 0, 10000, 1).Value);
        Assert.True(await map.Actor.Ask(() => p.Sc.Has(blessing)));
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.StartStatus(ctx, 0, 99999, 1000, 1, 0, 0, 0, 10000, 1).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.StartStatus(ctx, 123, blessing, 1000, 1, 0, 0, 0, 10000, 1).Code);
        Assert.True(w.Api.Unit.EndStatus(ctx, p.AccountId, blessing).Ok);
        Assert.False(await map.Actor.Ask(() => p.Sc.Has(blessing)));
        Assert.True(w.Api.Unit.StartStatus(ctx, 0, blessing, 60000, 5, 0, 0, 0, 10000, 1).Value);
        Assert.True(w.Api.Unit.EndClassStatuses(ctx, 4).Ok); // Acolyte: AL_BLESSING's status ends
        Assert.False(await map.Actor.Ask(() => p.Sc.Has(blessing)));
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.EndClassStatuses(ctx, 99999).Code);
        Assert.True(w.Api.Unit.StartStatus(ctx, 0, blessing, 60000, 5, 0, 0, 0, 10000, 1).Value);
        Assert.True(w.Api.Unit.EndStatus(ctx, 0, -1).Ok); // SC_ALL
        Assert.False(await map.Actor.Ask(() => p.Sc.Has(blessing)));
    }

    [Fact]
    public async Task AStatusStartsOnAPlayerStillLoadingTheMap()
    {
        // rathena's sc_start finds the unit with map_id2bl, a player still loading another map included: the status
        // starts and its icon goes to the player and the area of sd->m, the map it is headed to (live batch 43, wl).
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit5L");
        var seer = w.AddPlayer("Unit5S", "izlude", 150, 190);
        var ctx = TestWorld.Npc(seer);
        Assert.True(await w.World.WarpAsync(p, "izlude", 150, 192));
        Assert.Null(p.Map);
        var izlude = w.World.Map("izlude")!;
        Assert.Same(izlude, p.PendingMap);
        var blessing = w.World.Data.StatusChanges.IdOf("BLESSING");
        Assert.True(w.Api.Unit.StartStatus(ctx, p.AccountId, blessing, 20000, 10, 0, 0, 0, 10000, 0).Value);
        Assert.True(await izlude.Actor.Ask(() => p.Sc.Has(blessing)));
        var seen = (FakeClient)seer.Client;
        lock (seen.Sent) Assert.Contains(seen.Sent, x => x is ZcMsgStateChange3 s && s.Aid == (uint)p.AccountId && s.State == 1);
        Assert.True(w.Api.Unit.EndStatus(ctx, p.AccountId, blessing).Ok);
        Assert.False(await izlude.Actor.Ask(() => p.Sc.Has(blessing)));
    }

    [Fact]
    public async Task TransformRefusesTheEmperium()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit6");
        p.Character.Hp = 10;
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.Transform(ctx, GameConstants.MobIdEmperium, 1000, -1, 0, 0, 0, 0, false).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.Transform(ctx, 1, 1000, -1, 0, 0, 0, 0, false).Code);
        Assert.True(w.Api.Unit.Transform(ctx, 1002, 60000, -1, 0, 0, 0, 0, false).Ok);
        var sc = w.World.Data.StatusChanges.IdOf("MONSTER_TRANSFORM");
        Assert.True(await w.World.Map("prontera")!.Actor.Ask(() => p.Sc.Get(sc)?.Val1 == 1002));
    }

    [Fact]
    public async Task SoundsMessagesDigitsAndCompass()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit7");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.Sound(ctx, "a.wav", 0).Ok);
        Assert.True(w.Api.Unit.SoundAll(ctx, "b.wav", 1, "prontera", 0, 0, -1, -1).Ok);
        Assert.True(w.Api.Unit.ShowMessage(ctx, new TextBytes("hi"u8.ToArray()), true, 0x112233).Ok);
        Assert.True(w.Api.Unit.ShowDigit(ctx, 3, 99).Ok);
        Assert.True(w.Api.Unit.ViewPoint(ctx, null, 1, 100, 120, 2, 0xFF0000).Ok);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.ViewPoint(ctx, "nowhere", 1, 1, 1, 1, 0).Code);
        var sent = await w.World.Map("prontera")!.Actor.Ask(() => { lock (((FakeClient)p.Client).Sent) return ((FakeClient)p.Client).Sent.ToList(); });
        Assert.Equal(["a.wav", "b.wav"], sent.OfType<ZcSound>().Select(s => System.Text.Encoding.Latin1.GetString(s.FileName)));
        Assert.All(sent.OfType<ZcSound>(), s => Assert.Equal((uint)p.Id, s.Aid));
        Assert.Equal(0x332211u, sent.OfType<ZcNpcChat>().Single().Color); // RGB to BGR
        Assert.Equal(99, sent.OfType<ZcShowdigit>().Single().Value);
        Assert.Equal((uint)1, sent.OfType<ZcCompass>().Single().NpcId);
    }

    [Fact]
    public void LookupsAndArgumentChecks()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit8");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(0, w.Api.Unit.EquippedCount(ctx, [1201, 4001]).Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.IsNpcCloaked(ctx, 123456).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.WarpParty(ctx, 999, "prontera", 150, 150, null, 0, 0).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.WarpGuild(ctx, 999, "prontera", 150, 150).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.AreaWarp(ctx, "nowhere", 1, 1, 2, 2, "prontera", 150, 150, 0, 0).Code);
        Assert.True(w.Api.Unit.AreaWarp(ctx, "prontera", 1, 1, 2, 2, "prontera", 150, 150, 0, 0).Ok); // nobody there
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.NpcSpeed(ctx, 1, 10).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.NpcSpeed(ctx, 123456, 300).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.NpcDisplay(ctx, 123456, "x", -1, -1).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.Walk(ctx, 123456, 1, 1, 0, null).Code);
        Assert.True(w.Api.Unit.SetItemUse(ctx, true).Ok);
        Assert.True(ScriptUnits.ItemUseAllowed(p, w.World.Data));
        ScriptUnits.ResetItemUse(p);
        Assert.False(ScriptUnits.ItemUseAllowed(p, w.World.Data)); // RENEWAL item_enabled_npc 0
        Assert.Equal(-1, w.Api.World.JobMapId(ctx, 99999).Value);
        Assert.Equal(w.World.Data.Jobs.Get(4008)!.MapId, w.Api.World.JobMapId(ctx, 4008).Value);
    }

    [Fact]
    public async Task UnitwalkMovesThePlayerAndRaisesTheDoneEvent()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit9");
        p.Character.Hp = 10;
        var ctx = TestWorld.Npc(p);
        var done = new TaskCompletionSource<UnitWalkDone>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sub = w.Api.Bus.Subscribe<UnitWalkDone>(e => done.TrySetResult(e));
        Assert.True(w.Api.Unit.Walk(ctx, p.AccountId, 158, 191, 0, "x::OnDone").Value);
        Assert.Equal(ResultCode.Unavailable, w.Api.Unit.Walk(ctx, p.AccountId, 158, 191, 0, null).Code); // already forced to walk
        var e = await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(("x::OnDone", p.CharId), (e.Event, e.CharId));
        Assert.False(p.ForceWalk);
    }

    // GameWorld.AddNpc only posts PlaceNpc to the map actor: wait for it, or a call right after may find the NPC unplaced
    // (Map null) and answer NotFound (the intermittent ConsumeOptionsTitleAndUnitWarp failure).
    private static Npc AddShop(TestWorld w, string exName, params NpcShopItem[] items)
    {
        var nd = w.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Shop, Map = "prontera", X = 157, Y = 191, Name = System.Text.Encoding.Latin1.GetBytes(exName),
            ExName = exName, Class = 100, Shop = items,
        });
        w.World.Map("prontera")!.Actor.Ask(() => 0).Wait();
        return nd;
    }

    [Fact]
    public async Task ShopUpdateCallShopAndItemDetail()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit10");
        var ctx = TestWorld.Npc(p);
        var shop = AddShop(w, "TestShop#u10", new NpcShopItem(501, 50), new NpcShopItem(1201, 100));
        Assert.True(w.Api.Unit.ShopUpdate(ctx, "TestShop#u10", 501, 77).Ok);
        Assert.True(w.Api.Unit.ShopUpdate(ctx, "TestShop#u10", 1201, -1).Ok); // item_db buy price
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.ShopUpdate(ctx, "nobody", 501, 1).Code);
        Assert.True(w.Api.Unit.ShopDelete(ctx, "TestShop#u10", [1201, 999]).Ok);
        Assert.Equal([501], shop.Shop.Select(i => i.ItemId));
        Assert.True(w.Api.Unit.MoveNpc(ctx, "TestShop#u10", 160, 190, 10).Ok); // dir % 8
        Assert.Equal((160, 190, 2), (shop.X, shop.Y, (int)shop.Dir));
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.MoveNpc(ctx, "nobody", 1, 1, -1).Code);
        Assert.True(w.Api.Unit.ShopUpdate(ctx, "TestShop#u10", 501, 77).Ok);

        Assert.Equal((ResultCode.Ok, true), (w.Api.Unit.CallShop(ctx, "TestShop#u10", 1) is var r ? (r.Code, r.Value) : default));
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.CallShop(ctx, "nobody", 0).Code);
        var sent = await w.World.Map("prontera")!.Actor.Ask(() => { lock (((FakeClient)p.Client).Sent) return ((FakeClient)p.Client).Sent.ToList(); });
        Assert.Equal(77u, sent.OfType<ZcPcPurchaseItemlist>().Single().Items.First(i => i.ItemId == 501).Price);

        var knife = w.Api.Unit.ItemDetail(ctx, 1201).Value!;
        Assert.Equal((1201, "Knife", 5, 1, 1), (knife.Id, knife.AegisName, knife.Type, knife.SubType, knife.WeaponLevel));
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.ItemDetail(ctx, 999999).Code);
    }

    [Fact]
    public void SavePointUnloadAndEquipChecks()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit11");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.SavePoint(ctx, "prontera", 156, 191, -1, -1).Ok);
        Assert.Equal(("prontera", 156), (p.Character.SaveMap, (int)p.Character.SaveX));
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.SavePoint(ctx, "nowhere", 1, 1, -1, -1).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.SavePoint(ctx, "prontera", 0, 0, -1, -1).Code);

        var src = AddShop(w, "Src#u11", new NpcShopItem(501, 1));
        var dup = w.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Shop, Map = "prontera", X = 160, Y = 191, Name = "Dup"u8.ToArray(), ExName = "Dup#u11", Class = 100,
            Shop = [new NpcShopItem(501, 1)], SourceExName = "Src#u11",
        });
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.UnloadNpc(new CallContext(Caller.Npc(src.Id), p.CharId), "Src#u11").Code); // self-unload
        var gone = w.Api.Unit.UnloadNpc(ctx, "Src#u11").Value!;
        Assert.Equal(new[] { src.Id, dup.Id }.Order(), gone.Order());
        Assert.Null(w.World.Npcs.ByExName("Src#u11"));
        Assert.Null(w.World.Npcs.ByExName("Dup#u11"));

        Assert.Equal(0, w.Api.Unit.IsEquipped(ctx, [1201]).Value);
        Assert.Equal(-1, w.Api.Unit.IsEquipped(ctx, [0]).Value);
        Assert.Equal(0, w.Api.Unit.EquipCard(ctx, 9, 0).Value);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.SkillUseId(ctx, p.AccountId, "NO_SUCH_SKILL", 1, p.AccountId, 0, -1).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.SkillUsePos(ctx, 123456, "AL_HEAL", 1, 1, 1, 0, -1).Code);
    }

    [Fact]
    public async Task ConsumeOptionsTitleAndUnitWarp()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit12");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.ConsumeItem(ctx, 501).Ok); // no item script runner in this world: nothing runs
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.ConsumeItem(ctx, 999999).Code);
        Assert.Equal(new PlayerOptions(0, false, false), w.Api.Unit.Options(ctx).Value);
        p.Character.Option = 0x10; // OPTION_FALCON
        Assert.Equal(0x10, w.Api.Unit.Options(ctx).Value!.Option);

        var nd = AddShop(w, "Title#u12", new NpcShopItem(501, 1));
        Assert.True(w.Api.Unit.SetTitle(ctx, nd.Id, "A title longer than twenty-three bytes").Ok);
        Assert.Equal(23, nd.Title.Length); // safestrncpy(ud->title, ..., NAME_LENGTH)
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.SetTitle(ctx, 123456, "x").Code);
        var sent = await w.World.Map("prontera")!.Actor.Ask(() => { lock (((FakeClient)p.Client).Sent) return ((FakeClient)p.Client).Sent.ToList(); });
        var name = sent.OfType<ZcAckReqnameallNpc>().Last(n => n.Gid == nd.Id);
        Assert.Equal("A title longer than twe", System.Text.Encoding.Latin1.GetString(name.Title).TrimEnd('\0'));

        // unit_warp: an NPC on its own map keeps even a cell that cannot be walked on; a player is queued (pc_setpos)
        Assert.Equal(0, w.Api.Unit.Warp(ctx, nd.Id, null, 158, 193).Value);
        Assert.Equal((158, 193), (nd.X, nd.Y));
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.Warp(ctx, 0, "nowhere", 1, 1).Code);
        w.World.MapFlags.Values[("prontera", 1)] = 1; // MF_NOTELEPORT: a player cannot be warped off it
        Assert.Equal(1, w.Api.Unit.Warp(ctx, 0, "prontera", 150, 180).Value);
        Assert.Equal(0, w.Api.Unit.Warp(ctx, nd.Id, null, 157, 193).Value); // NPCs do not check it
        // The accepted player warp comes last and is waited for: once the map actor runs it the player is off the map
        // until a LoadEndAck that FakeClient never sends, so a later Unit.Warp on the subject would be NotFound (this
        // made the test fail now and then when the actor got to the warp first).
        w.World.MapFlags.Values.TryRemove(("prontera", 1), out _);
        Assert.Equal(0, w.Api.Unit.Warp(ctx, 0, "prontera", 150, 180).Value);
        await w.World.Map("prontera")!.Actor.Ask(() => 0);
        Assert.Equal(("prontera", 150, 180), (p.PendingMap?.Name, p.X, p.Y));
    }

    [Fact]
    public void GiveItemFollowsGetitem2AndRentitem()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Unit13");
        var ctx = TestWorld.Npc(p);
        // a weapon keeps its refine (capped at MAX_REFINE 20) and identify; a potion is identified with no refine
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(1201, 2, new ItemDetails(0, 25, 1, 4001, 0, 0, 0))).Ok);
        var knives = p.Inventory.Where(i => i.NameId == 1201).ToList();
        Assert.Equal(2, knives.Count); // not stackable: one by one
        Assert.All(knives, k => Assert.Equal((false, (byte)20, (byte)1, 4001), (k.Identify, k.Refine, k.Attribute, k.Cards[0])));
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(501, 3, new ItemDetails(0, 5, 1, 0, 0, 0, 0), 4)).Ok);
        var potion = p.Inventory.Single(i => i.NameId == 501);
        Assert.Equal((3, true, (byte)0, (byte)0, (byte)4), (potion.Amount, potion.Identify, potion.Refine, potion.Attribute, potion.Bound));
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(501, 1, null, 0, 3600)).Ok); // rentitem: its own stack, expiring
        var rental = p.Inventory.Single(i => i.NameId == 501 && i.ExpireTime is not null);
        Assert.InRange((rental.ExpireTime!.Value - DateTime.UtcNow).TotalSeconds, 3500, 3601);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.GiveItem(ctx, new ItemGrant(999999, 1)).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.GiveItem(ctx, new ItemGrant(501, 1, null, 5)).Code);
    }
}
