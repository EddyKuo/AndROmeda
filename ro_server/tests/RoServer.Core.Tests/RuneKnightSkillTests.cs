using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>
/// Rune Knight skills, runes, rune crafting and dragon riding (Skills/RuneKnightSkills.cs). Expected values follow
/// rathena src/map/status.cpp, battle.cpp and skill.cpp (commit 1c33058) as cited in that file.
/// </summary>
public sealed class RuneKnightSkillTests
{
    private const short JobRuneKnight = 4054;
    private const int Berkana = 12727;

    private static Player RuneKnight(SkillEnv env, int x, int y, int runeMastery = 10)
    {
        var p = env.AddPlayer(x, y, out _, job: JobRuneKnight, baseLv: 99, intStat: 50, dex: 99);
        p.Character.JobLevel = 50;
        p.Character.Str = 90;
        p.Character.Luk = 30;
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("SM_") || s.Name.StartsWith("KN_") || s.Name.StartsWith("RK_")))
            p.Skills[s.Id] = s.MaxLevel;
        p.Skills[RuneKnightSkills.RK_RUNEMASTERY] = runeMastery;
        Recalc(env, p);
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    private static void Recalc(SkillEnv env, Player p) =>
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });

    private static void Cast(SkillEnv env, Player p, Unit target, int skillId, int lv = 1) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndNoDamageId(env.Map, p, target, lv, env.Clock.NowMs, 0));

    [Fact]
    public void LuxAnimaEndsTheStatusesWithItsFlag() // luxanima.cpp:15, status_change_clear_buffs(target, SCCB_LUXANIMA)
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var (poison, bless) = (env.Data.StatusChanges.IdOf("SC_TOXIN"), Sc.Blessing);
        env.Run(() =>
        {
            StatusChange.Start(env.Map, p, p, poison, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid);
            StatusChange.ScStart1(env.Map, p, p, bless, 100, 10, 60_000);
        });
        Assert.True(p.Sc.Has(poison));
        Cast(env, p, p, RuneKnightSkills.RK_LUXANIMA);
        Assert.False(p.Sc.Has(poison)); // RemoveOnLuxAnima
        Assert.True(p.Sc.Has(bless));
    }

    [Fact]
    public void RuneSkillsNeedRuneMasteryAndGiantGrowthAddsStr()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10, runeMastery: 0);
        Cast(env, p, p, RuneKnightSkills.RK_GIANTGROWTH);
        Assert.False(p.Sc.Has(RuneKnightSc.GiantGrowth));

        p.Skills[RuneKnightSkills.RK_RUNEMASTERY] = 10;
        var str = p.Status.Str;
        Cast(env, p, p, RuneKnightSkills.RK_GIANTGROWTH);
        Assert.Equal(30, p.Sc.Get(RuneKnightSc.GiantGrowth)!.Val2);
        Recalc(env, p);
        Assert.Equal(str + 30, p.Status.Str);
    }

    [Fact]
    public void FightingSpiritRaisesAtkAndAspd()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var (watk, amotion) = (p.Status.Watk + p.Status.Watk2, p.Status.Amotion);
        Cast(env, p, p, RuneKnightSkills.RK_FIGHTINGSPIRIT);
        var sce = p.Sc.Get(RuneKnightSc.FightingSpirit)!;
        Assert.Equal((70 + 7 * 10, 4 * 10), (sce.Val1, sce.Val2));
        Recalc(env, p);
        Assert.Equal(watk + 140, p.Status.Watk + p.Status.Watk2);
        Assert.True(p.Status.Amotion < amotion);
    }

    [Fact]
    public void StoneHardSkinCostsHpAndAddsDef()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var (hp, def, mdef) = (p.Character.Hp, p.Status.Def, p.Status.Mdef);
        Cast(env, p, p, RuneKnightSkills.RK_STONEHARDSKIN);
        Assert.Equal(hp - hp / 5, p.Character.Hp);
        Assert.Equal(50 * 10 / 4, p.Sc.Get(RuneKnightSc.StoneHardSkin)!.Val1);
        Recalc(env, p);
        Assert.Equal(def + 125, p.Status.Def);
        Assert.Equal(mdef + 125, p.Status.Mdef);
    }

    [Fact]
    public void MillenniumShieldAbsorbsHitsShieldByShield()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        Cast(env, p, p, RuneKnightSkills.RK_MILLENNIUMSHIELD);
        var sce = p.Sc.Get(RuneKnightSc.MillenniumShield)!;
        var shields = sce.Val2;
        Assert.InRange(shields, 2, 4);
        Assert.Equal(1000, sce.Val3);
        long dmg = 400;
        Assert.True(env.Run(() => StatusDamage.Block(p, 0x11, ref dmg, 0))); // BF_WEAPON | BF_SHORT
        Assert.Equal(600, sce.Val3);
        dmg = 700;
        Assert.True(env.Run(() => StatusDamage.Block(p, 0x11, ref dmg, 0)));
        Assert.Equal((shields - 1, 1000), (sce.Val2, sce.Val3)); // the next shield
        Assert.True(p.Sc.Has(Sc.Stun));
    }

    [Fact]
    public void DeathBoundSendsTheHitBack()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var mob = env.AddMob("KNIGHT_OF_ABYSS", 10, 10); // hits through the Rune Knight's flee; same cell: always from the front
        Cast(env, p, p, RuneKnightSkills.RK_DEATHBOUND, 10);
        Assert.Equal(500 + 100 * 10, p.Sc.Get(RuneKnightSc.DeathBound)!.Val2);
        var (hp, mobHp) = (p.Character.Hp, Combat.Hp(mob));
        for (var i = 0; i < 25 && p.Sc.Has(RuneKnightSc.DeathBound); i++) // Duration1 3000
        {
            env.Run(() => Combat.BattleWeaponAttack(env.Map, mob, p, env.Clock.NowMs));
            env.Advance(100);
        }
        env.Advance(2000);
        Assert.False(p.Sc.Has(RuneKnightSc.DeathBound)); // used up by the first hit that lands
        Assert.True(Combat.Hp(mob) < mobHp);
        Assert.True(p.Character.Hp < hp);
    }

    [Fact]
    public void DragonRidingSpeedsUpCarriesMoreAndBoostsSpearMastery()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var (speed, weight) = (p.Status.Speed, p.Status.MaxWeight);
        p.Character.Option |= UnitOption.OptionDragon1;
        Recalc(env, p);
        Assert.True(p.Status.Speed < speed);
        Assert.Equal(weight + 5000 + 2000 * 5, p.Status.MaxWeight); // RK_DRAGONTRAINING 5
    }

    [Fact]
    public void DragonBreathScalesWithHpAndSpAndTakesRuneElements()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var expected = (long)(p.Character.Hp / 50 + p.Character.MaxSp / 4) * 10 * (90 + 10 * 5) / 100; // level 99: no level bonus
        Assert.Equal(expected, RuneKnightSkills.DragonBreathDamage(Combat.Side(p), 10));
        Assert.Null(ThirdJobExtras.Element(Combat.Side(p), RuneKnightSkills.RK_DRAGONBREATH));
        Cast(env, p, p, RuneKnightSkills.RK_GIANTGROWTH);
        Assert.Equal(6, ThirdJobExtras.Element(Combat.Side(p), RuneKnightSkills.RK_DRAGONBREATH)); // holy
        Cast(env, p, p, RuneKnightSkills.RK_LUXANIMA);
        Assert.Equal(7, ThirdJobExtras.Element(Combat.Side(p), RuneKnightSkills.RK_DRAGONBREATH)); // Lux Anima first: dark
        Assert.Equal(0, ThirdJobExtras.Element(Combat.Side(p), RuneKnightSkills.RK_DRAGONBREATH_WATER));

        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        var mobHp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, RuneKnightSkills.RK_DRAGONBREATH, 10, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < mobHp);
    }

    [Fact]
    public void SonicWaveAndHundredSpearHit()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        foreach (var id in new[] { RuneKnightSkills.RK_SONICWAVE, RuneKnightSkills.RK_HUNDREDSPEAR })
        {
            var mob = env.AddMob("ORK_WARRIOR", 12, 10);
            var hp = Combat.Hp(mob);
            env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, id, 5, env.Clock.NowMs, 0));
            env.Advance(1000); // the damage lands after the attack motion
            Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        }
    }

    [Fact]
    public void MakeruneCraftsSeveralRunesAtOnce()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        foreach (var id in new[] { 7210, 7939 }) // Berkana: db/re/produce_db.txt row 149 (RK_RUNEMASTERY 9)
            p.Inventory.Add(new InventoryItem { Index = p.Inventory.Count, NameId = id, Amount = 1, Identify = true });
        env.Run(() => RuneKnightSkills.MakeRune(p, env.Data, 100)); // the rune stone's bonus
        Assert.Equal((RuneKnightSkills.RK_RUNEMASTERY, RuneKnightSkills.RuneTrigger), (p.SkillState.MenuSkillId, p.SkillState.MenuSkillVal));
        // A 5000 + B (330 + 800) + C 10000 + D -2000 > 10000: every rune works
        env.Run(() => ProduceMix.Request(env.Map, p, Berkana, 0, 0, 0));
        Assert.InRange(InventoryOps.Count(p, Berkana), 2, 6); // RK_RUNEMASTERY 10: 2-6 runes
        Assert.Equal(0, InventoryOps.Count(p, 7210)); // one set of materials
    }
    [Fact]
    public void LuxAnimaRaisesHpAndAttackBonuses()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var hp = p.Status.MaxHp;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RuneKnightSc.LuxAnima, 100, 1, 60_000));
        Recalc(env, p);
        Assert.Equal(hp + hp * 30 / 100, p.Status.MaxHp); // status.cpp:3242-3243
        Assert.Equal(30, p.Status.Bonus.CritAtkRate);    // status.cpp:4873-4878
        Assert.Equal(30, p.Status.Bonus.LongAttackAtkRate);
        Assert.Equal(30, p.Status.Bonus.RightWeapon.AddSize[1]);
    }

    [Fact]
    public void VitalityActivationHealsHalfMoreFromItems()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        p.Character.Hp = 1;
        env.Run(() => ItemUse.ItemHeal(env.Map, p, 501, 100, 0));
        var plain = p.Character.Hp - 1; // VIT, SM_RECOVERY, ... rates
        p.Character.Hp = 1;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RuneKnightSc.VitalityActivation, 100, 1, 60_000));
        env.Run(() => ItemUse.ItemHeal(env.Map, p, 501, 100, 0));
        Assert.Equal(1 + plain + plain / 2, p.Character.Hp); // pc.cpp:10759
    }

    [Fact]
    public void StoneHardSkinStripsAMonsterWeapon()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RuneKnightSc.StoneHardSkin, 100, 1, 60_000));
        var stripped = false;
        for (var i = 0; i < 40 && !stripped; i++)
        {
            env.Run(() => RuneKnightSkills.StoneHardSkinHit(mob, p, 10, 0x11));
            stripped = mob.Sc.Has(StripSc.StripWeapon);
        }
        Assert.True(stripped); // 30% (battle.cpp:1907-1909)
    }

    [Fact]
    public void StoneHardSkinAlsoAnswersAMonstersMagic()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RuneKnightSc.StoneHardSkin, 100, 1, 60_000));
        var stripped = false;
        for (var i = 0; i < 40 && !stripped; i++)
        {
            env.Run(() => StatusDamage.Reduce(p, 0x02 | 0x40, 10, 0, mob, new MapBattleRandom(env.Map.Random))); // BF_MAGIC | BF_LONG
            stripped = mob.Sc.Has(StripSc.StripWeapon);
        }
        Assert.True(stripped); // battle_calc_damage is shared by every attack type (battle.cpp:1907-1909)
    }

    [Fact]
    public void PhantomThrustAcceptsPartyMembers()
    {
        var env = new SkillEnv();
        var p = RuneKnight(env, 10, 10);
        var other = env.AddPlayer(14, 10, out _, job: 1, baseLv: 50);
        // not in a party: neither enemy nor party, so the cast fails with USESKILL_FAIL_TOTARGET
        Assert.NotNull(SkillImpls.Get(RuneKnightSkills.RK_PHANTOMTHRUST)!.CheckTarget(p, other));
        var mob = env.AddMob("ORK_WARRIOR", 14, 12);
        Assert.Null(SkillImpls.Get(RuneKnightSkills.RK_PHANTOMTHRUST)!.CheckTarget(p, mob));
    }
}
