// Inquisitor skills. Ported from rathena src/map/skills/acolyte/firstbrand.cpp, secondflame.cpp, secondfaith.cpp,
// secondjudgement.cpp, thirdpunish.cpp, thirdflamebomb.cpp, thirdconsecration.cpp, oleumsanctum.cpp,
// massiveflameblaster.cpp, explosionblaster.cpp, blazingflameblast.cpp and skill_factory_acolyte.cpp:234-267
// (IQ_FIRM_FAITH, IQ_FIRST_FAITH_POWER, IQ_JUDGE, IQ_POWERFUL_FAITH, IQ_SINCERE_FAITH, IQ_THIRD_EXOR_FLAME are
// StatusSkillImpl) (commit 1c33058), GPL-3.0.
// AP costs are generic (Status/ApPort.cs reads skill_db Requires.ApCost).
// The statuses (status.cpp): start values 12808-12819 (SC_POWERFUL_FAITH ATK / P.ATK, SC_FIRM_FAITH max HP / RES,
//   SC_SINCERE_FAITH ASPD / perfect hit), WATK 7416-7417, P.ATK 8553-8554, RES 8629-8630, max HP rate 3244-3245,
//   perfect hit 4896-4897, fixed ASPD 8391-8392; the faith series and the brands end each other (db/re/status.yml
//   EndOnStart, generic). IQ_WILL_OF_FAITH with a knuckle: + ATK and - damage against undead and demons
//   (status.cpp:4718-4730). SC_HOLY_OIL: ranged weapon hits on the target + 3 % per level (battle.cpp:1807-1808).
// The faith stages: skill_check_condition_castbegin 8969-8983 (Second Faith / Third Punish need First Faith Power,
//   Judge or Third Exor Flame; Second Judgement / Third Consecration need Judge or Third Exor Flame; Second Flame /
//   Third Flame Bomb need Third Exor Flame; no message), skill_castend_id_check 4724-4735 (the second skills need a
//   brand on the target, the third skills the second brand: USESKILL_FAIL_LEVEL), and the Sura spheres they make free
//   in skill_get_requirement 10021-10041 (Fallen Empire, Tiger Cannon, Rampage Blaster, Ride in Lightning, Flash Combo).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Inquisitor sc_type values (status.hpp).</summary>
public static class InquisitorSc
{
    public const int PowerfulFaith = 844, SincereFaith = 845, FirmFaith = 846, HolyOil = 847, FirstBrand = 848, SecondBrand = 849,
        SecondJudge = 850, ThirdExorFlame = 851, FirstFaithPower = 852, MassiveFBlaster = 853, RaisingDragon = 417;
}

public static class InquisitorSkills
{
    public const int IQ_POWERFUL_FAITH = 5238, IQ_FIRM_FAITH = 5239, IQ_WILL_OF_FAITH = 5240, IQ_OLEUM_SANCTUM = 5241,
        IQ_SINCERE_FAITH = 5242, IQ_MASSIVE_F_BLASTER = 5243, IQ_EXPOSION_BLASTER = 5244, IQ_FIRST_BRAND = 5245,
        IQ_FIRST_FAITH_POWER = 5246, IQ_JUDGE = 5247, IQ_SECOND_FLAME = 5248, IQ_SECOND_FAITH = 5249, IQ_SECOND_JUDGEMENT = 5250,
        IQ_THIRD_PUNISH = 5251, IQ_THIRD_FLAME_BOMB = 5252, IQ_THIRD_CONSECRATION = 5253, IQ_THIRD_EXOR_FLAME = 5254,
        IQ_BLAZING_FLAME_BLAST = 6519;
    private const int RC_BRUTE = 2, RC_DEMON = 6;

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[] { IQ_FIRM_FAITH, IQ_FIRST_FAITH_POWER, IQ_JUDGE, IQ_POWERFUL_FAITH, IQ_SINCERE_FAITH, IQ_THIRD_EXOR_FLAME })
            add(new StatusSkillImpl(id));
        add(new Brand(IQ_FIRST_BRAND, (s, _, lv) => -100 + 1200 * lv + 5 * s.Status.Pow, InquisitorSc.FirstBrand));
        add(new Brand(IQ_SECOND_FLAME, (s, _, lv) => -100 + 200 + 2900 * lv + 9 * s.Status.Pow, InquisitorSc.SecondBrand));
        add(new Brand(IQ_SECOND_FAITH, (s, _, lv) => -100 + 100 + 2300 * lv + 5 * s.Status.Pow, InquisitorSc.SecondBrand));
        add(new Brand(IQ_SECOND_JUDGEMENT, (s, _, lv) => -100 + 2000 + 500 * lv + 7 * s.Status.Pow, InquisitorSc.SecondBrand));
        add(new Brand(IQ_THIRD_CONSECRATION, (s, _, lv) => -100 + 1250 * lv + 10 * s.Status.Pow, -InquisitorSc.SecondBrand));
        add(new ThirdPunish());
        add(new ThirdFlameBomb());
        add(new OleumSanctum());
        add(new MassiveFlameBlaster());
        add(new ExplosionBlaster());
        add(new BlazingFlameBlast());
    }

    /// <summary>A splash skill that shows its animation on the target, then puts on (positive) or takes off (negative) a brand.</summary>
    public class Brand(int skillId, Func<BattleUnit, BattleUnit, int, int> add, int brand) : SplashSkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => FaithStage(p.Sc, SkillId);

        public override SkillFail? CheckTarget(Unit src, Unit target) => BrandOk(target.Sc, SkillId) ? null : SkillFail.Level;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += add(src, target, lv);
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (brand > 0) StatusChange.ScStart1(map, src, target, brand, 100, lv, UnitSkill.Time(map, SkillId, lv));
            else if (brand < 0) StatusChange.End(map, target, -brand);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>IQ_THIRD_PUNISH: also fills the spirit spheres (5, more under SC_RAISINGDRAGON).</summary>
    public sealed class ThirdPunish() : Brand(IQ_THIRD_PUNISH, (s, _, lv) => -100 + 450 + 1800 * lv + 10 * s.Status.Pow, -InquisitorSc.SecondBrand)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            base.BeforeSplashSearch(map, src, target, lv, tick);
            if (src is not Player sd) return;
            var limit = 5 + (src.Sc.Get(InquisitorSc.RaisingDragon)?.Val1 ?? 0);
            for (var i = 0; i < limit; i++) SpiritBalls.Add(map, sd, UnitSkill.Time(map, SkillId, lv), limit);
        }
    }

    /// <summary>IQ_THIRD_FLAME_BOMB: + 20 % of max HP; every 5 spheres past the first 5 add a hit (at most 3).</summary>
    public sealed class ThirdFlameBomb() : Brand(IQ_THIRD_FLAME_BOMB, (s, _, lv) => -100 + 650 * lv + 10 * s.Status.Pow + s.Status.MaxHp * 20 / 100,
        -InquisitorSc.SecondBrand)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => d.Div = Math.Min(d.Div + d.MiscFlag, 3);

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            base.BeforeSplashSearch(map, src, target, lv, tick);
            if (src is Player sd && sd.SkillState.SpiritBall / 5 > 1) SkillAttack.AreaTemp[0] = sd.SkillState.SpiritBall / 5 - 1;
        }
    }

    /// <summary>IQ_OLEUM_SANCTUM: a splash from the target that puts on SC_HOLY_OIL.</summary>
    public sealed class OleumSanctum() : Brand(IQ_OLEUM_SANCTUM, (s, _, lv) => -100 + 500 + 2000 * lv + 5 * s.Status.Pow, InquisitorSc.HolyOil)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) { }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>IQ_MASSIVE_F_BLASTER: the caster gets its status, then a splash; + 150 * lv on brutes and demons.</summary>
    public sealed class MassiveFlameBlaster() : Brand(IQ_MASSIVE_F_BLASTER,
        (s, t, lv) => -100 + 2500 * lv + 15 * s.Status.Pow + (t.Race is RC_BRUTE or RC_DEMON ? 150 * lv : 0), 0)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) { }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (map.Data!.Skills.Get(SkillId)?.Sc is int sc and >= 0)
                StatusChange.ScStart1(map, src, target, sc, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>IQ_EXPOSION_BLASTER: + 950 * lv on a target with SC_HOLY_OIL.</summary>
    public sealed class ExplosionBlaster() : Brand(IQ_EXPOSION_BLASTER,
        (s, t, lv) => -100 + 450 + 2600 * lv + 10 * s.Status.Pow + (t.Unit?.Sc.Has(InquisitorSc.HolyOil) == true ? 950 * lv : 0), 0)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) { }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>IQ_BLAZING_FLAME_BLAST: a single weapon hit, + 1500 + 400 * lv under SC_MASSIVE_F_BLASTER.</summary>
    public sealed class BlazingFlameBlast() : WeaponSkillImpl(IQ_BLAZING_FLAME_BLAST)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 2000 + 3800 * lv + 10 * src.Status.Pow;
            if (src.Unit?.Sc.Has(InquisitorSc.MassiveFBlaster) == true) ratio += 1500 + 400 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    // ---- the faith stages (skill.cpp) ----

    /// <summary>skill_check_condition_castbegin (skill.cpp:8969-8983): the caster's faith stage; false = fail, no message.</summary>
    public static bool FaithStage(StatusChanges sc, int skillId) => skillId switch
    {
        IQ_SECOND_FAITH or IQ_THIRD_PUNISH =>
            sc.Has(InquisitorSc.FirstFaithPower) || sc.Has(InquisitorSc.SecondJudge) || sc.Has(InquisitorSc.ThirdExorFlame),
        IQ_SECOND_JUDGEMENT or IQ_THIRD_CONSECRATION => sc.Has(InquisitorSc.SecondJudge) || sc.Has(InquisitorSc.ThirdExorFlame),
        IQ_SECOND_FLAME or IQ_THIRD_FLAME_BOMB => sc.Has(InquisitorSc.ThirdExorFlame),
        _ => true,
    };

    /// <summary>skill_castend_id_check (skill.cpp:4724-4735): the brand the target must carry.</summary>
    public static bool BrandOk(StatusChanges tsc, int skillId) => skillId switch
    {
        IQ_SECOND_FLAME or IQ_SECOND_FAITH or IQ_SECOND_JUDGEMENT => tsc.Has(InquisitorSc.FirstBrand) || tsc.Has(InquisitorSc.SecondBrand),
        IQ_THIRD_PUNISH or IQ_THIRD_FLAME_BOMB or IQ_THIRD_CONSECRATION => tsc.Has(InquisitorSc.SecondBrand),
        _ => true,
    };

    /// <summary>skill_get_requirement (skill.cpp:10021-10041): the Sura skills a faith stage makes free of spheres.</summary>
    public static int SuraSpheres(StatusChanges sc, int skillId, int req)
    {
        if (sc.Empty || req == 0) return req;
        var free = skillId switch
        {
            SuraSkills.SR_FALLENEMPIRE => sc.Has(InquisitorSc.FirstFaithPower) || sc.Has(InquisitorSc.SecondJudge) || sc.Has(InquisitorSc.ThirdExorFlame),
            SuraSkills.SR_TIGERCANNON => sc.Has(InquisitorSc.ThirdExorFlame),
            SuraSkills.SR_RAMPAGEBLASTER or SuraSkills.SR_RIDEINLIGHTNING => sc.Has(InquisitorSc.MassiveFBlaster),
            SuraSkills.SR_FLASHCOMBO => sc.Has(InquisitorSc.SecondJudge) || sc.Has(InquisitorSc.ThirdExorFlame),
            _ => false,
        };
        return free ? 0 : req;
    }

    // ---- status hooks (ThirdJobHooks2.cs) ----

    /// <summary>status_change_start values (status.cpp:12808-12819).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3)
    {
        switch (type)
        {
            case InquisitorSc.PowerfulFaith: val2 = 5 + 5 * val1; val3 = 5 + 2 * val1; break; // ATK, P.ATK
            case InquisitorSc.FirmFaith: val2 = 2 * val1; val3 = 8 * val1; break; // max HP %, RES
            case InquisitorSc.SincereFaith: val2 = (1 + val1) / 2; val3 = 4 * val1; break; // ASPD, perfect hit
        }
    }

    /// <summary>status_calc_watk (status.cpp:7416-7417).</summary>
    public static int Watk(StatusChanges sc) => sc.Get(InquisitorSc.PowerfulFaith)?.Val2 ?? 0;

    /// <summary>status_calc_patk (8553-8554) and status_calc_res (8629-8630).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(InquisitorSc.PowerfulFaith) is { } pf) s.Patk = Math.Clamp(s.Patk + pf.Val3, 0, short.MaxValue);
        if (sc.Get(InquisitorSc.FirmFaith) is { } ff) s.Res = Math.Clamp(s.Res + ff.Val3, 0, short.MaxValue);
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE (status.cpp:3244-3245).</summary>
    public static int MaxHpRate(StatusChanges sc) => sc.Get(InquisitorSc.FirmFaith)?.Val2 ?? 0;

    /// <summary>status_calc_fix_aspd (status.cpp:8391-8392): 10 = 1 ASPD.</summary>
    public static int FixAspd(StatusChanges sc) => 10 * (sc.Get(InquisitorSc.SincereFaith)?.Val2 ?? 0);

    /// <summary>status_calc_pc: SC_SINCERE_FAITH perfect hit (status.cpp:4896-4897) and IQ_WILL_OF_FAITH (4718-4730).</summary>
    public static void CalcPlayer(Player p, StatusData s)
    {
        if (p.Sc.Get(InquisitorSc.SincereFaith) is { } sf) s.Bonus.PerfectHit += sf.Val3;
        if (SkillTree.Check(p, IQ_WILL_OF_FAITH) is var will and > 0 && s.Weapon == WKnuckle)
        {
            will = Math.Min(will, 10);
            // left_cardfix_to_right is on (conf/battle/player.conf), so only the right hand
            s.Bonus.RightWeapon.AddRace[RcUndead] += will + 2;
            s.Bonus.RightWeapon.AddRace[RC_DEMON] += will + 2;
            s.Bonus.SubRace[RcUndead] += will;
            s.Bonus.SubRace[RC_DEMON] += will;
        }
    }

    /// <summary>battle_calc_damage on the target (battle.cpp:1807-1808): SC_HOLY_OIL.</summary>
    public static long TargetDamage(Unit target, long damage, int flag)
    {
        if (target.Sc.Get(InquisitorSc.HolyOil) is { } oil && (flag & (BfLong | BfWeapon)) == (BfLong | BfWeapon))
            damage += damage * (3 * oil.Val1) / 100;
        return damage;
    }
}
