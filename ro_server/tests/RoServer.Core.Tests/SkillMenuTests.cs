// Second M6-1 batch: the GM skill commands' rules (pc_allskillup, pc_resetskill, @skpoint), item skills (sd->skillitem),
// the Teleport / Warp Portal menu (ZC_WARPLIST, skill_castend_map) and memo points (pc_memo).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SkillPointTests
{
    [Fact]
    public void AllSkillUpLearnsTheWholeTreeAndTakesThePoints()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 2); // Mage
        p.Character.SkillPoint = 7;
        env.Run(() => SkillTree.AllSkillUp(p, env.Data));
        Assert.Equal(10, p.Skills[SkillIds.MG_FIREBOLT]);
        Assert.Equal(10, p.Skills[SkillIds.MG_COLDBOLT]);
        Assert.Equal(0, p.Character.SkillPoint);
        Assert.Contains(client.Of<ZcSkillinfoList>().Last().Skills, s => s.Id == SkillIds.MG_FIREBOLT && s.Level == 10);
    }

    [Fact]
    public void ResetSkillGivesThePointsBackButKeepsBasicSkillForFirstJobs()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 2);
        env.Learn(p, SkillIds.MG_FIREBOLT, 5);
        env.Learn(p, SkillIds.MG_SIGHT, 1);
        Assert.Equal(6, env.Run(() => SkillTree.ResetSkill(env.Map, p, env.Data)));
        Assert.Equal(6, p.Character.SkillPoint);
        Assert.Equal(9, p.Skills[SkillIds.NV_BASIC]);
        Assert.False(p.Skills.ContainsKey(SkillIds.MG_FIREBOLT));

        var novice = env.AddPlayer(12, 10, out _);
        env.Learn(novice, SkillIds.NV_BASIC, 9);
        Assert.Equal(9, env.Run(() => SkillTree.ResetSkill(env.Map, novice, env.Data)));
        Assert.False(novice.Skills.ContainsKey(SkillIds.NV_BASIC));
        Assert.Equal(0, env.Run(() => SkillTree.ResetSkill(env.Map, novice, env.Data))); // nothing left
    }

    [Fact]
    public void SkillPointsNeverGoBelowZero()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        Assert.True(env.Run(() => SkillTree.AddSkillPoints(p, 5)));
        Assert.Equal(5, p.Character.SkillPoint);
        Assert.True(env.Run(() => SkillTree.AddSkillPoints(p, -10)));
        Assert.Equal(0, p.Character.SkillPoint);
        Assert.False(env.Run(() => SkillTree.AddSkillPoints(p, -1))); // unchanged: "Unable to decrease"
    }
}

public sealed class ItemSkillTests
{
    private const int FlyWing = 601; // a DelayConsume item

    private static Player Acolyte(SkillEnv env, out FakeClient client, bool withItem = true)
    {
        var p = env.AddPlayer(10, 10, out client, job: 4, baseLv: 50, intStat: 50);
        p.Character.Sp = 500;
        if (withItem)
        {
            p.Inventory.Add(new InventoryItem { Index = 2, NameId = FlyWing, Amount = 3 });
            p.Status.Weight = InventoryOps.Weight(p, env.Data.Items); // sd->weight counts it, or the consumed wing takes it below 0
            p.SkillState.ItemId = FlyWing; // what pc_useitem sets before the item's script runs
            p.SkillState.ItemIndex = 2;
        }
        return p;
    }

    [Fact]
    public void ItemSkillCastsAtTheItemLevelWithoutTheSkillOrItsCosts()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        p.Character.Hp = 1;
        Assert.True(env.Run(() => SkillItems.Start(env.Map, p, SkillIds.AL_HEAL, 3, false)));
        var run = client.Of<ZcAutorunSkill>().Single();
        Assert.Equal((ushort)SkillIds.AL_HEAL, run.SkillId);
        Assert.Equal((ushort)3, run.SkillLv);

        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 1, p.Id)));
        env.Advance(3000);
        // ZC_USE_SKILL carries the heal amount: the level 3 amount, not the level 1 one
        var heal3 = MagicAttack.Heal(Combat.Side(p), Combat.Side(p), env.Data, new MapBattleRandom(env.Map.Random), SkillIds.AL_HEAL, 3, heal: true);
        Assert.NotEqual(heal3, MagicAttack.Heal(Combat.Side(p), Combat.Side(p), env.Data, new MapBattleRandom(env.Map.Random), SkillIds.AL_HEAL, 1, heal: true));
        Assert.Equal(heal3, (int)client.Of<ZcUseSkill>().Single(u => u.SkillId == SkillIds.AL_HEAL).Level);
        Assert.Equal(500, p.Character.Sp); // no SP: item skills have no requirements
        Assert.True(p.Character.Hp > 1);
        Assert.Equal(2, p.Inventory.Single(i => i.NameId == FlyWing).Amount); // the delay-consume item is taken
        Assert.Equal(0, p.SkillState.SkillItem); // cleared after the cast
    }

    /// <summary>"Do not block item-casted skills" (status.cpp:2169-2172): a Fly Wing works while silenced, Teleport does not.</summary>
    [Theory]
    [InlineData(Sc.Silence)]
    [InlineData(BardSc.EnsembleFatigue)]
    public void WhatKeepsOneFromCastingDoesNotStopTheSkillOfAnItem(int status)
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        env.Learn(p, SkillIds.AL_HEAL, 3);
        env.Run(() => StatusChange.Start(env.Map, null, p, status, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.True(p.Sc.Has(status));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 1, p.Id)));

        env.Run(() => SkillItems.Start(env.Map, p, SkillIds.AL_HEAL, 1, false));
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 1, p.Id)));
        env.Advance(3000);
        Assert.Single(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.AL_HEAL);
        Assert.Equal(2, p.Inventory.Single(i => i.NameId == FlyWing).Amount);
    }

    [Fact]
    public void KeepRequirementPaysTheSp()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out _);
        env.Run(() => SkillItems.Start(env.Map, p, SkillIds.AL_HEAL, 1, true));
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 1, p.Id)));
        env.Advance(3000);
        Assert.Equal(500 - 13, p.Character.Sp); // AL_HEAL level 1: 13 SP
    }

    [Fact]
    public void WithoutTheItemInUseTheCastFails()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client, withItem: false);
        env.Run(() => SkillItems.Start(env.Map, p, SkillIds.AL_HEAL, 1, false));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 1, p.Id))); // "item exploit?"
        Assert.Empty(client.Of<ZcUseSkill>());
    }

    [Fact]
    public void AnotherSkillClearsTheItemSkill()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out _);
        env.Learn(p, SkillIds.AL_INCAGI, 1);
        env.Run(() => SkillItems.Start(env.Map, p, SkillIds.AL_HEAL, 3, false));
        env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_INCAGI, 1, p.Id));
        Assert.Equal(0, p.SkillState.SkillItem);
    }
}

public sealed class WarpMenuTests
{
    private static Player Acolyte(SkillEnv env, out FakeClient client)
    {
        var p = env.AddPlayer(10, 10, out client, job: 4);
        // skill_tree prerequisites: AL_TELEPORT needs AL_RUWACH 1, AL_WARP needs AL_TELEPORT 2 (Learn overrides)
        p.Skills[SkillIds.AL_RUWACH] = 1;
        p.Skills[SkillIds.AL_TELEPORT] = 2;
        p.Character.Sp = 500;
        p.Character.SaveMap = "prontera";
        return p;
    }

    [Fact]
    public void TeleportLevelTwoOpensTheMenuAndCancelClosesIt()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        env.Learn(p, SkillIds.AL_TELEPORT, 2);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_TELEPORT, 2, p.Id)));
        env.Advance(1000);
        var list = client.Of<ZcWarplist>().Single();
        Assert.Equal(["Random.gat", "prontera.gat"], list.Maps.Select(m => WarpMenu.MapName(m.Map) + ".gat"));
        Assert.Equal(SkillIds.AL_TELEPORT, p.SkillState.MenuSkillId);
        Assert.Equal(2, p.SkillState.MenuSkillVal);
        // a menu blocks other skills until it is answered
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_TELEPORT, 2, p.Id)));
        env.Run(() => WarpMenu.Select(env.Map, p, SkillIds.AL_TELEPORT, "cancel"));
        Assert.Equal(0, p.SkillState.MenuSkillId);
    }

    [Fact]
    public void TeleportCostsNoSp()
    {
        // data/import/db/skill_db.yml: this server's own rule (rathena: 10 / 9 SP). Warp Portal keeps its cost.
        var env = new SkillEnv();
        Assert.Equal([0, 0], env.Data.Skills.Get(SkillIds.AL_TELEPORT)!.Require.Sp.Take(2));
        Assert.Equal(35, env.Data.Skills.Get(SkillIds.AL_WARP)!.Require.Sp[0]);
        var p = Acolyte(env, out var client);
        env.Learn(p, SkillIds.AL_TELEPORT, 1);
        p.Character.Sp = 0;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_TELEPORT, 1, p.Id)));
        env.Advance(1000);
        env.Run(() => WarpMenu.Select(env.Map, p, SkillIds.AL_TELEPORT, "Random"));
        Assert.Single(client.Of<ZcWarplist>());
        Assert.Equal(0, p.Character.Sp);
        Assert.Equal(0, p.SkillState.MenuSkillId); // flown, not refused
    }

    [Fact]
    public void TeleportLevelOneOnlyOffersRandom()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        env.Learn(p, SkillIds.AL_TELEPORT, 1);
        env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_TELEPORT, 1, p.Id));
        env.Advance(1000);
        Assert.Equal("Random", WarpMenu.MapName(client.Of<ZcWarplist>().Single().Maps.Single().Map));
    }

    [Fact]
    public void MemoNeedsWarpPortalLevelTwoAndKeepsOneSlotPerMap()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        Assert.False(env.Run(() => WarpMenu.Memo(env.Map, p, -1)));
        Assert.Equal(WarpMenu.MemoNotLearned, client.Of<ZcAckRememberWarppoint>().Last().Type);
        env.Learn(p, SkillIds.AL_WARP, 1);
        Assert.False(env.Run(() => WarpMenu.Memo(env.Map, p, -1)));
        Assert.Equal(WarpMenu.MemoLowLevel, client.Of<ZcAckRememberWarppoint>().Last().Type);
        env.Learn(p, SkillIds.AL_WARP, 4);
        p.SkillState.Memo[0].Map = "geffen";
        Assert.True(env.Run(() => WarpMenu.Memo(env.Map, p, -1)));
        Assert.Equal(WarpMenu.MemoSuccess, client.Of<ZcAckRememberWarppoint>().Last().Type);
        Assert.Equal(["test", "geffen", ""], p.SkillState.Memo.Select(m => m.Map));
        Assert.True(env.Run(() => WarpMenu.Memo(env.Map, p, -1))); // same map again: no second slot
        Assert.Equal(["test", "geffen", ""], p.SkillState.Memo.Select(m => m.Map));
        Assert.Equal((10, 10), (p.SkillState.Memo[0].X, p.SkillState.Memo[0].Y));
    }

    [Fact]
    public void WarpPortalListsTheSavePointAndMemosThenPlacesThePortal()
    {
        const int BlueGemstone = 717;
        var env = new SkillEnv();
        var p = Acolyte(env, out var client);
        env.Learn(p, SkillIds.AL_WARP, 4);
        p.SkillState.Memo[0].Map = "geffen";
        p.SkillState.Memo[0].X = 120;
        p.SkillState.Memo[0].Y = 60;
        p.Inventory.Add(new InventoryItem { Index = 2, NameId = BlueGemstone, Amount = 2 });

        Assert.True(env.Run(() => UnitSkill.RequestPos(env.Map, p, SkillIds.AL_WARP, 4, 12, 10)));
        env.Advance(3000);
        var list = client.Of<ZcWarplist>().Single();
        Assert.Equal(["prontera", "geffen"], list.Maps.Select(m => WarpMenu.MapName(m.Map)));
        Assert.Equal(500 - 26, p.Character.Sp); // SP at castend_pos
        Assert.Equal(2, p.Inventory.Single().Amount); // the gem waits for the choice (SKILL_NOCONSUME_REQ)
        Assert.Equal((12 << 16) | 10, p.SkillState.MenuSkillVal);

        ((Dictionary<string, MapCells>)env.Data.Maps)["geffen"] = env.Map.Cells; // map_mapname2mapid finds it
        env.Run(() => WarpMenu.Select(env.Map, p, SkillIds.AL_WARP, "geffen"));
        Assert.Equal(1, p.Inventory.Single().Amount);
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == SkillIds.AL_WARP);
        Assert.Equal(SkillUnits.UntWarpActive, g.UnitId);
        Assert.Equal("geffen", g.WarpMap);
        Assert.Equal((120 << 16) | 60, g.Val2);
        Assert.Equal((4 + 6) << 16, g.Val1); // 10 uses, not working
        Assert.Equal(0, p.SkillState.MenuSkillId);

        env.Advance(2100); // opens after 2 s
        Assert.Equal(SkillUnits.UntWarpWaiting, g.UnitId);
        Assert.Contains(client.Of<ZcSpriteChange2>(), s => s.Val == SkillUnits.UntWarpWaiting);
        env.Advance(25_000); // level 4 lasts 25 s from the cast
        Assert.Empty(SkillUnits.Groups(env.Map));
    }

    [Fact]
    public void WarpPortalRefusesAMapThatIsNotInTheList()
    {
        var env = new SkillEnv();
        var p = Acolyte(env, out _);
        env.Learn(p, SkillIds.AL_WARP, 2);
        p.Inventory.Add(new InventoryItem { Index = 2, NameId = 717, Amount = 1 });
        env.Run(() => UnitSkill.RequestPos(env.Map, p, SkillIds.AL_WARP, 2, 12, 10));
        env.Advance(3000);
        ((Dictionary<string, MapCells>)env.Data.Maps)["geffen"] = env.Map.Cells; // the map exists, it is just not offered
        env.Run(() => WarpMenu.Select(env.Map, p, SkillIds.AL_WARP, "geffen"));
        Assert.Empty(SkillUnits.Groups(env.Map));
        Assert.Equal(1, p.Inventory.Single().Amount);
        Assert.Equal(0, p.SkillState.MenuSkillId);
    }
}
