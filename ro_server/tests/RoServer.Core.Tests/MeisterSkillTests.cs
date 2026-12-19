using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// Meister skills (Skills/MeisterSkills.cs). Expected values follow rathena src/map/skills/merchant/*.cpp, skill.cpp,
/// status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class MeisterSkillTests
{
    private const short JobMeister = 4253;
    private const int RcFormless = 0, RcBrute = 2, RcInsect = 4;

    private static Player Meister(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: JobMeister, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['M', 'T', '_', ..] or ['N', 'C', '_', ..] or ['W', 'S', '_', ..] or ['B', 'S', '_', ..] or ['M', 'C', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel; // with the earlier jobs' skills: player_skillup_limit (pc.cpp:2955-2970)
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, int pow = 0, int race = RcFormless) =>
        new(u, BlType.Pc, new StatusData { Pow = pow }, level, race, 0, 1, 1);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, 0);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (MeisterSkills.MT_AXE_STOMP, "MT_AXE_STOMP"), (MeisterSkills.MT_RUSH_QUAKE, "MT_RUSH_QUAKE"),
                     (MeisterSkills.MT_M_MACHINE, "MT_M_MACHINE"), (MeisterSkills.MT_A_MACHINE, "MT_A_MACHINE"),
                     (MeisterSkills.MT_D_MACHINE, "MT_D_MACHINE"), (MeisterSkills.MT_TWOAXEDEF, "MT_TWOAXEDEF"),
                     (MeisterSkills.MT_ABR_M, "MT_ABR_M"), (MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR, "MT_SUMMON_ABR_BATTLE_WARIOR"),
                     (MeisterSkills.MT_SUMMON_ABR_DUAL_CANNON, "MT_SUMMON_ABR_DUAL_CANNON"),
                     (MeisterSkills.MT_SUMMON_ABR_MOTHER_NET, "MT_SUMMON_ABR_MOTHER_NET"),
                     (MeisterSkills.MT_SUMMON_ABR_INFINITY, "MT_SUMMON_ABR_INFINITY"), (MeisterSkills.MT_SPARK_BLASTER, "MT_SPARK_BLASTER"),
                     (MeisterSkills.MT_TRIPLE_LASER, "MT_TRIPLE_LASER"), (MeisterSkills.MT_MIGHTY_SMASH, "MT_MIGHTY_SMASH"),
                     (MeisterSkills.MT_RUSH_STRIKE, "MT_RUSH_STRIKE"), (MeisterSkills.MT_POWERFUL_SWING, "MT_POWERFUL_SWING"),
                     (MeisterSkills.MT_ENERGY_CANNONADE, "MT_ENERGY_CANNONADE"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(MeisterSc.AxeStomp, sc.IdOf("AXE_STOMP"));
        Assert.Equal(MeisterSc.DMachine, sc.IdOf("D_MACHINE"));
        Assert.Equal(MeisterSc.AbrBattleWarior, sc.IdOf("ABR_BATTLE_WARIOR"));
        Assert.Equal(MeisterSc.AbrInfinity, sc.IdOf("ABR_INFINITY"));
        Assert.Equal(MeisterSc.RushQuake1, sc.IdOf("RUSH_QUAKE1"));
        Assert.Equal(MeisterSc.RushQuake2, sc.IdOf("RUSH_QUAKE2"));
        Assert.Equal("ABR_BATTLE_WARIOR", env.Data.Mobs.Get(MeisterSkills.MobIdAbrBattleWarior)!.AegisName);
        Assert.Equal("ABR_INFINITY", env.Data.Mobs.Get(MeisterSkills.MobIdAbrInfinity)!.AegisName);
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio.
    [Theory]
    [InlineData(MeisterSkills.MT_AXE_STOMP, 5, 10, RcFormless, 12500)] // 450 + 5750 + 50
    [InlineData(MeisterSkills.MT_RUSH_QUAKE, 10, 10, RcBrute, 72200)] // 36000 + 100
    [InlineData(MeisterSkills.MT_RUSH_QUAKE, 10, 0, RcInsect, 75000)] // + 1500
    [InlineData(MeisterSkills.MT_A_MACHINE, 5, 0, RcFormless, 7300)] // 150 + 3500
    [InlineData(MeisterSkills.MT_SPARK_BLASTER, 5, 0, RcFormless, 15200)] // 600 + 7000
    [InlineData(MeisterSkills.MT_TRIPLE_LASER, 10, 10, RcFormless, 24540)] // 650 + 11500 + 120
    [InlineData(MeisterSkills.MT_MIGHTY_SMASH, 10, 0, RcFormless, 4960)] // 80 + 2400
    [InlineData(MeisterSkills.MT_RUSH_STRIKE, 10, 0, RcFormless, 76300)] // 650 + 37500
    [InlineData(MeisterSkills.MT_POWERFUL_SWING, 10, 0, RcFormless, 18200)] // 300 + 8800
    [InlineData(MeisterSkills.MT_ENERGY_CANNONADE, 10, 0, RcFormless, 15500)] // 250 + 7500
    public void Ratios(int skillId, int lv, int pow, int race, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(expected, Ratio(skillId, Side(mob, 200, pow), Side(mob, 99, race: race), lv));
    }

    [Fact]
    public void AxeStompRaisesMightySmashAndPowerfulSwing()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, MeisterSc.AxeStomp, 100, 5, 60000));
        Assert.Equal(2 * (2480 + 50 + 20 + 50), Ratio(MeisterSkills.MT_MIGHTY_SMASH, Side(mob, 200, 10), Side(mob, 99), 10)); // + 20 + 5 * POW, twice the POW part
        Assert.Equal(2 * (9100 + 1100), Ratio(MeisterSkills.MT_POWERFUL_SWING, Side(mob, 200), Side(mob, 99), 10)); // + 100 + 100 * lv
        var d = new DamageData { Div = 1 };
        SkillImpls.Get(MeisterSkills.MT_MIGHTY_SMASH)!.ModifyDamageData(d, Side(mob, 200), Side(mob, 99), 10);
        Assert.Equal(7, d.Div);
    }

    [Fact]
    public void DefenseMachineAndRushQuakeStatuses()
    {
        var env = new SkillEnv();
        var p = Meister(env, 10, 10, out _);
        var (def, res) = (p.Status.Def, p.Status.Res);
        env.Run(() => SkillImpls.Get(MeisterSkills.MT_D_MACHINE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(def + 450, p.Status.Def); // 200 + 50 * 5
        Assert.Equal(res + 100, p.Status.Res); // 20 * 5
        var b = new BonusState();
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MeisterSc.RushQuake2, 100, 10, 60000));
        MeisterSkills.PcBonus(p.Sc, b);
        Assert.Equal((50, 50), (b.ShortAttackAtkRate, b.LongAttackAtkRate)); // 5 * lv
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, MeisterSc.RushQuake1, 100, 1, 60000));
        Assert.Equal(150, MeisterSkills.TargetDamage(mob, 100, 0x01));
        Assert.Equal(100, MeisterSkills.TargetDamage(mob, 100, 0x02));
        Assert.True(MeisterSkills.ShortRange(MeisterSkills.MT_RUSH_QUAKE));
    }

    [Fact]
    public void TwoHandAxeDefense()
    {
        var env = new SkillEnv();
        var p = Meister(env, 10, 10, out _);
        var b = new BonusState();
        p.Status.Weapon = 7; // W_2HAXE
        MeisterSkills.PcPassives(p, b);
        Assert.Equal(new[] { 10, 15, 18 }, b.WeaponSubSize.Take(3));
    }

    [Fact]
    public void AbrSummonTakesItsMastersStatsAndFightsMonsters()
    {
        var env = new SkillEnv();
        var p = Meister(env, 10, 10, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR, 4, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(MeisterSc.AbrBattleWarior));
        var abr = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.MasterId == p.Id));
        Assert.Equal(MobAiType.Abr, abr.SpecialAi);
        Assert.Equal((5000 + 400000) * p.Status.Vit / 100, abr.Status.MaxHp); // MT_ABR_M lv 10
        Assert.Equal(2 * p.Status.Batk + 200 + 6000, abr.Status.Rhw.Atk2);
        // battle_get_exception_ai: a normal monster may attack an ABR
        var mob = env.AddMob("PORING", 14, 10);
        Assert.True(env.Run(() => MobSummons.EnemyRule(mob, abr)));
        // the limit: one Battle Warrior at a time, checked when the cast ends (skill_check_condition_castend, skill.cpp:9447-9459)
        Assert.True(env.Run(() => SkillImpls.Get(MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR)!.CheckCastBegin(env.Map, p, 4)));
        Assert.False(env.Run(() => SkillImpls.Get(MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR)!.CheckCastEnd(env.Map, p, 4)));
        Assert.False(env.Run(() => UnitSkill.CheckCastEnd(env.Map, p, env.Data.Skills.Get(MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR)!, 4)));
        Assert.True(env.Run(() => SkillImpls.Get(MeisterSkills.MT_SUMMON_ABR_DUAL_CANNON)!.CheckCastEnd(env.Map, p, 4)));
    }

    [Fact]
    public void ManufactureMachineAlwaysMakesSevenPlusLevel()
    {
        var env = new SkillEnv();
        var p = Meister(env, 10, 10, out var client);
        env.Run(() => SkillImpls.Get(MeisterSkills.MT_M_MACHINE)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        Assert.Equal((100000, 10), MeisterSkills.MakeRate(p, MeisterSkills.MT_M_MACHINE));
        Assert.Null(MeisterSkills.MakeRate(p, GeneticSkills.GN_MIX_COOKING));
    }
}
