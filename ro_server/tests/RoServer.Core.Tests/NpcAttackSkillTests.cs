// Monster (NPC_*) damage skills (Skills/NpcAttackSkills.cs, NpcAttackSkills2.cs). Expected values come from rathena
// (commit 1c33058); the files and lines are cited on each test.
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

public sealed class NpcAttackSkillTests
{
    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    private static int Ratio(SkillEnv env, Unit src, Unit target, int skillId, int lv) => env.Run(() =>
    {
        var r = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref r, 0);
        return r;
    });

    private static int Hit(SkillEnv env, Unit src, Unit target, int skillId, int hit) => env.Run(() =>
    {
        var h = hit;
        SkillImpls.Get(skillId)!.ModifyHitRate(Combat.Side(src), Combat.Side(target), 1, ref h);
        return h;
    });

    [Fact]
    public void EveryPortedSkillHasAnImpl()
    {
        int[] ids =
        [
            NpcAttackSkills.NPC_COMBOATTACK, NpcAttackSkills.NPC_CRITICALSLASH, NpcAttackSkills.NPC_GUIDEDATTACK, NpcAttackSkills.NPC_RANGEATTACK,
            NpcAttackSkills.NPC_PIERCINGATT, NpcAttackSkills.NPC_SPLASHATTACK, NpcAttackSkills.NPC_RANDOMATTACK, NpcAttackSkills.NPC_FIREATTACK,
            NpcAttackSkills.NPC_WATERATTACK, NpcAttackSkills.NPC_GROUNDATTACK, NpcAttackSkills.NPC_WINDATTACK, NpcAttackSkills.NPC_POISONATTACK,
            NpcAttackSkills.NPC_HOLYATTACK, NpcAttackSkills.NPC_DARKNESSATTACK, NpcAttackSkills.NPC_TELEKINESISATTACK, NpcAttackSkills.NPC_UNDEADATTACK,
            NpcAttackSkills.NPC_STUNATTACK, NpcAttackSkills.NPC_CURSEATTACK, NpcAttackSkills.NPC_BLINDATTACK, NpcAttackSkills.NPC_POISON,
            NpcAttackSkills.NPC_SILENCEATTACK, NpcAttackSkills.NPC_SLEEPATTACK, NpcAttackSkills.NPC_PETRIFYATTACK, NpcAttackSkills.NPC_BLEEDING,
            NpcAttackSkills.NPC_BLEEDING2, NpcAttackSkills.NPC_CRITICALWOUND, NpcAttackSkills.NPC_ARMORBRAKE, NpcAttackSkills.NPC_SHIELDBRAKE,
            NpcAttackSkills.NPC_HELMBRAKE, NpcAttackSkills.NPC_BLOODDRAIN, NpcAttackSkills.NPC_ENERGYDRAIN, NpcAttackSkills.NPC_VAMPIRE_GIFT,
            NpcAttackSkills.NPC_LICK, NpcAttackSkills.NPC_MENTALBREAKER, NpcAttackSkills.NPC_DARKSTRIKE, NpcAttackSkills.NPC_DARKTHUNDER,
            NpcAttackSkills.NPC_DARKCROSS, NpcAttackSkills.NPC_MAGICALATTACK, NpcAttackSkills.NPC_HELLJUDGEMENT, NpcAttackSkills.NPC_HELLJUDGEMENT2,
            NpcAttackSkills.NPC_EARTHQUAKE, NpcAttackSkills.NPC_PULSESTRIKE, NpcAttackSkills.NPC_PULSESTRIKE2, NpcAttackSkills.NPC_SELFDESTRUCTION,
            NpcAttackSkills.NPC_SUICIDE, NpcAttackSkills.NPC_FIREBREATH, NpcAttackSkills.NPC_ICEBREATH, NpcAttackSkills.NPC_ICEBREATH2,
            NpcAttackSkills.NPC_THUNDERBREATH, NpcAttackSkills.NPC_ACIDBREATH, NpcAttackSkills.NPC_DARKNESSBREATH, NpcAttackSkills.NPC_DARKBREATH,
            NpcAttackSkills.NPC_DRAGONBREATH, NpcAttackSkills.NPC_WIDESOULDRAIN, NpcAttackSkills.NPC_WIDESUCK, NpcAttackSkills.NPC_CLOUD_KILL,
            NpcAttackSkills.NPC_JACKFROST, NpcAttackSkills.NPC_STORMGUST2, NpcAttackSkills.NPC_COMET, NpcAttackSkills.NPC_RAINOFMETEOR,
            NpcAttackSkills.NPC_PSYCHIC_WAVE, NpcAttackSkills.NPC_DANCINGBLADE, NpcAttackSkills.NPC_DARKPIERCING, NpcAttackSkills.NPC_MAGMA_ERUPTION,
            NpcAttackSkills.NPC_IGNITIONBREAK, NpcAttackSkills.NPC_POISON_BUSTER, NpcAttackSkills.NPC_VENOMIMPRESS, NpcAttackSkills.NPC_ARROWSTORM,
            NpcAttackSkills.NPC_RAYOFGENESIS, NpcAttackSkills.NPC_FATALMENACE, NpcAttackSkills.NPC_PHANTOMTHRUST, NpcAttackSkills.NPC_ELECTRICWALK,
            NpcAttackSkills.NPC_FIREWALK, NpcAttackSkills.NPC_GROUNDDRIVE, NpcAttackSkills.NPC_FIRESTORM, NpcAttackSkills.NPC_KILLING_AURA,
            NpcAttackSkills.NPC_MAXPAIN_ATK, NpcAttackSkills.NPC_EXPULSION, NpcAttackSkills.ITM_TOMAHAWK,
        ];
        Assert.DoesNotContain(ids, id => SkillImpls.Get(id) is null);
    }

    [Fact]
    public void SkillRatiosFollowTheNpcFiles()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(11, 10, out _);
        Assert.Equal(300, Ratio(env, mob, p, NpcAttackSkills.NPC_FIREATTACK, 3)); // fireattributeattack.cpp: += 100 * (lv - 1)
        Assert.Equal(200, Ratio(env, mob, p, NpcAttackSkills.NPC_COMBOATTACK, 4)); // multistageattack.cpp: += 25 * lv
        Assert.Equal(75, Ratio(env, mob, p, NpcAttackSkills.NPC_PIERCINGATT, 1)); // piercingattack.cpp: += -25
        Assert.Equal(205, Ratio(env, mob, p, NpcAttackSkills.NPC_DARKCROSS, 3)); // crossofdarkness.cpp: += 35 * lv
        Assert.Equal(2100, Ratio(env, mob, p, NpcAttackSkills.NPC_DRAGONBREATH, 3)); // npcdragonbreath.cpp: += 500 + 500 * lv
        Assert.Equal(1600, Ratio(env, mob, p, NpcAttackSkills.NPC_DRAGONBREATH, 7)); // += 500 + 500 * (lv - 5)
        Assert.Equal(300, Ratio(env, mob, p, NpcAttackSkills.NPC_VAMPIRE_GIFT, 7)); // vampiregift.cpp: += ((lv - 1) % 5 + 1) * 100
        Assert.Equal(1000, Ratio(env, mob, p, NpcAttackSkills.NPC_IGNITIONBREAK, 1)); // npcignitionbreak.cpp: distance 1 < 2: -100 + 500 * (lv + 1)
        Assert.Equal(1000, Ratio(env, mob, p, NpcAttackSkills.NPC_ARROWSTORM, 1)); // npcarrowstorm.cpp: += 900 below level 5
        Assert.Equal(1500, Ratio(env, mob, p, NpcAttackSkills.NPC_POISON_BUSTER, 1)); // npcpoisonbuster.cpp: += -100 + 1500 * lv
        Assert.Equal(300, Ratio(env, mob, p, NpcAttackSkills.NPC_FIRESTORM, 1)); // firestorm.cpp: += 200
        Assert.Equal(125, Ratio(env, mob, p, NpcAttackSkills.NPC_GROUNDDRIVE, 1)); // grounddrive.cpp: RENEWAL += 25
    }

    [Fact]
    public void CometRatioDropsWithTheDistanceFromItsCentre()
    {
        // comet2.cpp: i = distance(target, comet centre) / 2 capped to 1..4; ratio = 2500 + (lv - i + 1) * 500
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 5, 5);
        var p = env.AddPlayer(20, 20, out _);
        long limit = 0;
        var flag = 0;
        env.Run(() => NpcAttackSkills.BeforePlace(env.Map, mob, NpcAttackSkills.NPC_COMET, 20, 20, ref limit, ref flag));
        Assert.Equal(3000, Ratio(env, mob, p, NpcAttackSkills.NPC_COMET, 1)); // i = 0 -> 1
        env.Run(() => NpcAttackSkills.BeforePlace(env.Map, mob, NpcAttackSkills.NPC_COMET, 28, 20, ref limit, ref flag));
        Assert.Equal(1500, Ratio(env, mob, p, NpcAttackSkills.NPC_COMET, 1)); // i = 8 / 2 = 4: 2500 + (1 - 4 + 1) * 500
    }

    [Fact]
    public void HitRateIsRaisedByAFifthOrDoubled()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(11, 10, out _);
        Assert.Equal(120, Hit(env, mob, p, NpcAttackSkills.NPC_STUNATTACK, 100)); // stunattack.cpp: hit_rate += hit_rate * 20 / 100
        Assert.Equal(60, Hit(env, mob, p, NpcAttackSkills.NPC_WATERATTACK, 50)); // waterattributeattack.cpp
        Assert.Equal(100, Hit(env, mob, p, NpcAttackSkills.NPC_FIREBREATH, 50)); // firebreath.cpp: hit_rate *= 2
        Assert.Equal(50, Hit(env, mob, p, NpcAttackSkills.NPC_CRITICALSLASH, 50)); // a plain WeaponSkillImpl
    }

    [Fact]
    public void CriticalSlashAlwaysCrits()
    {
        // battle.cpp:3022: is_attack_critical returns true for NPC_CRITICALSLASH
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(11, 10, out _);
        var wd = env.Run(() => WeaponAttack.Calc(Combat.Side(mob), Combat.Side(p), env.Data, new ZeroRandom(), NpcAttackSkills.NPC_CRITICALSLASH, 1));
        Assert.Equal(DamageType.Critical, wd.Type);
    }

    [Fact]
    public void MentalBreakerTakesAShareOfTheMaxSp()
    {
        // spiritdestruction.cpp: status_percent_damage(src, target, 0, -12, false) at level 1: 12 % of max SP
        // (status.cpp:1925-1928: apply_rate(max_sp, 12), at least 1)
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(11, 10, out _);
        env.Run(() => { p.Status.MaxSp = 500; p.Character.Sp = 400; });
        env.Run(() => SkillImpls.Get(NpcAttackSkills.NPC_MENTALBREAKER)!.ApplyAdditionalEffects(env.Map, mob, p, 1, env.Map.Now,
            (int)BattleFlagType.Weapon, DamageLevel.Def));
        Assert.Equal(400 - 60, p.Character.Sp);
        // widesouldrain.cpp: flag&1 hits take (lv % 5) * 20 % of the current SP: level 1, 20 % of 340
        env.Run(() => SkillImpls.Get(NpcAttackSkills.NPC_WIDESOULDRAIN)!.CastEndNoDamageId(env.Map, mob, p, 1, env.Map.Now, 1));
        Assert.Equal(340 - 68, p.Character.Sp);
    }

    [Fact]
    public void CriticalWoundAlwaysStarts()
    {
        // criticalwounds.cpp: sc_start(SC_CRITICALWOUND, 100, lv, skill_get_time2) (Duration2 30000)
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(11, 10, out _);
        env.Run(() => SkillImpls.Get(NpcAttackSkills.NPC_CRITICALWOUND)!.ApplyAdditionalEffects(env.Map, mob, p, 1, env.Map.Now,
            (int)BattleFlagType.Weapon, DamageLevel.Def));
        Assert.True(p.Sc.Has(253));
    }

    [Fact]
    public void EarthquakeAndDarkBreathMagicBase()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(11, 10, out _);
        var (eq, db, expectedEq, expectedDb) = env.Run(() =>
        {
            var s = Combat.Side(mob);
            var rhw = s.Status.Rhw;
            // battle.cpp:5951 battle_calc_base_damage with rnd 0: min(atk, atk2) + batk; then MATK_RATE(200 + 100 * lv + 100 * (lv / 2)
            // + (lv > 4 ? 100 : 0)) = 300 % at level 1; NK_SPLASHSPLIT with 3 targets: / 3 (NPC_EARTHQUAKE_FLAG 0x800 removed first)
            long baseDmg = Math.Min(rhw.Atk, rhw.Atk2) + s.Status.Batk;
            var e = NpcAttackSkills.MagicBase(s, Combat.Side(p), env.Data, new ZeroRandom(), NpcAttackSkills.NPC_EARTHQUAKE, 1, 3 | 0x800)!.Value;
            // battle.cpp:5927-5929: target HP * (100 / (2 * (6 - lv))) / 100 = 10 % at level 1
            var d = NpcAttackSkills.MagicBase(s, Combat.Side(p), env.Data, new ZeroRandom(), NpcAttackSkills.NPC_DARKBREATH, 1, 0)!.Value;
            return (e, d, baseDmg * 300 / 100 / 3, (long)p.Character.Hp * 10 / 100);
        });
        Assert.Equal(expectedEq, eq);
        Assert.Equal(expectedDb, db);
    }

    [Fact]
    public void AMonsterBreathesFireOnAPlayer()
    {
        var env = new SkillEnv(seed: 3);
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(13, 10, out _);
        env.Run(() => { p.Character.MaxHp = p.Character.Hp = 100_000; });
        var hp = p.Character.Hp;
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, mob, p.Id, NpcAttackSkills.NPC_FIREBREATH, 5, casttime: 0)));
        env.Advance(3000);
        Assert.True(p.Character.Hp < hp); // the band towards the player hits it (double hit rate, firebreath.cpp)
    }

    [Fact]
    public void SelfDestructionHitsForTheCastersHpAndKillsIt()
    {
        // suicidebombing.cpp + battle.cpp:6403-6405 (misc damage = the caster's HP) + skill.cpp:2990-2994 (no delay)
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(12, 10, out _);
        env.Run(() => { p.Character.MaxHp = p.Character.Hp = 100_000; });
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, mob, mob.Id, NpcAttackSkills.NPC_SELFDESTRUCTION, 1, casttime: 0)));
        env.Advance(100);
        Assert.True(p.Character.Hp < 100_000);
        Assert.True(mob.IsDead);
    }

    [Fact]
    public void EarthquakeUnitHitsAPlayerAround()
    {
        // earthquake.cpp places UNT_EARTHQUAKE; skill.cpp:7038-7041 hits each interval (300 ms, Duration1 910)
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(12, 10, out _);
        env.Run(() => { p.Character.MaxHp = p.Character.Hp = 100_000; });
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, mob, mob.Id, NpcAttackSkills.NPC_EARTHQUAKE, 1, casttime: 0)));
        env.Advance(1500);
        Assert.True(p.Character.Hp < 100_000);
    }

    [Fact]
    public void BloodDrainHealsTheCaster()
    {
        // suckingblood.cpp: the damage dealt is healed (IgnoreFlee: always hits)
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var p = env.AddPlayer(11, 10, out _);
        env.Run(() => { p.Character.MaxHp = p.Character.Hp = 100_000; Combat.StatusDamage(env.Map, null, mob, Combat.MaxHp(mob) - 1, 0); });
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, mob, p.Id, NpcAttackSkills.NPC_BLOODDRAIN, 1, casttime: 0)));
        env.Advance(2000);
        var dealt = 100_000 - p.Character.Hp;
        Assert.True(dealt > 0);
        Assert.Equal(Math.Min(Combat.MaxHp(mob), 1 + dealt), Combat.Hp(mob));
    }
}
