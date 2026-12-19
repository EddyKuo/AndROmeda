using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

/// <summary>Elemental Master skills (Skills/ElementalMasterSkills.cs).</summary>
public sealed class ElementalMasterSkillTests
{
    private const short JobElementalMaster = 4261;
    private static readonly Lazy<ElementalDb> Elementals = new(() => ElementalDb.Load(TestData.Paths, SkillData_.Skills));

    private static (SkillEnv Env, Player P) Master(bool spiritMastery)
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
        if (spiritMastery) p.Skills[ElementalMasterSkills.EM_ELEMENTAL_SPIRIT_M] = 10;
        env.Run(() => p.Status = env.Map.Data!.Status.Calc(p));
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return (env, p);
    }

    private static BattleUnit Side(Unit u, int spl = 0, int race = 0) =>
        new(u, BlType.Pc, new StatusData { Spl = spl, Race = race }, 99, race, 0, 1, 1);

    [Theory]
    [InlineData(ElementalMasterSkills.EM_DIAMOND_STORM, false, 600 + 15000 + 700)]
    [InlineData(ElementalMasterSkills.EM_DIAMOND_STORM, true, 8100 + 13500 + 1000)]
    [InlineData(ElementalMasterSkills.EM_LIGHTNING_LAND, false, 700 + 5500 + 500)]
    [InlineData(ElementalMasterSkills.EM_CONFLAGRATION, true, 700 + 5500 + 500 + 1000 + 200)]
    [InlineData(ElementalMasterSkills.EM_ELEMENTAL_BUSTER_FIRE, false, 550 + 13250 + 1000)]
    [InlineData(ElementalMasterSkills.EM_PSYCHIC_STREAM, false, 1750 + 19250 + 1200)]
    public void Ratios(int skillId, bool spirit, int expected)
    {
        var (env, p) = Master(false);
        if (spirit)
        {
            var sc = skillId == ElementalMasterSkills.EM_DIAMOND_STORM ? ElementalMasterSc.SummonElementalDiluvio : ElementalMasterSc.SummonElementalArdor;
            env.Run(() => StatusChange.ScStart1(env.Map, p, p, sc, 100, 1, 60_000));
        }
        var mob = env.AddMob("PORING", 11, 10);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, spl: 100), Side(mob, race: 1), 5, ref ratio, 0); // not formless or dragon
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void SummonTurnsALevelThreeSpiritIntoArdorWithTheMasteryBonus()
    {
        var (env, plain) = Master(false);
        env.Run(() => ElementalPort.Create(env.Map, plain, ElementalDb.AgniL, 60_000));
        env.Run(() => SkillImpls.Get(ElementalMasterSkills.EM_SUMMON_ELEMENTAL_ARDOR)!.CastEndNoDamageId(env.Map, plain, plain, 1, env.Clock.NowMs, 0));
        var basic = Assert.IsType<Elemental>(plain.Elem);
        Assert.Equal(ElementalDb.Ardor, basic.Db.Id);
        Assert.True(plain.Sc.Has(ElementalMasterSc.SummonElementalArdor));
        env.Run(() => plain.Status = env.Map.Data!.Status.Calc(plain));
        Assert.Equal(10, plain.Status.Bonus.MagicAtkEle[3]); // fire

        var (env2, master) = Master(true);
        env2.Run(() => ElementalPort.Create(env2.Map, master, ElementalDb.AgniL, 60_000));
        env2.Run(() => SkillImpls.Get(ElementalMasterSkills.EM_SUMMON_ELEMENTAL_ARDOR)!.CastEndNoDamageId(env2.Map, master, master, 1, env2.Clock.NowMs, 0));
        Assert.Equal(basic.BaseMaxHp + 40000, master.Elem!.BaseMaxHp); // 10000 + 3000 * 10 (elemental.cpp:122-131)

        // without a level-3 spirit the summon fails
        env.Run(() => ElementalPort.Delete(env.Map, plain.Elem!));
        env.Run(() => SkillImpls.Get(ElementalMasterSkills.EM_SUMMON_ELEMENTAL_DILUVIO)!.CastEndNoDamageId(env.Map, plain, plain, 1, env.Clock.NowMs, 0));
        Assert.Null(plain.Elem);
    }

    [Fact]
    public void SpellEnchantingMagicBookAndPsychicStreamCheck()
    {
        var (env, p) = Master(false);
        var smatk = p.Status.Smatk;
        env.Run(() => SkillImpls.Get(ElementalMasterSkills.EM_SPELL_ENCHANTING)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(smatk + 20, p.Status.Smatk);
        p.Skills[ElementalMasterSkills.EM_MAGIC_BOOK_M] = 10;
        var s = new StatusData { Weapon = 15 };
        ElementalMasterSkills.CalcPlayer(p, s);
        Assert.Equal(10, s.Bonus.MagicAtkEle[1]);
        Assert.Equal(0, s.Bonus.MagicAtkEle[6]);
        var ps = SkillImpls.Get(ElementalMasterSkills.EM_PSYCHIC_STREAM)!;
        Assert.True(ps.CheckCastBegin(env.Map, p, 1));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ElementalMasterSc.EnergyCoat, 100, 1, 60_000));
        Assert.False(ps.CheckCastBegin(env.Map, p, 1));
    }
}
