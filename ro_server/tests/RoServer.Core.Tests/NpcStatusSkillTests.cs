// Monster status / buff skills (Skills/NpcStatusSkills.cs). Expected values come from rathena (commit 1c33058):
// src/map/skills/npc/*.cpp and the status.cpp / battle.cpp lines cited on each test.
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

public sealed class NpcStatusSkillTests
{
    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    [Fact]
    public void NpcScMatchesStatusHpp()
    {
        var sc = SkillData_.StatusChanges;
        Assert.Equal(NpcSc.Hallucination, sc.IdOf("SC_HALLUCINATION"));
        Assert.Equal(NpcSc.Keeping, sc.IdOf("SC_KEEPING"));
        Assert.Equal(NpcSc.Barrier, sc.IdOf("SC_BARRIER"));
        Assert.Equal(NpcSc.Armor, sc.IdOf("SC_ARMOR"));
        Assert.Equal(NpcSc.ChangeUndead, sc.IdOf("SC_CHANGEUNDEAD"));
        Assert.Equal(NpcSc.ElementalChange, sc.IdOf("SC_ELEMENTALCHANGE"));
        Assert.Equal(NpcSc.ArmorChange, sc.IdOf("SC_ARMORCHANGE"));
        Assert.Equal(NpcSc.CriticalWound, sc.IdOf("SC_CRITICALWOUND"));
        Assert.Equal(NpcSc.MagicMirror, sc.IdOf("SC_MAGICMIRROR"));
        Assert.Equal(NpcSc.SlowCast, sc.IdOf("SC_SLOWCAST"));
        Assert.Equal(NpcSc.HellPower, sc.IdOf("SC_HELLPOWER"));
        Assert.Equal(NpcSc.Invincible, sc.IdOf("SC_INVINCIBLE"));
        Assert.Equal(NpcSc.MaxPain, sc.IdOf("SC_MAXPAIN"));
        Assert.Equal(NpcSc.NpcHallucinationWalk, sc.IdOf("SC_NPC_HALLUCINATIONWALK"));
        Assert.Equal(NpcSc.WideWeb, sc.IdOf("SC_WIDEWEB"));
        Assert.Equal(NpcSc.WeaponBreaker, sc.IdOf("SC_WEAPONBREAKER"));
        Assert.Equal(NpcSc.GradualGravity, sc.IdOf("SC_GRADUAL_GRAVITY"));
        Assert.Equal(NpcSc.AllStatDown, sc.IdOf("SC_ALL_STAT_DOWN"));
        Assert.Equal(NpcSc.DamageHeal, sc.IdOf("SC_DAMAGE_HEAL"));
        Assert.Equal(NpcSc.RelieveOn, sc.IdOf("SC_RELIEVE_ON"));
        Assert.Equal(NpcSc.RelieveOff, sc.IdOf("SC_RELIEVE_OFF"));
        Assert.Equal(NpcSc.PowerUp, sc.IdOf("SC_POWERUP"));
        Assert.Equal(NpcSc.AgiUp, sc.IdOf("SC_AGIUP"));
    }

    [Fact]
    public void EveryPortedNpcSkillHasAClass()
    {
        foreach (var id in new[] { NpcStatusSkills.NPC_WIDESILENCE, NpcStatusSkills.NPC_POWERUP, NpcStatusSkills.NPC_STONESKIN,
                     NpcStatusSkills.NPC_CHANGEUNDEAD, NpcStatusSkills.NPC_INVINCIBLE, NpcStatusSkills.NPC_CHEAL, NpcStatusSkills.NPC_DRAGONFEAR })
            Assert.NotNull(SkillImpls.Get(id));
        Assert.Equal("NPC_WIDESILENCE", SkillData_.Skills.Get(NpcStatusSkills.NPC_WIDESILENCE)!.Name);
        Assert.Equal("NPC_DEADLYCURSE2", SkillData_.Skills.Get(NpcStatusSkills.NPC_DEADLYCURSE2)!.Name);
    }

    /// <summary>widesilence.cpp: every enemy within skill_get_splash (2 at lv 1) gets SC_SILENCE; the one 5 cells away does not.</summary>
    [Fact]
    public void WideSilenceHitsPlayersInRange()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var near = env.AddPlayer(21, 21, out _);
        var far = env.AddPlayer(25, 20, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_WIDESILENCE, 1, env.Map.Now, 0));
        Assert.True(near.Sc.Has(Sc.Silence));
        Assert.False(far.Sc.Has(Sc.Silence));
        Assert.False(mob.Sc.Has(Sc.Silence)); // BCT_ENEMY: not the caster
    }

    /// <summary>The cast goes through unit_skilluse_id for a monster caster (NPC_WIDESTUN, self target).</summary>
    [Fact]
    public void WideStunThroughTheCastFlow()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var near = env.AddPlayer(20, 21, out _);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, mob, mob.Id, NpcStatusSkills.NPC_WIDESTUN, 5, casttime: 0)));
        env.Advance(1); // the cast ends on the next timer (stun lasts skill_get_time2, so check right away)
        Assert.True(near.Sc.Has(Sc.Stun));
    }

    /// <summary>
    /// NPC_POWERUP: sc_start2(200, 100) (powerup.cpp); HIT += HIT * 100% (status.cpp:7567-7568), atkpercent + 200 (battle.cpp:4376-4377).
    /// NPC_AGIUP: sc_start2(50, 100) (agilityup.cpp); FLEE doubled (status.cpp:7675-7676), haste 50 (8147-8148).
    /// </summary>
    [Fact]
    public void PowerUpAndAgiUpChangeTheMonsterStatus()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var hit = mob.Status.Hit;
        var flee = mob.Status.Flee;
        var speed = mob.Status.Speed;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_POWERUP, 1, env.Map.Now, 0));
        Assert.Equal(200, mob.Sc.Get(NpcSc.PowerUp)!.Val1);
        Assert.Equal(hit * 2, mob.Status.Hit);
        Assert.Equal(300, StatusChangeCalc.AtkPercent(mob.Sc));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_AGIUP, 1, env.Map.Now, 0));
        Assert.Equal(flee * 2, mob.Status.Flee);
        Assert.Equal(speed * 50 / 100, mob.Status.Speed);
    }

    /// <summary>
    /// NPC_STONESKIN: SC_ARMORCHANGE val2 = 20, val3 = -20 a level, 6-10 as 1-5 (status.cpp:11766-11779): at level 3 weapon
    /// damage -60%, magic +60% (battle.cpp:1854-1860). NPC_ANTIMAGIC the other way round.
    /// </summary>
    [Fact]
    public void StoneSkinAndAntiMagicChangeTheDamage()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_STONESKIN, 3, env.Map.Now, 0));
        Assert.Equal(40, StatusDamage.Reduce(mob, 0x01, 100, 0));
        Assert.Equal(160, StatusDamage.Reduce(mob, 0x02, 100, 0));
        env.Run(() => StatusChange.End(env.Map, mob, NpcSc.ArmorChange));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_ANTIMAGIC, 6, env.Map.Now, 0)); // as level 1
        Assert.Equal(120, StatusDamage.Reduce(mob, 0x01, 100, 0));
        Assert.Equal(80, StatusDamage.Reduce(mob, 0x02, 100, 0));
    }

    /// <summary>NPC_DEFENDER: SC_ARMOR divides long range weapon damage by 8 (status.cpp:11737-11742, battle.cpp:1875-1877), speed at least 200.</summary>
    [Fact]
    public void DefenderCutsRangedWeaponDamage()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_DEFENDER, 1, env.Map.Now, 0));
        Assert.Equal(100, StatusDamage.Reduce(mob, 0x01 | 0x40, 800, 0)); // BF_WEAPON | BF_LONG
        Assert.Equal(800, StatusDamage.Reduce(mob, 0x01 | 0x10, 800, 0)); // BF_WEAPON | BF_SHORT
        Assert.True(mob.Status.Speed >= 200);
    }

    /// <summary>NPC_CHANGEFIRE lv 2: SC_ELEMENTALCHANGE val1 2, val2 ELE_FIRE (fireattributechange.cpp, status.cpp:8788-8817).</summary>
    [Fact]
    public void ChangeFireMakesTheMonsterFire2()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_CHANGEFIRE, 2, env.Map.Now, 0));
        Assert.Equal(3, mob.Status.DefEle); // ELE_FIRE
        Assert.Equal(2, mob.Status.EleLv);
    }

    /// <summary>SC_CHANGEUNDEAD makes the target undead 1 (status.cpp:8786-8787, 8814-8815), even over SC_ELEMENTALCHANGE.</summary>
    [Fact]
    public void ChangeUndeadMakesTheTargetUndead()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var p = env.AddPlayer(21, 20, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, p, NpcSc.ChangeUndead, 100, 1, 60000));
        Assert.Equal(9, p.Status.DefEle);
        Assert.Equal(1, p.Status.EleLv);
        env.Run(() => StatusChange.ScStart2(env.Map, mob, mob, NpcSc.ElementalChange, 100, 2, 3, 60000));
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, NpcSc.ChangeUndead, 100, 1, 60000));
        Assert.Equal(9, mob.Status.DefEle);
    }

    /// <summary>NPC_INVINCIBLE: is_infinite_defense makes every weapon hit 1 (battle.cpp:2910-2912, 5452); NPC_INVINCIBLEOFF ends it.</summary>
    [Fact]
    public void InvincibleMakesHitsDealOne()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var p = env.AddPlayer(21, 20, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_INVINCIBLE, 1, env.Map.Now, 0));
        Assert.True(mob.Sc.Has(NpcSc.Invincible));
        Assert.Equal(200, StatusChangeCalc.AtkPercent(mob.Sc)); // atkpercent + 100 (battle.cpp:4384-4385)
        var hit = env.Run(() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, new ZeroRandom()));
        Assert.Equal(1, hit.Total);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_INVINCIBLEOFF, 1, env.Map.Now, 0));
        Assert.False(mob.Sc.Has(NpcSc.Invincible));
    }

    /// <summary>NPC_KEEPING: DEF 90 (status.cpp:7759-7760) and the monster cannot act until it ends (status.cpp:10835-10845, 13520-13527).</summary>
    [Fact]
    public void KeepingSetsDefAndBlocksActions()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_KEEPING, 1, env.Map.Now, 0));
        Assert.Equal(90, mob.Status.Def);
        Assert.Equal(env.Map.Now + 30000, mob.CanActTick);
        env.Run(() => StatusChange.End(env.Map, mob, NpcSc.Keeping));
        Assert.Equal(env.Map.Now, mob.CanActTick);
    }

    /// <summary>NPC_BARRIER: a damaging hit does div damage (battle.cpp:1729-1730).</summary>
    [Fact]
    public void BarrierTakesOneAHit()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var p = env.AddPlayer(21, 20, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_BARRIER, 1, env.Map.Now, 0));
        var hit = env.Run(() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, new ZeroRandom()));
        Assert.Equal(1, hit.Total);
    }

    /// <summary>NPC_STOP: both stopped, ending one ends the other (stop.cpp, status.cpp:13790-13804).</summary>
    [Fact]
    public void StopHoldsBothAndEndsTogether()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var p = env.AddPlayer(21, 20, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, p, NpcStatusSkills.NPC_STOP, 1, env.Map.Now, 0));
        Assert.Equal(mob.Id, p.Sc.Get(Sc.Stop)!.Val2);
        Assert.Equal(p.Id, mob.Sc.Get(Sc.Stop)!.Val2);
        env.Run(() => StatusChange.End(env.Map, p, Sc.Stop));
        Assert.False(mob.Sc.Has(Sc.Stop));
    }

    /// <summary>NPC_ALL_STAT_DOWN lv 1: val2 = 20 * 1 - 10 = 10 below max level (status.cpp:11214-11219), off every stat (6813-7162).</summary>
    [Fact]
    public void AllStatDownLowersStats()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var p = env.AddPlayer(21, 20, out _, intStat: 50, dex: 50);
        var dex = p.Status.Dex;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, p, NpcStatusSkills.NPC_ALL_STAT_DOWN, 1, env.Map.Now, 0));
        Assert.Equal(10, p.Sc.Get(NpcSc.AllStatDown)!.Val2);
        Assert.Equal(dex - 10, p.Status.Dex);
    }

    /// <summary>NPC_CHEAL: Heal lv 10 on the monsters around, not on players (npccoluceoheal.cpp).</summary>
    [Fact]
    public void ColuceoHealHealsMonsters()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var other = env.AddMob("PORING", 21, 20);
        env.Run(() => Combat.StatusDamage(env.Map, null, other, 20, 0));
        var hp = other.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_CHEAL, 1, env.Map.Now, 0));
        Assert.True(other.Hp > hp);
    }
}
