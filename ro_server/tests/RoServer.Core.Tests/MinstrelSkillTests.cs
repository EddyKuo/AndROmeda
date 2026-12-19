using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Minstrel / Wanderer skills (Skills/MinstrelSkills.cs).</summary>
public sealed class MinstrelSkillTests
{
    private const short JobMinstrel = 4068, JobWanderer = 4069;

    private static BattleUnit Side(Unit u, int level) => new(u, BlType.Pc, new StatusData(), level, 0, 0, 1, 1);

    private static Player Bard(SkillEnv env, int x, int y, short job = JobMinstrel)
    {
        var p = env.AddPlayer(x, y, out _, job: job, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith("WM_")).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    [Theory]
    [InlineData(MinstrelSkills.WM_METALICSOUND, 5, 660)]          // 120 * 5 + 60 * Lesson 1 (not a player here: 1)
    [InlineData(MinstrelSkills.WM_REVERBERATION, 5, 2200)]        // 700 + 300 * 5
    [InlineData(MinstrelSkills.WM_SEVERE_RAINSTORM_MELEE, 5, 500)] // 100 * 5
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(mob, 100), Side(mob, 100), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void GreatEchoDoublesAndCostsLessWithAPartner()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var w = Bard(env, 11, 10, JobWanderer);
        var echo = SkillImpls.Get(MinstrelSkills.WM_GREAT_ECHO)!;
        int Ratio() => env.Run(() => { var r = 100; echo.CalculateSkillRatio(Combat.Side(p), Side(p, 99), 5, ref r, 0); return r; });
        var alone = Ratio();
        p.Character.PartyId = w.Character.PartyId = 7;
        Assert.Equal(alone * 2, Ratio());
        Assert.Equal(80, env.Run(() => MinstrelSkills.SpCost(env.Map, p, MinstrelSkills.WM_GREAT_ECHO, 100)));
        Assert.Equal(100, env.Run(() => MinstrelSkills.SpCost(env.Map, p, MinstrelSkills.WM_METALICSOUND, 100)));
    }

    [Fact]
    public void SoundOfDestructionDoublesDamageOnEnemyPlayersOnly()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        var t = env.AddPlayer(11, 11, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, t, MinstrelSc.SoundOfDestruction, 100, 5, 10_000));
        Assert.Equal(200, MinstrelSkills.TargetDamage(t, 100));
        Assert.Equal(100, MinstrelSkills.TargetDamage(mob, 100));
    }

    [Fact]
    public void SevereRainstormHitsWhatStandsInIt()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 14, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(MinstrelSkills.WM_SEVERE_RAINSTORM)!.CastEndPos2(env.Map, p, 14, 10, 5, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == MinstrelSkills.WM_SEVERE_RAINSTORM);
        env.Advance(1500);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void ReverberationSplashes()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var a = env.AddMob("ORC_ZOMBIE", 14, 10);
        var b = env.AddMob("ORC_ZOMBIE", 15, 11);
        var (ha, hb) = (Combat.Hp(a), Combat.Hp(b));
        env.Run(() => SkillImpls.Get(MinstrelSkills.WM_REVERBERATION)!.CastEndDamageId(env.Map, p, a, 5, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(a.IsDead || Combat.Hp(a) < ha);
        Assert.True(b.IsDead || Combat.Hp(b) < hb);
    }

    [Fact]
    public void DominionImpulseSetsOffReverberationUnits()
    {
        var env = new SkillEnv();
        var trapper = env.AddPlayer(30, 30, out _, baseLv: 99, dex: 99); // NPC_REVERBERATION is a monster skill; anyone can own the unit
        var p = Bard(env, 10, 10);
        var victim = env.AddMob("PORING", 15, 10);
        env.Run(() => SkillUnits.Place(env.Map, trapper, MinstrelSkills.NPC_REVERBERATION, 5, 14, 10, env.Clock.NowMs));
        var g = SkillUnits.Groups(env.Map).Single(g => g.SkillId == MinstrelSkills.NPC_REVERBERATION);
        var hp = Combat.Hp(victim);
        env.Run(() => SkillImpls.Get(MinstrelSkills.WM_DOMINION_IMPULSE)!.CastEndPos2(env.Map, p, 14, 10, 1, env.Clock.NowMs, 0));
        Assert.Equal(SkillUnits.UntUsedTraps, g.UnitId); // dominionimpulse.cpp:27-37
        Assert.True(SkillAttack.CheckTarget(trapper, victim, SkillUnits.TargetFlag(env.Data.Skills.Get(MinstrelSkills.NPC_REVERBERATION)!)), "target");
        env.Advance(1500); // the hit lands after the attack motion
        Assert.True(victim.IsDead || victim.Hp < hp); // NPC_REVERBERATION_ATK 50 ms later (skill.cpp:11415-11417)
    }

    [Fact]
    public void SoundBlendHitsAgainWhenItRunsOut()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var mob = env.AddMob("GOLEM", 12, 10);
        var hp = mob.Hp;
        env.Run(() => SkillImpls.Get(MinstrelSkills.TR_SOUNDBLEND)!.CastEndNoDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.True(mob.Sc.Has(MinstrelSc.SoundBlend));
        Assert.Equal(p.Id, mob.Sc.Get(MinstrelSc.SoundBlend)!.Val2);
        env.Advance(500);
        var afterFirst = mob.Hp;
        Assert.True(afterFirst < hp);
        env.Advance(10500); // level 1: 10 s
        Assert.False(mob.Sc.Has(MinstrelSc.SoundBlend));
        Assert.True(mob.IsDead || mob.Hp < afterFirst); // status.cpp:14009-14014
    }

    [Fact]
    public void VoiceOfSirenKeepsTheCharmedOffTheSinger()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.True(Combat.IsEnemy(mob, p));
        env.Run(() => StatusChange.Start(env.Map, p, mob, MinstrelSc.VoiceOfSiren, 10000, 1, p.Id, 0, 0, 10000, ScStart.NoAvoid));
        Assert.True(mob.Sc.Has(MinstrelSc.VoiceOfSiren));
        Assert.False(Combat.IsEnemy(mob, p)); // battle.cpp:7917-7920
        Assert.True(MinstrelSkills.SirenSparesTrap(mob, p, env.Data.Skills.Get(SkillIds.HT_LANDMINE)!)); // skill.cpp:6744
        Assert.False(MinstrelSkills.SirenSparesTrap(mob, p, env.Data.Skills.Get(SkillIds.MG_FIREWALL)!));
    }

    [Fact]
    public void GloomyDayRaisesSpAndFixedCast()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MinstrelSc.GloomyDay, 100, 1, 10000));
        Assert.Equal(130, MinstrelSkills.GloomyDaySp(p.Sc, 3, 100)); // + 10 % per level (skill.cpp:9817-9818)
        Assert.Equal(1500, MinstrelSkills.GloomyDayFixedCast(p.Sc, 3)); // skill.cpp:10362-10363
    }

    [Fact]
    public void UnlimitedHummingVoiceKeepsTheCastGoing()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        Assert.False(MinstrelSkills.NoCastCancel(env.Map, p));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MinstrelSc.UnlimitedHummingVoice, 100, 1, 10000));
        Assert.True(MinstrelSkills.NoCastCancel(env.Map, p)); // unit.cpp:3425-3428
    }

    [Fact]
    public void SongResistanceShortensVoiceOfSiren()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var t = env.AddPlayer(11, 10, out _, baseLv: 50);
        t.Character.JobLevel = 10;
        Assert.Equal(50 * 100 + 10 * 200, MinstrelSkills.TickDef2(t, MinstrelSc.VoiceOfSiren, t.Status)); // status.cpp:9848-9851
        var d = env.Run(() => StatusChange.ScDef(env.Map, p, t, MinstrelSc.VoiceOfSiren, 10000, 30000, ScStart.None, env.Data.StatusChanges.Get(MinstrelSc.VoiceOfSiren)));
        Assert.Equal(30000 - 7000, d);
    }

    [Fact]
    public void ReverberationUnitBreaksAndGoesOff()
    {
        var env = new SkillEnv();
        var trapper = env.AddPlayer(30, 30, out _, baseLv: 99, dex: 99);
        var victim = env.AddMob("PORING", 15, 10);
        env.Run(() => SkillUnits.Place(env.Map, trapper, MinstrelSkills.NPC_REVERBERATION, 5, 14, 10, env.Clock.NowMs));
        var g = SkillUnits.Groups(env.Map).Single(g => g.SkillId == MinstrelSkills.NPC_REVERBERATION);
        Assert.Equal(6, g.Units[0].Val1); // 1 + lv (skill.cpp:6272-6273)
        var su = env.Run(() => SkillUnitBlocks.Of(env.Map, g.Units[0])!);
        Assert.Equal(10, env.Run(() => SkillUnits.OnDamaged(env.Map, trapper, g.Units[0], 10))); // skill.cpp:7880
        var hp = Combat.Hp(victim);
        env.Advance(200);
        Assert.Equal(SkillUnits.UntUsedTraps, g.UnitId); // skill.cpp:12395-12404
        env.Advance(1500);
        Assert.True(victim.IsDead || victim.Hp < hp);
        Assert.DoesNotContain(g, SkillUnits.Groups(env.Map));
    }

    [Fact]
    public void ReverberationGoesOffWhenItRunsOut()
    {
        var env = new SkillEnv();
        var trapper = env.AddPlayer(30, 30, out _, baseLv: 99, dex: 99);
        env.Run(() => SkillUnits.Place(env.Map, trapper, MinstrelSkills.NPC_REVERBERATION, 1, 14, 10, env.Clock.NowMs));
        var g = SkillUnits.Groups(env.Map).Single(g => g.SkillId == MinstrelSkills.NPC_REVERBERATION);
        env.Advance(g.Limit + 150);
        Assert.Contains(g, SkillUnits.Groups(env.Map)); // skill.cpp:12311-12322: it goes off and stays 1 s
        Assert.Equal(SkillUnits.UntUsedTraps, g.UnitId);
        env.Advance(1200);
        Assert.DoesNotContain(g, SkillUnits.Groups(env.Map));
    }

    [Fact]
    public void ReverberationAlsoHitsAnIceWall()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var mob = env.AddMob("GOLEM", 15, 10);
        env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.WZ_ICEWALL, 1, 16, 10, env.Clock.NowMs));
        var wall = SkillUnits.Groups(env.Map).Single(g => g.SkillId == SkillIds.WZ_ICEWALL);
        var before = wall.Units.Where(u => u.Alive).Sum(u => (long)u.Val1);
        env.Run(() => SkillImpls.Get(MinstrelSkills.WM_REVERBERATION)!.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        env.Advance(1500);
        Assert.True(wall.Units.Where(u => u.Alive).Sum(u => (long)u.Val1) < before - 50 * 1); // BL_CHAR|BL_SKILL
    }

    [Fact]
    public void ReverberationAndSoundBlendTakeTheArrowElement()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var mob = env.AddMob("GOLEM", 15, 10);
        Assert.Equal(StatusCalcPort.BonusOf(p).ArrowEle, MinstrelSkills.Element(Combat.Side(p), MinstrelSkills.TR_SOUNDBLEND, 8));
        Assert.Equal(StatusCalcPort.BonusOf(p).ArrowEle, MinstrelSkills.Element(Combat.Side(p), MinstrelSkills.WM_REVERBERATION, 8));
        Assert.Equal(8, MinstrelSkills.Element(Combat.Side(mob), MinstrelSkills.WM_REVERBERATION, 8)); // monsters keep the skill's
        Assert.Equal(8, MinstrelSkills.Element(Combat.Side(p), MinstrelSkills.WM_METALICSOUND, 8));
    }

    [Fact]
    public void SevereRainstormLocksEquipmentAndRatioBonus()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        env.Run(() => SkillImpls.Get(MinstrelSkills.WM_SEVERE_RAINSTORM)!.CastEndPos2(env.Map, p, 14, 10, 5, env.Clock.NowMs, 0));
        Assert.True(MinstrelSkills.EquipLocked(p)); // severerainstorm.cpp:20
        int plain = 100, whip = 100;
        SkillImpls.Get(MinstrelSkills.WM_SEVERE_RAINSTORM_MELEE)!.CalculateSkillRatio(Side(p, 99), Side(p, 99), 5, ref plain, 0);
        SkillImpls.Get(MinstrelSkills.WM_SEVERE_RAINSTORM_MELEE)!.CalculateSkillRatio(Side(p, 99), Side(p, 99), 5, ref whip, 4);
        Assert.Equal(plain + 100, whip); // wd->miscflag & 4: + 20 * lv
        env.Advance(UnitSkill.Time(env.Map, MinstrelSkills.WM_SEVERE_RAINSTORM, 5) + 100);
        Assert.False(MinstrelSkills.EquipLocked(p));
    }

    [Fact]
    public void SaturdayNightFeverEndsAtLowHp()
    {
        var env = new SkillEnv();
        var t = env.AddPlayer(12, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, MinstrelSc.SaturdayNightFever, 100, 1, 60_000));
        Assert.True(t.Sc.Has(MinstrelSc.SaturdayNightFever));
        env.Run(() => Combat.StatusDamage(env.Map, null, t, t.Character.Hp - 150, 0));
        Assert.True(t.Sc.Has(MinstrelSc.SaturdayNightFever));
        env.Run(() => Combat.StatusDamage(env.Map, null, t, 60, 0));
        Assert.False(t.Sc.Has(MinstrelSc.SaturdayNightFever)); // status.cpp:1645-1646
    }

    [Fact]
    public void ValleyOfDeathRaisesTheDeadWithItsSpAsHp()
    {
        var env = new SkillEnv();
        var p = Bard(env, 10, 10);
        var dead = Bard(env, 12, 10, JobWanderer);
        dead.Character.Sp = 300;
        env.Run(() => Combat.StatusDamage(env.Map, p, dead, dead.Character.Hp + 100, 0));
        Assert.True(dead.IsDead);
        dead.Character.Sp = 300;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, dead, MinstrelSkills.WM_DEADHILLHERE, 5, env.Clock.NowMs, 0));
        Assert.False(dead.IsDead);
        Assert.Equal(300, dead.Character.Hp); // hp = max(sp, 1) (valleyofdeath.cpp:18)
        Assert.Equal(300 - 300 * 10 / 100, dead.Character.Sp); // sp -= sp * (60 - 10 * 5) %
        // a living target is left alone
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, dead, MinstrelSkills.WM_DEADHILLHERE, 5, env.Clock.NowMs, 0));
        Assert.Equal(270, dead.Character.Sp);
    }
}
