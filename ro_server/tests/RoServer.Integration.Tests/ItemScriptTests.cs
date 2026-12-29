// Item scripts end to end (M2-2): the real rathena item_db scripts run by the ported VM through
// GameServer's ItemScriptBridge. Using items goes over the socket (CZ_USE_ITEM2), carded equipment is
// checked on StatusCalcPort directly.
using System.Buffers.Binary;
using System.Text;
using RoServer.Core;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class ItemScriptTests(ServerFixture f)
{
    private sealed class NullClient : IClient
    {
        public void Send(IPacket packet) { }
        public void Disconnect() { }
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private async Task<(TestClient Client, int CharId)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync();
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    private Task Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private PlayerDetail Get(int charId) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!;

    private static int IndexOf(PlayerDetail d, int itemId) => d.Items.First(i => i.ItemId == itemId).Index;

    private static async Task<T> Expect<T>(TestConnection map, ushort id, Func<byte[], T> decode, Func<T, bool>? match = null)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < until)
        {
            var p = await map.NextAsync(until - DateTime.UtcNow);
            if (p is null) break;
            if (Id(p) == id && decode(p) is var v && (match?.Invoke(v) ?? true)) return v;
        }
        throw new Xunit.Sdk.XunitException($"no packet 0x{id:x4}");
    }

    [Fact]
    public async Task ACostumeWithAHatEffectShowsIt()
    {
        // look59: Costume Full Bloom Cherry Tree (20519) has hateffect(HAT_EF_FULL_BLOOMCHERRY_TREE, true) in its Script,
        // which status_calc_pc runs, and hateffect(..., false) in its UnEquipScript (itemdb.cpp:1094-1110), which
        // pc_unequipitem_sub runs last (pc.cpp:12357-12363); clif_hat_effect_single goes to the area
        // (script.cpp:24775-24789, clif.cpp:21535-21556). ro_server skipped the command and read the unequip script
        // from OnUnequip_Script, a key no item_db has.
        var (c, cid) = await EnterAsync();
        await using var _ = c;
        await Gm(cid, "@item 20519");
        var index = IndexOf(Get(cid), 20519);
        await c.Map!.DrainAsync(0.3);
        await c.Map.SendAsync(new CzReqWearEquip { Index = (ushort)(index + 2), Position = 0x2000 });
        var on = await Expect(c.Map, ZcEquipmentEffect.PacketId, b => ZcEquipmentEffect.Decode(b));
        Assert.Equal((c.Aid, (byte)1, (ushort)79), (on.Aid, on.Status, on.Effects.Single().Effect));
        Assert.True(f.Server.Api.Unit.HasHatEffect(new CallContext(Caller.System, cid), 0, 79).Value);
        await c.Map.SendAsync(new CzReqTakeoffEquip { Index = (ushort)(index + 2) });
        var off = await Expect(c.Map, ZcEquipmentEffect.PacketId, b => ZcEquipmentEffect.Decode(b));
        Assert.Equal((c.Aid, (byte)0, (ushort)79), (off.Aid, off.Status, off.Effects.Single().Effect));
        Assert.False(f.Server.Api.Unit.HasHatEffect(new CallContext(Caller.System, cid), 0, 79).Value);
    }

    [Fact]
    public async Task ACreamyCardPutIntoAClipIsStillThereAfterARelogAndTeachesTeleport()
    {
        // The packets a double click on a card sends (clif_parse_UseCard, clif_parse_InsertCard): the server had no route
        // for them, so nothing happened. Creamy_Card (4040): skill "AL_TELEPORT",1 (skill 26).
        const int clip = 2607, card = 4040, teleport = 26;
        var user = await f.NewAccountWithCharAsync();
        var cid = 0;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            await Gm(cid, $"@item {clip}");
            await Gm(cid, $"@item {card}");
            var (clipIndex, cardIndex) = ((ushort)(IndexOf(Get(cid), clip) + 2), (ushort)(IndexOf(Get(cid), card) + 2));
            await c.Map!.DrainAsync(0.3);
            await c.Map.SendAsync(new CzReqItemcompositionList { Index = cardIndex });
            var list = await Expect(c.Map, ZcItemcompositionList.PacketId, b => ZcItemcompositionList.Decode(b));
            Assert.Equal([clipIndex], list.Items.Select(i => i.Index));
            await c.Map.SendAsync(new CzReqItemcomposition { IndexCard = cardIndex, IndexEquip = clipIndex });
            var ack = await Expect(c.Map, ZcAckItemcomposition.PacketId, b => ZcAckItemcomposition.Decode(b));
            Assert.Equal((clipIndex, cardIndex, (byte)0), (ack.EquipIndex, ack.CardIndex, ack.Result));
            Assert.DoesNotContain(Get(cid).Items, i => i.ItemId == card);
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null); // saved when the line closes

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        Assert.DoesNotContain(Get(cid).Items, i => i.ItemId == card);
        await again.Map!.DrainAsync(0.3);
        await again.Map.SendAsync(new CzReqWearEquip { Index = (ushort)(IndexOf(Get(cid), clip) + 2), Position = 0x88 });
        var player = f.Server.World.OnlineByChar(cid)!;
        await TestWait.Until(() => player.SkillState.ItemSkills.GetValueOrDefault(teleport) == 1);
    }

    [Fact]
    public async Task RedPotionHealsWithTheVitRate()
    {
        var (c, cid) = await EnterAsync();
        await using var _ = c;
        await Gm(cid, "@blvl 98"); // enough max HP that the heal is not capped
        var before = Get(cid);
        await Gm(cid, $"@heal -{before.Info.MaxHp - 1}");
        before = Get(cid);
        Assert.Equal(1, before.Info.Hp);
        await c.Map!.DrainAsync(0.3);

        var index = IndexOf(before, 501);
        var amount = before.Items.First(i => i.Index == index).Amount;
        await c.Map.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
        var ack = await Expect(c.Map, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b), a => a.Aid == c.Aid);
        Assert.Equal((501u, (short)(amount - 1), (byte)1, (short)(index + 2)), (ack.ItemId, ack.Amount, ack.Result, ack.Index));
        var hp = await Expect(c.Map, ZcParChange.PacketId, b => ZcParChange.Decode(b), p => p.VarId == 5); // SP_HP

        // Red_Potion "itemheal rand(45,65),0;"; pc_itemheal: hp * (100 + VIT*2) / 100 (pc.cpp:10706-10735)
        var bonus = 100 + before.Vit * 2;
        var healed = Get(cid).Info.Hp - 1;
        Assert.Equal(hp.Count, Get(cid).Info.Hp);
        Assert.InRange(healed, 45 * bonus / 100, 65 * bonus / 100);
        Assert.Equal(amount - 1, Get(cid).Items.First(i => i.ItemId == 501).Amount);
    }

    [Fact]
    public async Task FlyWingWarpsSomewhereOnTheMap()
    {
        var (c, cid) = await EnterAsync();
        await using var _ = c;
        await Gm(cid, "@item Wing_Of_Fly 2");
        await c.Map!.DrainAsync(0.3);
        var index = IndexOf(Get(cid), 601);
        await c.Map.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
        // DelayConsume: the ack keeps the amount; itemskill sends ZC_AUTORUN_SKILL and the client casts it. The cast
        // deletes one (skill.cpp:8283-8307), then pc_randomwarp
        var ack = await Expect(c.Map, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b), a => a.Aid == c.Aid);
        Assert.Equal((short)2, ack.Amount);
        await AutoRunAsync(c);
        var move = await Expect(c.Map, ZcNpcackMapmove.PacketId, b => ZcNpcackMapmove.Decode(b));
        Assert.Equal("prontera.gat", Encoding.ASCII.GetString(move.MapName).TrimEnd('\0'));
        Assert.True(f.Server.World.Data.Maps["prontera"].Walkable(move.X, move.Y));
        Assert.Equal(1, Get(cid).Items.First(i => i.ItemId == 601).Amount);
    }

    [Fact]
    public async Task ButterflyWingGoesToTheSavePoint()
    {
        var (c, cid) = await EnterAsync();
        await using var _ = c;
        await Gm(cid, "@item Wing_Of_Butterfly 1");
        await c.Map!.DrainAsync(0.3);
        var d = Get(cid);
        await c.Map.SendAsync(new CzUseItem2 { Index = (ushort)(IndexOf(d, 602) + 2), Aid = c.Aid });
        await AutoRunAsync(c);
        var move = await Expect(c.Map, ZcNpcackMapmove.PacketId, b => ZcNpcackMapmove.Decode(b));
        Assert.Equal(d.Info.SavePoint.Map + ".gat", Encoding.ASCII.GetString(move.MapName).TrimEnd('\0'));
        Assert.Equal((d.Info.SavePoint.X, d.Info.SavePoint.Y), (move.X, move.Y));
        Assert.DoesNotContain(Get(cid).Items, i => i.ItemId == 602);
    }

    [Fact]
    public async Task ABoxIsNotOpenedAtTheOpenBoxWeightRate()
    {
        var (c, cid) = await EnterAsync();
        await using var _ = c;
        await Gm(cid, "@item Old_Blue_Box 1");
        try
        {
            // pc_isUseitem (pc.cpp:6392-6402): pc_getpercentweight >= open_box_weight_rate; rate 0 blocks every box
            await Gm(cid, "@setbattleflag open_box_weight_rate 0");
            await c.Map!.DrainAsync(0.3);
            var index = IndexOf(Get(cid), 603);
            await c.Map.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
            var msg = await Expect(c.Map, ZcMsgColor.PacketId, b => ZcMsgColor.Decode(b));
            Assert.Equal((ItemUse.MsiPickupFailedItemCreate, 0x0000FFu), ((int)msg.MsgId, msg.Color)); // RENEWAL, COLOR_RED
            var ack = await Expect(c.Map, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b), a => a.Aid == c.Aid);
            Assert.Equal((byte)0, ack.Result); // pc_useitem fails: clif_useitemack(sd, n, 0, false)
            Assert.Equal(1, Get(cid).Items.First(i => i.ItemId == 603).Amount);
        }
        finally { await Gm(cid, "@setbattleflag open_box_weight_rate 90"); }

        await c.Map.SendAsync(new CzUseItem2 { Index = (ushort)(IndexOf(Get(cid), 603) + 2), Aid = c.Aid });
        var ok = await Expect(c.Map, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b), a => a.Aid == c.Aid);
        Assert.Equal((byte)1, ok.Result); // under 90% the box opens (getrandgroupitem gives one item)
        Assert.DoesNotContain(Get(cid).Items, i => i.ItemId == 603);
    }

    /// <summary>What the client does with ZC_AUTORUN_SKILL for a self skill: cast it at once (CZ_USE_SKILL).</summary>
    private static async Task AutoRunAsync(TestClient c)
    {
        var run = await Expect(c.Map!, ZcAutorunSkill.PacketId, b => ZcAutorunSkill.Decode(b));
        Assert.Equal((ushort)26, run.SkillId); // AL_TELEPORT
        await c.Map!.SendAsync(new CzUseSkill2 { SkillId = run.SkillId, SkillLv = run.SkillLv, TargetId = c.Aid });
    }

    private Player Novice(params InventoryItem[] items)
    {
        var row = new CharacterRow { CharId = 990001, Class = 0, BaseLevel = 1, JobLevel = 1, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1 };
        var p = new Player(new NullClient(), 1, 0, row);
        var i = 0;
        foreach (var it in items) { it.Index = i++; p.Inventory.Add(it); }
        p.Status = f.Server.World.Data.Status.Calc(p);
        return p;
    }

    private static InventoryItem Worn(int id, EquipPos pos, params int[] cards) =>
        new() { NameId = id, Amount = 1, Equip = (uint)pos, Cards = [.. cards, .. new int[4 - cards.Length]] };

    [Fact]
    public void CardScriptsReachStatus()
    {
        // Knife [Drops 4004 "bonus bDex,1; bonus bHit,3;", Skel_Worker 4092 "bonus bBaseAtk,5; bonus2 bAddSize,Size_Medium,15;",
        // Hydra 4035 "bonus2 bAddRace,RC_DemiHuman,20; bonus2 bAddRace,RC_Player_Human,20;"]
        // Cotton_Shirt_ [Roda_Frog 4014 "bonus bMaxHP,400; bonus bMaxSP,50;"]
        Assert.NotNull(f.Server.World.Data.Status.Scripts);
        var bare = Novice(Worn(1201, EquipPos.HandR), Worn(2302, EquipPos.Armor)).Status;
        var s = Novice(Worn(1201, EquipPos.HandR, 4004, 4092, 4035), Worn(2302, EquipPos.Armor, 4014)).Status;
        Assert.Equal(bare.Dex + 1, s.Dex);
        Assert.Equal(bare.Hit + 4, s.Hit);            // bHit 3 + DEX 1 (status_calc_misc)
        Assert.Equal(bare.RightAtk + 5, s.RightAtk);  // eatk 5
        Assert.Equal(15, s.Bonus.RightWeapon.AddSize[1]);
        Assert.Equal(20, s.Bonus.RightWeapon.AddRace[7]);
        Assert.Equal(20, s.Bonus.RightWeapon.AddRace[10]);
        Assert.Equal(bare.MaxHp + 400, s.MaxHp);
        Assert.Equal(bare.MaxSp + 50, s.MaxSp);
        Assert.Empty(s.Bonus.Unknown);
    }

    [Fact]
    public void ABonusAgainstEveryClassCounts()
    {
        // Amdarais Card (4601) "bonus2 bAddClass,Class_All,15; ...": CLASS_ALL is 6 (mob.hpp); as 5 every such bonus was thrown away
        var s = Novice(Worn(1201, EquipPos.HandR, 4601)).Status;
        Assert.Equal(15, s.Bonus.RightWeapon.AddClass[6]);
        Assert.Empty(s.Bonus.Unknown);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(12, 130, 200)]
    [InlineData(20, 130, 260)]
    public void NoWornItemGivesABonusThatIsThrownAway(byte refine, short stat, short level)
    {
        // BonusState.Unknown is what pc_bonus warns about in rathena: a bonus name or an argument that the server does not know
        var data = f.Server.World.Data;
        var lost = new Dictionary<string, List<int>>();
        foreach (var d in data.Items.All.Where(i => i.Type is ItemType.Weapon or ItemType.Armor or ItemType.Card or ItemType.ShadowGear && !string.IsNullOrWhiteSpace(i.Script)))
        {
            var row = new CharacterRow { CharId = 990001, Class = 0, BaseLevel = level, JobLevel = 50, Str = stat, Agi = stat, Vit = stat, Int = stat, Dex = stat, Luk = stat };
            var p = new Player(new NullClient(), 1, 0, row);
            if (d.Type == ItemType.Card)
            {
                var weapon = d.Locations == 0 || (d.Locations & EquipPos.HandR) != 0;
                p.Inventory.Add(new InventoryItem { Index = 0, NameId = weapon ? 1201 : 2302, Amount = 1, Refine = refine, Equip = (uint)(weapon ? EquipPos.HandR : EquipPos.Armor), Cards = [d.Id, 0, 0, 0] });
            }
            else p.Inventory.Add(new InventoryItem { Index = 0, NameId = d.Id, Amount = 1, Refine = refine, Equip = (uint)d.Locations, Cards = new int[4] });
            var s = data.Status.Calc(p);
            foreach (var u in s.Bonus.Unknown)
                (lost.TryGetValue(u, out var l) ? l : lost[u] = []).Add(d.Id);
        }
        Assert.True(lost.Count == 0, string.Join("\n", lost.OrderByDescending(e => e.Value.Count).Take(60).Select(e => $"{e.Key}: {e.Value.Count} items, e.g. {string.Join(", ", e.Value.Take(4))}")));
    }

    [Fact]
    public void AnAccessoryKnowsTheHandItIsWornOn()
    {
        // Two_Dragon_Ring (28552): getitempos() == EQP_ACC_L gives MaxHP +15 %, EQP_ACC_R MaxSP +15 % (script.cpp:26918)
        const int ring = 28552;
        var (bare, left, right) = (Novice().Status, Novice(Worn(ring, EquipPos.AccL)).Status, Novice(Worn(ring, EquipPos.AccR)).Status);
        Assert.True(left.MaxHp > bare.MaxHp);
        Assert.Equal(bare.MaxSp, left.MaxSp);
        Assert.Equal(bare.MaxHp, right.MaxHp);
        Assert.True(right.MaxSp > bare.MaxSp);
    }

    [Fact]
    public void RefineInEquipScript()
    {
        // Kalasak (2169) "bonus2 bSubClass,Class_Boss,getrefine()/3;" at +7: 7/3 = 2
        var s = Novice(new InventoryItem { NameId = 2169, Amount = 1, Equip = (uint)EquipPos.HandL, Refine = 7, Cards = new int[4] }).Status;
        Assert.Equal(2, s.Bonus.SubClass[1]); // CLASS_BOSS
    }
}
