using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

/// <summary>The fourth-job spirits' own EM_EL_* skills (Skills/ElementalMasterSpirits.cs).</summary>
public sealed class ElementalMasterSpiritTests
{
    private const short JobElementalMaster = 4261;
    private static readonly Lazy<ElementalDb> Elementals = new(() => ElementalDb.Load(TestData.Paths, SkillData_.Skills));

    private static (SkillEnv Env, Player P, Elemental Ed) MasterWith(int spirit)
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
        var p = env.AddPlayer(10, 10, out _, job: JobElementalMaster, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        env.Run(() => p.Status = env.Map.Data!.Status.Calc(p));
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        env.Run(() => ElementalPort.Create(env.Map, p, spirit, 600_000));
        return (env, p, Assert.IsType<Elemental>(p.Elem));
    }

    [Fact]
    public void EveryFourthJobSpiritSkillIsRegisteredAndListedInTheElementalDb()
    {
        for (var id = ElementalMasterSpirits.EM_EL_FLAMETECHNIC; id <= ElementalMasterSpirits.EM_EL_DEADLY_POISON; id++)
            Assert.NotNull(SkillImpls.Get(id));
        var ardor = Elementals.Value.Get(ElementalDb.Ardor)!;
        Assert.Contains(ardor.Skills.Values, s => s.Id == ElementalMasterSpirits.EM_EL_FLAMEROCK);
    }

    [Fact]
    public void FlameArmorMakesTheMasterFireAndResistFireThenTheSpiritPaysSp()
    {
        var (env, p, ed) = MasterWith(ElementalDb.Ardor);
        var subFire = p.Status.Bonus.SubEle[3];
        var subWater = p.Status.Bonus.SubEle[1];
        env.Run(() => SkillImpls.Get(ElementalMasterSpirits.EM_EL_FLAMEARMOR)!.CastEndNoDamageId(env.Map, ed, p, 1, env.Clock.NowMs, 0));
        Assert.True(ed.Sc.Has(ElementalMasterSpiritSc.FlameArmor));
        Assert.True(p.Sc.Has(ElementalMasterSpiritSc.FlameArmorOption));
        env.Run(() => p.Status = env.Map.Data!.Status.Calc(p));
        Assert.Equal(3, p.Status.DefEle); // status_calc_element: fire (status.cpp:8778)
        Assert.Equal(1, p.Status.EleLv);
        Assert.Equal(subFire + 100, p.Status.Bonus.SubEle[3]); // status.cpp:4913-4916
        Assert.Equal(subWater - 30, p.Status.Bonus.SubEle[1]);

        var sp = ed.Sp;
        env.Advance(10_500);
        Assert.True(ed.Sp <= sp - 10); // 10 SP every 10 s (status.cpp:12921-12934)

        // the spirit runs out of SP: it goes passive and both statuses end (status.cpp:14863-14869)
        env.Run(() => typeof(Elemental).GetProperty(nameof(Elemental.Sp))!.SetValue(ed, 0));
        env.Advance(10_500);
        Assert.False(ed.Sc.Has(ElementalMasterSpiritSc.FlameArmor));
        Assert.False(p.Sc.Has(ElementalMasterSpiritSc.FlameArmorOption));
    }

    [Fact]
    public void CrystalArmorAndStrongProtectionCountAsFreezeAndStone()
    {
        var (env, p, ed) = MasterWith(ElementalDb.Diluvio);
        env.Run(() => SkillImpls.Get(ElementalMasterSpirits.EM_EL_CRYSTAL_ARMOR)!.CastEndNoDamageId(env.Map, ed, p, 1, env.Clock.NowMs, 0));
        env.Run(() => p.Status = env.Map.Data!.Status.Calc(p));
        Assert.Equal(1, p.Status.DefEle); // water (status.cpp:8774)
        env.Run(() => StatusChange.ScStart1(env.Map, ed, p, ElementalMasterSpiritSc.StrongProtectionOption, 100, 1, 60_000));
        env.Run(() => p.Status = env.Map.Data!.Status.Calc(p));
        Assert.Equal(1, p.Status.DefEle); // the water check comes first
    }

    [Fact]
    public void TechnicOptionKeepsItsElementAndCastsBoltsOnNormalAttacks()
    {
        var (env, p, ed) = MasterWith(ElementalDb.Ardor);
        env.Run(() => SkillImpls.Get(ElementalMasterSpirits.EM_EL_FLAMETECHNIC)!.CastEndNoDamageId(env.Map, ed, p, 1, env.Clock.NowMs, 0));
        var sce = p.Sc.Get(ElementalMasterSpiritSc.FlameTechnicOption);
        Assert.NotNull(sce);
        Assert.Equal(3, sce!.Val3); // val3 = ELE_FIRE (status.cpp:12935-12937)
        Assert.Equal(10, ed.Sc.Get(ElementalMasterSpiritSc.FlameTechnic)!.Val2);

        var mob = env.AddMob("ORC_ZOMBIE", 12, 10);
        var hp = Combat.Hp(mob);
        var sp = p.Character.Sp;
        for (var i = 0; i < 300 && Combat.Hp(mob) == hp && !mob.IsDead; i++)
        {
            env.Run(() => ElementalMasterSpirits.AfterWeaponHit(env.Map, p, mob, env.Clock.NowMs));
            env.Advance(100);
        }
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp); // 7 % a level 1 Fire Bolt (battle.cpp:7746-7747)
        Assert.True(p.Character.Sp < sp); // battle_autocast_elembuff_skill pays the bolt's SP
    }

    [Theory]
    [InlineData(ElementalMasterSpirits.EM_EL_FLAMEROCK, 2400)]
    [InlineData(ElementalMasterSpirits.EM_EL_AGE_OF_ICE, 3700)]
    [InlineData(ElementalMasterSpirits.EM_EL_STORM_WIND, 2600)]
    [InlineData(ElementalMasterSpirits.EM_EL_AVALANCHE, 450)]
    [InlineData(ElementalMasterSpirits.EM_EL_DEADLY_POISON, 700)]
    public void SplashRatiosGrowWithTheMastersBaseLevel(int skillId, int ratio)
    {
        var (env, p, ed) = MasterWith(ElementalDb.Ardor);
        var mob = env.AddMob("PORING", 11, 10);
        var r = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(ed), Combat.Side(mob), 1, ref r, 0);
        Assert.Equal(ratio + ratio * 99 / 100, r);
        r = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 1, ref r, 0);
        Assert.Equal(ratio, r); // not an elemental: no master bonus
    }

    [Fact]
    public void FlameRockHitsEveryEnemyAroundTheTarget()
    {
        var (env, p, ed) = MasterWith(ElementalDb.Ardor);
        var a = env.AddMob("PORING", 13, 10);
        var b = env.AddMob("PORING", 14, 11);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, ed, a, ElementalMasterSpirits.EM_EL_FLAMEROCK, 1, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.True(a.IsDead || Combat.Hp(a) < a.Status.MaxHp);
        Assert.True(b.IsDead || Combat.Hp(b) < b.Status.MaxHp);
    }
}
