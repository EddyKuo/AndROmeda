using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>Mechanic skills (Skills/MechanicSkills.cs).</summary>
public sealed class MechanicSkillTests
{
    private const short JobMechanic = 4058;

    private static BattleUnit Side(Unit u, int level) => new(u, BlType.Pc, new StatusData(), level, 0, 0, 1, 1);

    private static Player Mado(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobMechanic, baseLv: 99);
        p.Character.Option |= UnitOption.OptionMadogear;
        return p;
    }

    [Theory]
    [InlineData(MechanicSkills.NC_BOOSTKNUCKLE, 5, 99, 1300)] // 260 * 5
    [InlineData(MechanicSkills.NC_VULCANARM, 3, 99, 690)]    // 230 * 3
    [InlineData(MechanicSkills.NC_ARMSCANNON, 3, 99, 1450)]  // 400 + 350 * 3
    [InlineData(MechanicSkills.NC_ARMSCANNON, 3, 150, 2175)] // 1450 * 150 / 100 (RE_LVL_DMOD)
    [InlineData(MechanicSkills.NC_AXETORNADO, 5, 99, 1100)]  // 200 + 180 * 5
    [InlineData(MechanicSkills.NC_POWERSWING, 5, 99, 800)]   // 300 + 100 * 5
    public void Ratios(int skillId, int lv, int baseLv, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobMechanic, baseLv: baseLv);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, baseLv), Side(p, baseLv), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void MadoRulesAtCastBegin()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobMechanic, baseLv: 99);
        var vulcan = env.Data.Skills.Get(MechanicSkills.NC_VULCANARM)!;
        var bash = env.Data.Skills.Get(SkillIds.SM_BASH)!;
        Assert.False(MechanicSkills.CheckCastBegin(p, vulcan)); // ST_MADO without a Mado Gear
        Assert.True(MechanicSkills.CheckCastBegin(p, bash));
        p.Character.Option |= UnitOption.OptionMadogear;
        Assert.True(MechanicSkills.CheckCastBegin(p, vulcan));
        Assert.False(MechanicSkills.CheckCastBegin(p, bash)); // not AllowOnMado
    }

    [Fact]
    public void DeviceRequirementsAreParsed()
    {
        var env = new SkillEnv();
        var shape = env.Data.Skills.Get(MechanicSkills.NC_SHAPESHIFT)!;
        Assert.Contains(env.Data.Items.Get("Shape_Shifter")!.Id, shape.Require.EqItem);
        Assert.Equal((env.Data.Items.Get("Magic_Gear_Fuel")!.Id, 2), MechanicSkills.LastItemCost(shape));
        Assert.Null(MechanicSkills.LastItemCost(env.Data.Skills.Get(MechanicSkills.NC_VULCANARM)!));
    }

    [Fact]
    public void HitsHeatTheMadoGear()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        env.Run(() => MechanicSkills.HeatOnDamage(p, 3)); // fire
        Assert.Equal(3, p.Sc.Get(MechanicSc.OverheatLimitPoint)!.Val1);
        env.Run(() => MechanicSkills.HeatOnDamage(p, 0));
        Assert.Equal(4, p.Sc.Get(MechanicSc.OverheatLimitPoint)!.Val1);
        var walker = env.AddPlayer(12, 12, out _, job: JobMechanic, baseLv: 99);
        env.Run(() => MechanicSkills.HeatOnDamage(walker, 3));
        Assert.False(walker.Sc.Has(MechanicSc.OverheatLimitPoint)); // no Mado Gear, no heat
    }

    [Fact]
    public void OverheatPastTheLimitBurnsHp()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        env.Run(() => MechanicSkills.Overheat(env.Map, p, 200)); // above 150 without Mainframe
        env.Advance(3000);
        Assert.True(p.Sc.Has(MechanicSc.Overheat));
        var hp = Combat.Hp(p);
        env.Advance(3000);
        Assert.True(Combat.Hp(p) < hp);
        env.Run(() => MechanicSkills.Overheat(env.Map, p, -1000)); // cooling device
        Assert.False(p.Sc.Has(MechanicSc.OverheatLimitPoint));
        Assert.False(p.Sc.Has(MechanicSc.Overheat));
    }

    [Fact]
    public void MadoSpeedFollowsTheLicence()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        Assert.Equal(225, MechanicSkills.MadoSpeed(p, 150)); // licence 0: +50 %
        p.Skills[MechanicSkills.NC_MADOLICENCE] = 5;
        Assert.Equal(113, MechanicSkills.MadoSpeed(p, 150)); // -25 %
        p.Character.Option &= ~UnitOption.OptionMadogear;
        Assert.Equal(0, MechanicSkills.MadoSpeed(p, 150));
    }

    [Fact]
    public void NeutralBarrierTogglesItsField()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        var friend = env.AddPlayer(11, 10, out _, job: JobMechanic, baseLv: 99);
        var barrier = SkillImpls.Get(MechanicSkills.NC_NEUTRALBARRIER)!;
        env.Run(() => barrier.CastEndPos2(env.Map, p, p.X, p.Y, 3, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(MechanicSc.NeutralBarrierMaster));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == MechanicSkills.NC_NEUTRALBARRIER);
        env.Advance(500);
        Assert.True(friend.Sc.Has(MechanicSc.NeutralBarrier));
        env.Run(() => barrier.CastEndPos2(env.Map, p, p.X, p.Y, 3, env.Clock.NowMs, 0));
        Assert.True(barrier.SkipConsume(p)); // turning it off is free
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == MechanicSkills.NC_NEUTRALBARRIER);
        Assert.False(p.Sc.Has(MechanicSc.NeutralBarrierMaster));
        Assert.False(friend.Sc.Has(MechanicSc.NeutralBarrier));
    }

    [Fact]
    public void AnalyzeLowersDefence()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        var def = Combat.StatusOf(mob).Def;
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, MechanicSc.Analyze, 100, 3, 20000));
        Assert.True(mob.Sc.Has(MechanicSc.Analyze));
        Assert.Equal(def - def * 42 / 100, Combat.StatusOf(mob).Def);
    }

    [Theory]
    [InlineData(3, 6, 10 * 5 + 15 * 5 + 5 * 10)] // fire target, axe: Research Fire/Earth 5, Mado Licence 5, Training Axe 10
    [InlineData(0, 8, 15 * 5 + 4 * 10)]          // neutral target, mace
    [InlineData(0, 1, 15 * 5)]                   // a dagger: only the licence
    public void MechanicPassivesAddMasteryAtk(int targetEle, int weapon, int expected)
    {
        var levels = new Dictionary<int, int> { [MechanicSkills.NC_RESEARCHFE] = 5, [MechanicSkills.NC_MADOLICENCE] = 5, [MechanicSkills.NC_TRAININGAXE] = 10 };
        Assert.Equal(expected, MechanicSkills.Mastery(id => levels.GetValueOrDefault(id), targetEle, weapon));
    }

    [Fact]
    public void ShapeShiftChangesTheElement()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobMechanic, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MechanicSc.ShapeShift, 100, 3, 60000));
        Assert.Equal(4, MechanicSkills.ShapeShiftElement(p.Sc)); // level 3: ELE_WIND (status.cpp:11926-11933)
        Assert.Equal(4, Combat.StatusOf(p).DefEle);
        Assert.Equal(1, Combat.StatusOf(p).EleLv);
    }

    [Fact]
    public void StealthFieldHidesFromNormalMonsters()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobMechanic, baseLv: 99);
        var mob = env.AddMob("PORING", 12, 10);
        Assert.True(Combat.CheckVisibility(mob, p));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MechanicSc.StealthField, 100, 1, 60000));
        Assert.False(Combat.CheckVisibility(mob, p)); // status.cpp:2327
        Assert.True(MechanicSkills.StealthHides(mob, p, skillTargeted: true));
    }

    [Fact]
    public void SilverSniperIsSummonedAndDisjointKillsIt()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobMechanic, baseLv: 99);
        env.Run(() => SkillImpls.Get(MechanicSkills.NC_SILVERSNIPER)!.CastEndPos2(env.Map, p, 12, 10, 5, env.Clock.NowMs, 0));
        var sniper = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.Data.Id == MechanicSkills.MobIdSilverSniper));
        Assert.Equal(p.Id, sniper.MasterId);
        Assert.Equal(MobAiType.Faw, sniper.SpecialAi);
        Assert.Equal(1000 * 5 + Combat.Hp(p) / 3 + 99 * 12, sniper.Status.MaxHp); // status.cpp:2952-2962
        Assert.Equal(200 * 5, sniper.Status.Batk);
        env.Run(() => SkillImpls.Get(MechanicSkills.NC_DISJOINT)!.CastEndNoDamageId(env.Map, p, sniper, 1, env.Clock.NowMs, 0));
        Assert.True(sniper.IsDead);
    }

    [Fact]
    public void SilverSniperKeepsItsAggressiveModeAndShootsNearbyMonsters()
    {
        // rathena's slave SC_MODECHANGE fails on a fresh spawn (status.cpp:2840-2841, 10173), so the sniper keeps
        // mob_db Ai 10 (MD_AGGRESSIVE|MD_CANATTACK) and attacks monsters in range with nobody attacking
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobMechanic, baseLv: 99);
        var mob = env.AddMob("RODA_FROG", 14, 10);
        env.Run(() => SkillImpls.Get(MechanicSkills.NC_SILVERSNIPER)!.CastEndPos2(env.Map, p, 12, 10, 5, env.Clock.NowMs, 0));
        var sniper = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.Data.Id == MechanicSkills.MobIdSilverSniper));
        Assert.True((sniper.Mode & MobMode.Aggressive) != 0);
        var hp0 = env.Run(() => Combat.Hp(mob));
        for (var i = 0; i < 30; i++) { env.Advance(200); env.Run(() => MobAi.SubHard(env.Map, sniper, env.Clock.NowMs)); }
        Assert.True(env.Run(() => mob.IsDead || Combat.Hp(mob) < hp0));
    }

    [Fact]
    public void MagicDecoyUsesThePickedStone()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobMechanic, baseLv: 99);
        p.Inventory.Add(new Items.InventoryItem { Index = 0, NameId = 6361 /* Indigo_Pts */, Amount = 2, Identify = true });
        env.Run(() => SkillImpls.Get(MechanicSkills.NC_MAGICDECOY)!.CastEndPos2(env.Map, p, 13, 10, 3, env.Clock.NowMs, 0));
        Assert.Equal(MechanicSkills.NC_MAGICDECOY, p.SkillState.MenuSkillId);
        env.Run(() => SageSkills.SelectArrow(env.Map, p, 6361));
        var decoy = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.Data.Id == MechanicSkills.MobIdMagicDecoyWater));
        Assert.Equal((13, 10), (decoy.X, decoy.Y));
        Assert.Equal(250 + 50 * 3, decoy.Status.MatkMin);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == 6361).Amount);
    }

    [Fact]
    public void MagmaEruptionSlamsThenErupts()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 13, 10);
        var ratio = 100;
        SkillImpls.Get(MechanicSkills.NC_MAGMA_ERUPTION)!.CalculateSkillRatio(Side(p, 99), Side(mob, 99), 5, ref ratio, 0);
        Assert.Equal(100 + 350 + 250, ratio);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(MechanicSkills.NC_MAGMA_ERUPTION)!.CastEndPos2(env.Map, p, 13, 10, 5, env.Clock.NowMs, 0));
        env.Advance(300);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp); // the slam
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == MechanicSkills.NC_MAGMA_ERUPTION);
        env.Advance(Combat.StatusOf(p).Amotion * 2 + 200);
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == MechanicSkills.NC_MAGMA_ERUPTION); // skill.cpp:3941-3944
    }

    [Fact]
    public void MagmaEruptionUnitHitsTwiceForFixedDamage()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 15, 15);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillUnits.Place(env.Map, p, MechanicSkills.NC_MAGMA_ERUPTION, 1, 15, 15, env.Clock.NowMs));
        env.Advance(1200); // the first interval (500 ms), then the attack motion
        var lost = hp - Combat.Hp(mob);
        Assert.True(mob.IsDead || lost >= 2 * 1000 * 50 / 100); // two misc hits of 800 + 200 * 1 (before the target's resistances)
    }

    [Fact]
    public void NeutralBarrierMakesRangedMiscHitsMiss()
    {
        var env = new SkillEnv();
        var t = env.AddPlayer(11, 10, out _);
        env.Run(() => StatusChange.Start(env.Map, t, t, MechanicSc.NeutralBarrier, 10000, 1, 0, 0, 0, 10_000, ScStart.NoIcon));
        long dmg = 500;
        Assert.True(StatusDamage.Block(t, 0x40 | 0x04 /* BF_LONG|BF_MISC */, ref dmg, 0)); // battle.cpp:1562-1568
        dmg = 500;
        Assert.False(StatusDamage.Block(t, 0x10 | 0x04 /* BF_SHORT|BF_MISC */, ref dmg, 0));
        dmg = 500;
        Assert.False(StatusDamage.Block(t, 0x40 | 0x02 /* BF_LONG|BF_MAGIC */, ref dmg, 0));
    }

    [Fact]
    public void BarrierComesBackAfterAWarpOnTheSameMap()
    {
        var env = new SkillEnv();
        var p = Mado(env, 10, 10);
        var barrier = SkillImpls.Get(MechanicSkills.NC_NEUTRALBARRIER)!;
        env.Run(() => barrier.CastEndPos2(env.Map, p, p.X, p.Y, 3, env.Clock.NowMs, 0));
        env.Run(() => { SkillUsave.BeforeWarp(p, sameMap: true); env.Map.Remove(p, VanishType.Teleport); });
        Assert.False(p.Sc.Has(MechanicSc.NeutralBarrierMaster)); // RemoveOnChangeMap
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), x => x.SkillId == MechanicSkills.NC_NEUTRALBARRIER);
        env.Run(() => { env.Map.Add(p); env.Map.MoveBlock(p, 20, 20); SkillUsave.LoadEnd(env.Map, p); });
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == MechanicSkills.NC_NEUTRALBARRIER);
        Assert.Equal(3, g.SkillLv);
        Assert.Equal(g.GroupId, p.Sc.Get(MechanicSc.NeutralBarrierMaster)!.Val2);
        Assert.Contains(g.Units, u => u.X == 20 && u.Y == 20);
        // a second load end has nothing saved; a warp to another map saves nothing
        env.Run(() => SkillUsave.LoadEnd(env.Map, p));
        Assert.Single(SkillUnits.Groups(env.Map), x => x.SkillId == MechanicSkills.NC_NEUTRALBARRIER);
        env.Run(() => { SkillUsave.BeforeWarp(p, sameMap: false); env.Map.Remove(p, VanishType.Teleport); });
        env.Run(() => { env.Map.Add(p); SkillUsave.LoadEnd(env.Map, p); });
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), x => x.SkillId == MechanicSkills.NC_NEUTRALBARRIER);
    }
}
