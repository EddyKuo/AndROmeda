using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>Ranger skills (Skills/RangerSkills.cs).</summary>
public sealed class RangerSkillTests
{
    private static BattleUnit Side(Unit u, int level) => new(u, BlType.Pc, new StatusData(), level, 0, 0, 1, 1);

    [Theory]
    [InlineData(RangerSkills.RA_AIMEDBOLT, 5, 99, 600)]    // 500 + 20 * 5
    [InlineData(RangerSkills.RA_AIMEDBOLT, 5, 150, 900)]   // 600 * 150 / 100 (RE_LVL_DMOD)
    [InlineData(RangerSkills.RA_ARROWSTORM, 10, 99, 2000)] // 200 + 180 * 10
    [InlineData(RangerSkills.RA_WUGBITE, 5, 99, 1500)]     // 100 + 300 + 200 * 5 + 100
    [InlineData(RangerSkills.RA_WUGSTRIKE, 5, 99, 1000)]   // 200 * 5
    [InlineData(RangerSkills.RA_SENSITIVEKEEN, 5, 99, 350)] // 100 + 50 * 5
    public void Ratios(int skillId, int lv, int baseLv, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4012, baseLv: baseLv);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, baseLv), Side(p, baseLv), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void FearBreezeRaisesAimedBolt()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4012, baseLv: 99);
        var fear = env.Data.StatusChanges.IdOf("FEARBREEZE");
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, fear, 100, 5, 60000));
        Assert.True(p.Sc.Has(fear));
        var ratio = 100;
        SkillImpls.Get(RangerSkills.RA_AIMEDBOLT)!.CalculateSkillRatio(Side(p, 99), Side(p, 99), 5, ref ratio, 0);
        Assert.Equal(800 + 35 * 5, ratio);
    }

    [Fact]
    public void WargMasteryAndRiderSwapTheOptions()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4012, baseLv: 99);
        var mastery = SkillImpls.Get(RangerSkills.RA_WUGMASTERY)!;
        var rider = SkillImpls.Get(RangerSkills.RA_WUGRIDER)!;
        env.Run(() => rider.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.False(RangerSkills.IsRidingWug(p)); // no warg yet
        env.Run(() => mastery.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(RangerSkills.IsWug(p));
        env.Run(() => rider.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(RangerSkills.IsRidingWug(p));
        Assert.False(RangerSkills.IsWug(p));
        env.Run(() => rider.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(RangerSkills.IsWug(p));
        env.Run(() => mastery.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.False(RangerSkills.IsWug(p));
    }

    [Fact]
    public void SensitiveKeenOnlyHitsHiddenUnitsAndTakesTrapsApart()
    {
        var env = new SkillEnv();
        var ranger = env.AddPlayer(10, 10, out _, job: 4012, baseLv: 99);
        var hunter = HunterSkillTests.Hunter(env, 20, 20, out _);
        env.Run(() => SkillImpls.Get(SkillIds.HT_LANDMINE)!.CastEndPos2(env.Map, hunter, 11, 11, 5, env.Clock.NowMs, 0));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.HT_LANDMINE);
        var seen = env.AddMob("PORING", 12, 10);
        var hidden = env.AddMob("PORING", 9, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, hidden, hidden, Sc.Hiding, 100, 10, 60000));
        var hp = (Combat.Hp(seen), Combat.Hp(hidden));
        env.Run(() => SkillImpls.Get(RangerSkills.RA_SENSITIVEKEEN)!.CastEndNoDamageId(env.Map, ranger, ranger, 5, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.Equal(hp.Item1, Combat.Hp(seen));
        Assert.True(hidden.IsDead || Combat.Hp(hidden) < hp.Item2);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.HT_LANDMINE);
    }

    /// <summary>
    /// skill.cpp:349-360: AlterRangeResearchTrap adds rt_range[RA_RESEARCHTRAP] (5 at level 10) to Cluster Bomb's
    /// range 3; Magenta Trap has no such flag and stays at 3. Found by the M6-3 trap comparison: rAthena placed a
    /// Cluster Bomb 3,3 cells away that ro_server refused once the client's circular distance was checked.
    /// </summary>
    [Fact]
    public void ResearchTrapLengthensTheTrapRange()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        Assert.Equal(8, SkillTree.Range2(p, env.Data.Skills.Get(RangerSkills.RA_CLUSTERBOMB)!, 5, env.Data));
        Assert.Equal(3, SkillTree.Range2(p, env.Data.Skills.Get(2249 /* RA_MAGENTATRAP */)!, 1, env.Data));
    }

    private static Player Ranger(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 4056 /* JOB_RANGER */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['A', 'C', '_', ..] or ['H', 'T', '_', ..] or ['S', 'N', '_', ..] or ['R', 'A', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(10, SkillTree.Check(p, RangerSkills.RA_RESEARCHTRAP));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static void Place(SkillEnv env, Unit src, int skillId, int lv, int x, int y) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndPos2(env.Map, src, x, y, lv, env.Clock.NowMs, 0));

    private static SkillUnitGroup GroupOf(SkillEnv env, int skillId) => SkillUnits.Groups(env.Map).Single(g => g.SkillId == skillId);

    [Theory]
    [InlineData(RangerSkills.RA_CLUSTERBOMB, SkillUnits.UntClusterBomb)]
    [InlineData(RangerSkills.RA_FIRINGTRAP, SkillUnits.UntFiringTrap)]
    [InlineData(RangerSkills.RA_ICEBOUNDTRAP, SkillUnits.UntIceboundTrap)]
    public void DamageTrapsHitTheMonsterThatStepsOnThem(int skillId, int unitId)
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 14, 10);
        Place(env, p, skillId, 5, 14, 10);
        Assert.Equal(unitId, GroupOf(env, skillId).UnitId);
        Assert.Equal(7940, GroupOf(env, skillId).ItemId); // Special_Alloy_Trap
        var hp = Combat.Hp(mob);
        env.Advance(300);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.TargetId == (uint)mob.Id && n.SkillId == skillId);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
        // a Firing Trap goes at once (limit 0); the others stay a moment as used traps
        if (skillId == RangerSkills.RA_FIRINGTRAP) Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == skillId);
        else Assert.Equal(SkillUnits.UntUsedTraps, GroupOf(env, skillId).UnitId);
    }

    [Fact]
    public void ATrapDoesNotGoOffUnderItsRanger()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 14, 10, out _);
        Place(env, p, RangerSkills.RA_CLUSTERBOMB, 5, 14, 10);
        env.Advance(300);
        Assert.Equal(SkillUnits.UntClusterBomb, GroupOf(env, RangerSkills.RA_CLUSTERBOMB).UnitId);
    }

    [Fact]
    public void MagentaTrapGivesMonstersItsElementButNotPlayers()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        var mob = env.AddMob("PORING", 14, 10);
        Assert.NotEqual(3, mob.Status.DefEle);
        Place(env, p, RangerSkills.RA_MAGENTATRAP, 1, 14, 10);
        env.Advance(300);
        Assert.Equal(3, mob.Status.DefEle); // ELE_FIRE
        Assert.Equal(1, mob.Status.EleLv);
        Assert.Equal(SkillUnits.UntUsedTraps, GroupOf(env, RangerSkills.RA_MAGENTATRAP).UnitId);
    }

    [Fact]
    public void ElectricShockerHoldsTheMonsterOnTheTrapAndDrainsSp()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 14, 10);
        Place(env, p, RangerSkills.RA_ELECTRICSHOCKER, 5, 15, 10); // the unit covers one cell around it
        env.Advance(300);
        Assert.True(mob.Sc.Has(RangerSc.ElectricShocker));
        Assert.Equal((15, 10), (mob.X, mob.Y));
        Assert.Equal(1, mob.Sc.CantMove);
    }

    [Fact]
    public void DetonatorSetsOffTheRangersOwnTraps()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 20, 12);
        Place(env, p, RangerSkills.RA_CLUSTERBOMB, 5, 20, 10); // out of the monster's reach: range 1
        env.Advance(300);
        Assert.Equal(SkillUnits.UntClusterBomb, GroupOf(env, RangerSkills.RA_CLUSTERBOMB).UnitId);
        var hp = Combat.Hp(mob);
        Place(env, p, RangerSkills.RA_DETONATOR, 1, 20, 10);
        env.Advance(300);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead); // the bomb's splash is 3
        Assert.Equal(SkillUnits.UntUsedTraps, GroupOf(env, RangerSkills.RA_CLUSTERBOMB).UnitId);
    }

    // skill_detonator splashes Claymore / Firing / Icebound traps over BL_SKILL too (skill.cpp:11157-11160), and
    // skill_trap_splash's UNT_CLAYMORETRAP case turns the traps it reaches into used traps (11432-11456).
    [Fact]
    public void ADetonatedClaymoreUsesUpTheTrapsNextToIt()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        Place(env, p, SkillIds.HT_CLAYMORETRAP, 5, 20, 10);
        Place(env, p, SkillIds.HT_LANDMINE, 5, 21, 10);
        Place(env, p, SkillIds.HT_ANKLESNARE, 5, 30, 10); // out of the splash
        env.Advance(300);
        Place(env, p, RangerSkills.RA_DETONATOR, 1, 20, 10);
        env.Advance(100);
        Assert.Equal(SkillUnits.UntUsedTraps, GroupOf(env, SkillIds.HT_CLAYMORETRAP).UnitId);
        Assert.Equal(SkillUnits.UntUsedTraps, GroupOf(env, SkillIds.HT_LANDMINE).UnitId);
        Assert.NotEqual(SkillUnits.UntUsedTraps, GroupOf(env, SkillIds.HT_ANKLESNARE).UnitId);
    }

    [Fact]
    public void AnUnusedRangerTrapTurnsBackIntoItsItem()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        Place(env, p, RangerSkills.RA_COBALTTRAP, 1, 14, 10);
        env.Advance(GroupOf(env, RangerSkills.RA_COBALTTRAP).Limit + 200);
        Assert.Empty(SkillUnits.Groups(env.Map));
        var item = Assert.Single(env.Run(() => env.Map.Units.OfType<FloorItem>().ToList()));
        Assert.Equal(7940, item.Item.NameId);
    }

    [Fact]
    public void CamouflageNeedsAWallUnderLevelThreeAndBuildsUpEachSecond()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        env.Learn(p, RangerSkills.RA_CAMOUFLAGE, 2);
        env.Run(() => SkillImpls.Get(RangerSkills.RA_CAMOUFLAGE)!.CastEndNoDamageId(env.Map, p, p, 2, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(RangerSc.Camouflage)); // open ground
        env.Learn(p, RangerSkills.RA_CAMOUFLAGE, 5);
        env.Run(() => SkillImpls.Get(RangerSkills.RA_CAMOUFLAGE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(RangerSc.Camouflage));
        Assert.False(RangerSkills.CamouflageBlocksMove(p)); // level 3 and up can walk
        env.Advance(3100);
        Assert.Equal(3, p.Sc.Get(RangerSc.Camouflage)!.Val3);
        Assert.Equal(3, RangerSkills.CamouflageSeconds(p));
        Assert.Equal(100 - 15, RangerSkills.CamouflageDef(p.Sc, 100));
        Assert.Equal(0, RangerSkills.CamouflageSlow(p.Sc)); // 25 * (5 - 5)
        env.Run(() => RangerSkills.EndCamouflageOnSkill(env.Map, p, RangerSkills.RA_AIMEDBOLT));
        Assert.False(p.Sc.Has(RangerSc.Camouflage));
    }

    [Fact]
    public void LowCamouflageNextToAWallStopsWalking()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 0, 10, out _); // x -1 is off the map: a wall next to the ranger
        env.Learn(p, RangerSkills.RA_CAMOUFLAGE, 1);
        env.Run(() => SkillImpls.Get(RangerSkills.RA_CAMOUFLAGE)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(RangerSc.Camouflage));
        Assert.True(RangerSkills.CamouflageBlocksMove(p));
        Assert.False(env.Run(() => env.Map.WalkTo(p, 5, 10)));
    }

    [Fact]
    public void WargDashRunsUntilBlockedThenHitsAround()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        env.Learn(p, RangerSkills.RA_WUGDASH, 1);
        p.Character.Option |= UnitOption.OptionWugRider;
        var (dx, dy) = (World.PathSearchPort.DirX[(int)p.Dir], World.PathSearchPort.DirY[(int)p.Dir]);
        var mob = env.AddMob("GOLEM", 10 + 6 * dx, 10 + 6 * dy);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(RangerSkills.RA_WUGDASH)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(RangerSkills.IsRunning(p));
        env.Advance(5000);
        Assert.False(RangerSkills.IsRunning(p));
        Assert.Equal((10 + 5 * dx, 10 + 5 * dy), (p.X, p.Y)); // stopped in front of the monster
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
    }

    [Fact]
    public void WargDashNeedsTheWarg()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        Assert.False(env.Run(() => SkillImpls.Get(RangerSkills.RA_WUGDASH)!.CheckCastBegin(env.Map, p, 1)));
    }

    [Fact]
    public void RidingWargStrikeDashesNextToTheTarget()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        p.Character.Option |= UnitOption.OptionWugRider;
        var mob = env.AddMob("GOLEM", 16, 10);
        env.Run(() => SkillImpls.Get(RangerSkills.RA_WUGSTRIKE)!.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.Equal((15, 10), (p.X, p.Y));
    }

    private sealed class FixedRandom(int value) : IBattleRandom
    {
        public int Next(int n) => Math.Min(value, n - 1);
    }

    [Theory]
    [InlineData(5, 0, 5)]
    [InlineData(5, 5, 4)]
    [InlineData(3, 8, 3)]
    [InlineData(1, 12, 2)]
    [InlineData(5, 50, 1)]
    public void FearBreezeShootsMoreArrows(int lv, int roll, int div)
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out _);
        var arrow = new InventoryItem { Index = 0, NameId = 1750 /* Arrow */, Amount = 100, Identify = true, Equip = (uint)EquipPos.Ammo };
        p.Inventory.Add(arrow);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RangerSc.FearBreeze, 100, lv, 60000));
        Assert.Equal(div, RangerSkills.FearBreezeDiv(p, 11 /* W_BOW */, new FixedRandom(roll)));
        Assert.Equal(1, RangerSkills.FearBreezeDiv(p, 1 /* W_DAGGER */, new FixedRandom(roll)));
        env.Run(() => RangerSkills.ConsumeFearBreezeArrows(env.Map, p));
        Assert.Equal(100 - (div - 1), arrow.Amount);
    }

    // status_get_sc_def: the third-job debuffs resist by time (status.cpp:9790-9857); Confusion in RENEWAL (9765-9774)
    [Fact]
    public void ThirdJobDebuffsAreShortenedByTheTargetsStats()
    {
        var env = new SkillEnv();
        var src = env.AddPlayer(10, 10, out _, baseLv: 99);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var st = mob.Status;
        long Def(int type, long tick) =>
            env.Run(() => StatusChange.ScDef(env.Map, src, mob, type, 10000, tick, ScStart.NoRateDef, env.Data.StatusChanges.Get(type)));
        Assert.Equal(20_000 - (st.Vit + st.Agi) * 70, Def(RangerSc.ElectricShocker, 20_000));
        Assert.Equal(Math.Max(20_000 - (st.Vit + st.Dex) * 50, 10_000), Def(RangerSc.Freezing, 20_000)); // MinDuration 10000
        Assert.Equal(20_000 - 30 * st.Int, Def(KagerouOboroSc.Kyougaku, 20_000));
        var cDef = st.Luk * 100 - (int)Math.Pow(Math.Max(0, 99 - mob.Level), 2) / 5 * 100;
        var cExpected = 20_000 - 20_000 * Math.Clamp(cDef, 0, 10000) / 10000 + 2000;
        Assert.Equal(cExpected, Def(Sc.Confusion, 20_000));
    }
}
