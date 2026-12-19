using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Sorcerer spirits (Units/ElementalPort.cs, Skills/ElementalSkills.cs) and the B-group third-job hooks.</summary>
public sealed class ElementalSkillTests
{
    private const short JobSorcerer = 4067;
    private static readonly Lazy<ElementalDb> Elementals = new(() => ElementalDb.Load(TestData.Paths, SkillData_.Skills));

    private static (SkillEnv Env, Player P, FakeClient C) Sorcerer()
    {
        var env = new SkillEnv();
        var d = env.Data;
        env.Map.Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
            Spellbook = d.Spellbook, Elementals = Elementals.Value,
        };
        var p = env.AddPlayer(10, 10, out var c, job: JobSorcerer, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith("SO_")).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Map.Data!); p.Status = env.Map.Data!.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return (env, p, c);
    }

    [Fact]
    public void ElementalDbReadsTheSpirits()
    {
        var db = Elementals.Value;
        Assert.NotNull(db.Get(ElementalDb.AgniS));
        Assert.NotNull(db.Get(ElementalDb.TeraL));
        Assert.NotEmpty(db.Get(ElementalDb.AgniS)!.Skills);
    }

    [Fact]
    public void SummonSpawnsAFollowingSpiritThatDrainsSp()
    {
        var (env, p, c) = Sorcerer();
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_SUMMON_AGNI)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        var ed = Assert.IsType<Elemental>(p.Elem);
        Assert.Equal(env.Map, ed.Map);
        Assert.NotEmpty(c.Of<ZcElInit>());
        var sp = p.Character.Sp;
        env.Advance(10_500);
        Assert.True(p.Character.Sp < sp); // 5 SP every 10 s for a small spirit (elemental.cpp elemental_ai_sub_timer)
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_EL_CONTROL)!.CastEndNoDamageId(env.Map, p, p, 4, env.Clock.NowMs, 0));
        Assert.Null(p.Elem);
        Assert.Null(ed.Map);
    }

    [Fact]
    public void ControlChangesTheMode()
    {
        var (env, p, _) = Sorcerer();
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_SUMMON_AQUA)!.CastEndNoDamageId(env.Map, p, p, 2, env.Clock.NowMs, 0));
        var ed = p.Elem!;
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_EL_CONTROL)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        Assert.Equal(Elemental.ModeAggressive, ed.Mode);
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_EL_CONTROL)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Equal(Elemental.ModePassive, ed.Mode);
    }

    [Fact]
    public void AnalysisOpensTheItemListWindow()
    {
        var (env, p, c) = Sorcerer();
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_EL_ANALYSIS)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Single(c.Of<ZcItemlistwinOpen>());
        Assert.Equal(ElementalSkills.SO_EL_ANALYSIS, p.SkillState.MenuSkillId);
    }

    private static int _x;

    private static StatusChanges With(SkillEnv env, int type, int val1, int val3 = 0)
    {
        var mob = env.AddMob("ORK_WARRIOR", 15 + Interlocked.Increment(ref _x) % 20, 20);
        env.Run(() => StatusChange.ScStart4(env.Map, null, mob, type, 10000, val1, 0, val3, 0, 60_000));
        Assert.True(mob.Sc.Has(type));
        return mob.Sc;
    }

    [Fact]
    public void InsigniaLevelTwoBonuses()
    {
        var env = new SkillEnv();
        var earth2 = With(env, SorcererSc.EarthInsignia, 2);
        Assert.Equal(500, SorcererSkills.MaxHpFix(earth2));
        Assert.Equal(10, SorcererSkills.WatkRate(earth2));
        Assert.Equal(10, SorcererSkills.AspdBonus(With(env, SorcererSc.WindInsignia, 2)));
        Assert.Equal(50, SorcererSkills.MaxSpFix(With(env, SorcererSc.EarthInsignia, 3)));
    }

    [Fact]
    public void CloudPoisonRaisesPoisonMagicDamage()
    {
        var env = new SkillEnv();
        var sc = With(env, SorcererSc.CloudPoison, 5);
        Assert.Equal(1250, SorcererSkills.CardfixDebuff(sc, 5 /* ELE_POISON */, 1000)); // +5 per level (battle.cpp:745-746)
        Assert.Equal(1000, SorcererSkills.CardfixDebuff(sc, 3 /* ELE_FIRE */, 1000));
    }

    [Fact]
    public void DeepSleepTakesHalfAgainAndWakes()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, null, mob, SorcererSc.DeepSleep, 10000, 1, 10_000));
        Assert.True(mob.Sc.Has(SorcererSc.DeepSleep));
        Assert.Equal(150, env.Run(() => SorcererSkills.TargetDamage(mob, 100)));
        Assert.False(mob.Sc.Has(SorcererSc.DeepSleep));
    }

    [Fact]
    public void PsychicWaveTakesTheOptionElementAndMoreSp()
    {
        var (env, p, _) = Sorcerer();
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, SorcererSc.HeaterOption, 10000, 1, 0, 3 /* ELE_FIRE */, 0, 60_000));
        Assert.Equal(3, SorcererSkills.Element(Combat.Side(p), SorcererSkills.SO_PSYCHIC_WAVE, 0));
        Assert.Equal(150, SorcererSkills.SpCost(p, SorcererSkills.SO_PSYCHIC_WAVE, 100));
    }

    [Fact]
    public void WaterScreenSpiritTakesTheMastersDamage()
    {
        var (env, p, _) = Sorcerer();
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_SUMMON_AQUA)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        var ed = p.Elem!;
        env.Run(() => SkillImpls.Get(ElementalSkills.EL_WATER_SCREEN)!.CastEndNoDamageId(env.Map, ed, p, 1, env.Clock.NowMs, 0));
        var sce = p.Sc.Get(ElementalSc.WaterScreenOption);
        Assert.NotNull(sce);
        Assert.Equal(ed.Id, sce!.Val1); // waterscreen.cpp: the spirit's id
        Assert.True(ed.Sc.Has(ElementalSc.WaterScreen));
        var mob = env.AddMob("ORC_ZOMBIE", 11, 10);
        int hp = p.Character.Hp, ehp = ed.Hp;
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Weapon, mob, mob, p, SkillIds.SM_BASH, 10, env.Clock.NowMs, 0));
        env.Advance(1500);
        Assert.Equal(hp, p.Character.Hp); // battle_delay_damage: nothing lands on the master
        Assert.True(ed.Hp < ehp || ed.IsDead);
        // a recast ends both
        env.Run(() => SkillImpls.Get(ElementalSkills.EL_WATER_SCREEN)!.CastEndNoDamageId(env.Map, ed, p, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(ElementalSc.WaterScreenOption));
        Assert.False(ed.Sc.Has(ElementalSc.WaterScreen));
    }

    [Fact]
    public void CircleOfFireHitsAMeleeAttackerBack()
    {
        var (env, p, _) = Sorcerer();
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_SUMMON_AGNI)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        var ed = p.Elem!;
        env.Run(() => SkillImpls.Get(ElementalSkills.EL_CIRCLE_OF_FIRE)!.CastEndNoDamageId(env.Map, ed, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(ElementalSc.CircleOfFireOption));
        var mob = env.AddMob("ORC_ZOMBIE", 11, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => ElementalSkills.AfterWeaponHit(env.Map, mob, p, 10, 1, 0x11 /* BF_WEAPON|BF_SHORT */, env.Clock.NowMs));
        env.Advance(1500);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        var ratio = 100;
        SkillImpls.Get(ElementalSkills.EL_CIRCLE_OF_FIRE)!.CalculateSkillRatio(Combat.Side(ed), Combat.Side(mob), 1, ref ratio, 0);
        Assert.Equal(300, ratio); // circleoffire.cpp: +200
    }

    [Fact]
    public void SpiritRegeneratesWhileStandingStill()
    {
        var (env, p, _) = Sorcerer();
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_SUMMON_TERA)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        var ed = p.Elem!;
        var (rh, rs) = ElementalPort.RegenValues(ed);
        Assert.True(rh >= 1 && rs >= 1);
        env.Run(() => { typeof(Elemental).GetProperty(nameof(Elemental.Hp))!.SetValue(ed, 1); typeof(Elemental).GetProperty(nameof(Elemental.Sp))!.SetValue(ed, 1); });
        env.Run(() => NaturalHeal.Start(env.Map));
        env.Advance(9000);
        Assert.True(ed.Hp > 1); // every 6 s (natural_healhp_interval)
        Assert.True(ed.Sp > 1); // every 8 s
    }

    [Fact]
    public void SpiritSaveAndLoadKeepTheRolledValues()
    {
        var (env, p, _) = Sorcerer();
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_SUMMON_VENTUS)!.CastEndNoDamageId(env.Map, p, p, 2, env.Clock.NowMs, 0));
        var ed = p.Elem!;
        env.Run(() => SkillImpls.Get(ElementalSkills.SO_EL_CONTROL)!.CastEndNoDamageId(env.Map, p, p, 2, env.Clock.NowMs, 0));
        env.Advance(1000);
        var row = env.Run(() => ElementalPort.Save(p, env.Clock.NowMs))!;
        Assert.Equal(ed.Db.Id, row.Class);
        Assert.Equal(Elemental.ModeAssist, row.Mode);
        Assert.InRange(row.LifeTime, 1, UnitSkill.Time(env.Map, ElementalSkills.SO_SUMMON_VENTUS, 2) - 1000);
        // a new player object (relog) gets it back off the map
        var q = env.AddPlayer(12, 12, out _, job: 4067, baseLv: 99, intStat: 99, dex: 99);
        Assert.True(ElementalPort.Load(q, env.Map.Data!, 0x6900_0001, row));
        var back = q.Elem!;
        Assert.Null(back.Map);
        Assert.Equal(row.MaxHp, back.MaxHp);
        Assert.Equal(row.Atk1, back.Status.Rhw.Atk);
        Assert.Equal(row.LifeTime, back.LifeTime);
        Assert.Equal(Elemental.ModeAssist, back.Mode);
        env.Run(() => ElementalPort.OwnerEntered(env.Map, q)); // clif_parse_LoadEndAck spawns it
        Assert.Equal(env.Map, back.Map);
        // no time left: nothing to save (unit_free deletes the row)
        Assert.False(ElementalPort.Load(q, env.Map.Data!, 0x6900_0002, row with { LifeTime = 0 }));
    }
}
