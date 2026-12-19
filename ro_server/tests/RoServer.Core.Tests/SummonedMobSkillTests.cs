using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>The ABR and bionic summons' own skills (Skills/SummonedMobSkills.cs).</summary>
public sealed class SummonedMobSkillTests
{
    private const short JobMeister = 4253;

    private static Player Meister(SkillEnv env)
    {
        var p = env.AddPlayer(10, 10, out _, job: JobMeister, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("MT_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    [Theory]
    [InlineData(SummonedMobSkills.ABR_BATTLE_BUSTER, 8000)]
    [InlineData(SummonedMobSkills.ABR_DUAL_CANNON_FIRE, 8000)]
    [InlineData(SummonedMobSkills.ABR_INFINITY_BUSTER, 50000)]
    public void BustersUseTheirFixedRatio(int skillId, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 11, 10);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(mob), Combat.Side(mob), 1, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void MotherNetRepairsAndSupportsItsMaster()
    {
        var env = new SkillEnv();
        var p = Meister(env);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, MeisterSkills.MT_SUMMON_ABR_MOTHER_NET, 4, env.Clock.NowMs, 0));
        var net = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.MasterId == p.Id));
        p.Character.Hp = 1;
        p.Character.Sp = 1;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, net, net, SummonedMobSkills.ABR_NET_REPAIR, 1, env.Clock.NowMs, 0));
        Assert.Equal(1 + p.Status.MaxHp / 10, p.Character.Hp); // netrepair.cpp: 10 % max HP
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, net, net, SummonedMobSkills.ABR_NET_SUPPORT, 1, env.Clock.NowMs, 0));
        Assert.Equal(1 + p.Status.MaxSp * 3 / 100, p.Character.Sp); // netsupport.cpp: 3 % max SP
    }

    [Fact]
    public void BattleBusterHitsTheTarget()
    {
        var env = new SkillEnv();
        var p = Meister(env);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR, 4, env.Clock.NowMs, 0));
        var abr = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.MasterId == p.Id));
        var mob = env.AddMob("ORC_ZOMBIE", 11, 11);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, abr, mob, SummonedMobSkills.ABR_BATTLE_BUSTER, 1, env.Clock.NowMs, 0));
        env.Advance(1500);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void WoodenSkillsHaveNoStatusAndDoNothing()
    {
        var env = new SkillEnv();
        Assert.Equal(-1, env.Data.Skills.Get(SummonedMobSkills.BO_WOODEN_ATTACK)!.Sc);
        Assert.NotNull(SkillImpls.Get(SummonedMobSkills.BO_WOODEN_THROWROCK));
    }

    [Fact]
    public void SummonStatusesBoostTheMastersSkills()
    {
        var env = new SkillEnv();
        var p = Meister(env);
        var side = Combat.Side(p) with { Status = new StatusData() };
        int R(int skillId, int lv)
        {
            var ratio = 100;
            SkillImpls.Get(skillId)!.CalculateSkillRatio(side, side, lv, ref ratio, 0);
            return ratio;
        }
        int Div(int skillId)
        {
            var d = new DamageData { Div = 1 };
            SkillImpls.Get(skillId)!.ModifyDamageData(d, side, side, 1);
            return d.Div;
        }
        var swing = R(MechanicSkills.NC_POWERSWING, 5);
        var spore = R(GeneticSkills.GN_SPORE_EXPLOSION, 5);
        var tornado = R(GeneticSkills.GN_CART_TORNADO, 5);
        Assert.Equal(1, Div(MechanicSkills.NC_ARMSCANNON));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MeisterSc.AbrDualCannon, 100, 1, 60_000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MeisterSc.AbrBattleWarior, 100, 1, 60_000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, BioloSc.BionicWoodenwarrior, 100, 1, 60_000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, BioloSc.BionicWoodenFairy, 100, 1, 60_000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MeisterSc.AbrInfinity, 100, 1, 60_000));
        Assert.Equal(2, Div(MechanicSkills.NC_ARMSCANNON)); // armcannon.cpp:17-18
        Assert.Equal(2, Div(MechanicSkills.NC_BOOSTKNUCKLE));
        Assert.Equal(2, Div(MechanicSkills.NC_VULCANARM));
        Assert.Equal(-2, Div(MechanicSkills.NC_POWERSWING)); // powerswing.cpp:16-17
        Assert.Equal(2, Div(GeneticSkills.GN_CARTCANNON)); // cartcannon.cpp:18-19
        Assert.Equal(swing * 2, R(MechanicSkills.NC_POWERSWING, 5)); // powerswing.cpp:31-33
        Assert.Equal(spore * 2, R(GeneticSkills.GN_SPORE_EXPLOSION, 5)); // sporeexplosion.cpp:22-23
        Assert.Equal(tornado * 2, R(GeneticSkills.GN_CART_TORNADO, 5)); // carttornado.cpp:21-22
        var items = new List<(int Item, int Amount)> { (6146, 1) };
        MeisterSkills.AdjustItems(p, MeisterSkills.MT_A_MACHINE, items);
        Assert.Equal(0, items[0].Amount); // skill.cpp:10064-10067
    }
}
