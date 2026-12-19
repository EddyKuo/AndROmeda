using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Sorcerer skills (Skills/SorcererSkills.cs).</summary>
public sealed class SorcererSkillTests
{
    private const short JobSorcerer = 4067;

    private static BattleUnit Side(Unit u, int level, int intStat = 0) => new(u, BlType.Pc, new StatusData { Int = intStat }, level, 0, 0, 1, 1);

    private static Player Sorcerer(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobSorcerer, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith("MG_") || s.Name.StartsWith("SA_") || s.Name.StartsWith("SO_")).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    [Theory]
    [InlineData(SorcererSkills.SO_PSYCHIC_WAVE, 5, 650)]   // 70 * 5 + 3 * INT 100
    [InlineData(SorcererSkills.SO_VARETYR_SPEAR, 5, 150)]  // (2 * INT + INT * 5 / 2) / 3 without Striking / Lightning Loader
    [InlineData(SorcererSkills.SO_POISON_BUSTER, 5, 2600)] // 1000 + 300 * 5 + INT
    [InlineData(SorcererSkills.SO_CLOUD_KILL, 5, 500)]     // 40 * 5 + 3 * INT
    [InlineData(SorcererSkills.SO_DIAMONDDUST, 5, 700)]    // 2 * INT + INT * 5
    [InlineData(SorcererSkills.SO_FIREWALK, 5, 300)]       // 60 * 5
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobSorcerer, baseLv: 100);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, 100, 100), Side(p, 100), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void PsychicWaveHitsWhatStandsInIt()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 14, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_PSYCHIC_WAVE)!.CastEndPos2(env.Map, p, 14, 10, 5, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SorcererSkills.SO_PSYCHIC_WAVE);
        env.Advance(600);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void StrikingAddsWeaponAtkAndTakesSp()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_STRIKING)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var e = p.Sc.Get(SorcererSc.Striking)!;
        Assert.Equal(1, e.Val3); // 6 - lv SP a second
        Assert.Equal(70, SorcererSkills.PerfectHit(p)); // 20 + 10 * lv 5
        var cycles = e.Val4;
        p.Character.Sp = 0; // status_charge fails: Striking ends on the next second
        env.Advance(1050);
        Assert.Equal(cycles - 1, e.Val4);
        Assert.False(p.Sc.Has(SorcererSc.Striking));
    }

    [Fact]
    public void StrikingFailsOnAStranger()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        var other = env.AddPlayer(11, 10, out _);
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_STRIKING)!.CastEndNoDamageId(env.Map, p, other, 5, env.Clock.NowMs, 0));
        Assert.False(other.Sc.Has(SorcererSc.Striking));
    }

    [Fact]
    public void WarmerHealsPlayersOnItAndEndsOffIt()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        p.Character.Hp = p.Character.MaxHp / 2;
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_WARMER)!.CastEndPos2(env.Map, p, 10, 10, 5, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(p.Sc.Has(SorcererSc.Warmer));
        var hp = p.Character.Hp;
        env.Advance(3000);
        Assert.Equal(hp + p.Character.MaxHp * 5 / 100, p.Character.Hp);
        env.Run(() => env.Map.MoveBlock(p, 30, 30));
        env.Advance(200);
        Assert.False(p.Sc.Has(SorcererSc.Warmer));
    }

    [Fact]
    public void ANewCloudKillReplacesTheOld()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        var impl = SkillImpls.Get(SorcererSkills.SO_CLOUD_KILL)!;
        env.Run(() => impl.CastEndPos2(env.Map, p, 14, 10, 5, env.Clock.NowMs, 0));
        env.Run(() => impl.CastEndPos2(env.Map, p, 14, 14, 5, env.Clock.NowMs, 0));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == SorcererSkills.SO_CLOUD_KILL);
    }

    [Fact]
    public void VacuumExtremeHoldsAndPullsToTheCentre()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 15, 11);
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_VACUUM_EXTREME)!.CastEndPos2(env.Map, p, 15, 10, 5, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(mob.Sc.Has(SorcererSc.VacuumExtreme));
        Assert.True(mob.Sc.CantMove > 0);
        env.Advance(600); // the first target is pulled 500 ms after it was caught
        Assert.Equal((15, 10), (mob.X, mob.Y));
    }

    [Fact]
    public void FireInsigniaGivesItsLevelBonusesInside()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_FIRE_INSIGNIA)!.CastEndPos2(env.Map, p, 10, 10, 2, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(p.Sc.Has(SorcererSc.FireInsignia));
        Assert.Equal(50, SorcererSkills.Watk(p.Sc));
        Assert.Equal(3, SorcererSkills.AttackElement(p.Sc)); // ELE_FIRE
        Assert.Equal(50, SorcererSkills.AttrRatio(p.Sc, 1, false)); // water hits the fire field harder
        env.Run(() => env.Map.MoveBlock(p, 30, 30));
        env.Advance(200);
        Assert.False(p.Sc.Has(SorcererSc.FireInsignia));
    }

    [Fact]
    public void FireWalkLeavesFireBehind()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_FIREWALK)!.CastEndPos2(env.Map, p, 10, 10, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SorcererSc.PropertyWalk));
        env.Run(() => env.Map.MoveBlock(p, 11, 10));
        env.Run(() => env.Map.MoveBlock(p, 12, 10));
        var cells = SkillUnits.Groups(env.Map).Where(g => g.SkillId == SorcererSkills.SO_FIREWALK).SelectMany(g => g.Units).Select(u => (u.X, u.Y)).ToList();
        Assert.Contains((10, 10), cells);
        Assert.Contains((11, 10), cells);
        Assert.Equal(2, p.Sc.Get(SorcererSc.PropertyWalk)!.Val3);
    }

    [Fact]
    public void SpellFistNeedsABoltAndTurnsHitsIntoIt()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        var fist = SkillImpls.Get(SorcererSkills.SO_SPELLFIST)!;
        Assert.False(env.Run(() => fist.CheckCastBegin(env.Map, p, 5)));
        p.SkillState.SkillIdOld = 19; // MG_FIREBOLT
        p.SkillState.SkillLvOld = 10;
        env.Run(() => fist.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var e = p.Sc.Get(SorcererSc.SpellFist)!;
        Assert.Equal((19, 10), (e.Val2, e.Val3));
        var mob = env.AddMob("ORC_ZOMBIE", 11, 10);
        var sp = p.Character.Sp;
        var wd = new Damage(5, 0, DamageType.Normal, DamageLevel.Def, 1, 0, 0);
        var hit = env.Run(() => SorcererSkills.SpellFistHit(env.Map, p, mob, wd));
        Assert.True(hit.Damage1 > 5);
        Assert.Equal(sp - 20, p.Character.Sp);
    }

    [Fact]
    public void ArrulloPutsEnemiesToDeepSleep()
    {
        var env = new SkillEnv();
        var p = Sorcerer(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => SkillImpls.Get(SorcererSkills.SO_ARRULLO)!.CastEndNoDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        // 40 + 99 / 5 + 50 / 5 - the Poring's INT / 6 and LUK / 10: high enough for seed 1
        Assert.True(mob.Sc.Has(SorcererSc.DeepSleep));
        Assert.True(mob.Sc.CantMove > 0);
    }
}
