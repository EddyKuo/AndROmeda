// Hyper Novice (HN_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/novice/skill_factory_novice.cpp:26-51 (HN_BREAKINGLIMIT and HN_RULEBREAK are plain StatusSkillImpl);
//   novice/doublebowlingbash.cpp, groundgravitation.cpp, hellsdrive.cpp, jackfrostnova.cpp, jupitelthunderstorm.cpp,
//     megasonicblow.cpp, meteorstormbuster.cpp, napalmvulcanstrike.cpp, overcomingcrisis.cpp, shieldchainrush.cpp,
//     spiralpiercemax.cpp (ratios, HN_SELFSTUDY_TATICS / SOCERY parts, SC_RULEBREAK, the first hit of the ground skills
//     with SKILL_ALTDMG_FLAG = 0x10);
//   src/map/skill.cpp: 3945-3960 (skill_timerskill: each Meteor Storm Buster meteor lands on a random cell within 4),
//     5825-5828 (skill_unitsetting: its flag is the unit's limit), 6826-6829 (skill_unit_onplace_timer: UNT_GROUND_GRAVITATION
//     and UNT_JACK_FROST_NOVA hit from the caster), 6892-6894 (the Dummyskill unit of Meteor Storm Buster too),
//     12363-12474 (it falls like WZ_METEOR: no damage until the unit expires; SkillUnits.cs);
//   src/map/battle.cpp: 1738-1741 (battle_calc_damage on the target: SC_GROUNDGRAVITY +10% on weapon and magic hits,
//     SC_SHIELDCHAINRUSH +10%), 1965-1979 (on the caster: SC_BREAKINGLIMIT raises the four weapon skills);
//   src/map/status.cpp: 3190-3191 (SC_OVERCOMING_CRISIS Max HP), 4548-4551 (HN_SELFSTUDY_* P.ATK / S.MATK, in
//     StatusCalcPort), 8132-8135 (SC_SHIELDCHAINRUSH and SC_GROUNDGRAVITY slow by 20), 8574-8575 and 8611-8612
//     (SC_OVERCOMING_CRISIS P.ATK and S.MATK), 13015-13018 (its values).
// Not ported: the timerskills Ground Gravitation and Jack Frost Nova add (skill_timerskill has no case for them, so they
// do nothing in rathena either); SC_HNNOWEAPON has no effect in rathena besides its icon.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Skills;

/// <summary>Hyper Novice status change ids (enum sc_type at commit 1c33058).</summary>
public static class HyperNoviceSc
{
    public const int Hnnoweapon = 932, Shieldchainrush = 933, Mistyfrost = 934, Groundgravity = 935, Breakinglimit = 936, Rulebreak = 937,
        OvercomingCrisis = 1038;
}

public static class HyperNoviceSkills
{
    public const int HN_SELFSTUDY_TATICS = 5449, HN_SELFSTUDY_SOCERY = 5450, HN_DOUBLEBOWLINGBASH = 5451, HN_MEGA_SONIC_BLOW = 5452,
        HN_SHIELD_CHAIN_RUSH = 5453, HN_SPIRAL_PIERCE_MAX = 5454, HN_METEOR_STORM_BUSTER = 5455, HN_JUPITEL_THUNDER_STORM = 5456,
        HN_JACK_FROST_NOVA = 5457, HN_HELLS_DRIVE = 5458, HN_GROUND_GRAVITATION = 5459, HN_NAPALM_VULCAN_STRIKE = 5460,
        HN_BREAKINGLIMIT = 5461, HN_RULEBREAK = 5462, HN_OVERCOMING_CRISIS = 5505;
    /// <summary>skill.hpp SKILL_ALTDMG_FLAG: the first hit of the ground skills.</summary>
    public const int AltDmgFlag = 0x10;
    private const int SzSmall = 0, SzMedium = 1, SzBig = 2;
    private const SkillFail UseskillFail = (SkillFail)10;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(HN_BREAKINGLIMIT));
        add(new StatusSkillImpl(HN_RULEBREAK));
        add(new DoubleBowlingBash());
        add(new MegaSonicBlow());
        add(new ShieldChainRush());
        add(new SpiralPierceMax());
        add(new MeteorStormBuster());
        add(new JupitelThunderStorm());
        add(new JackFrostNova());
        add(new HellsDrive());
        add(new GroundGravitation());
        add(new NapalmVulcanStrike());
        add(new OvercomingCrisis());
    }

    private static int Lv(BattleUnit src, int skillId) => src.Player is { } p ? SkillTree.Check(p, skillId) : 0;
    private static bool RuleBreak(BattleUnit src) => src.Unit?.Sc.Has(HyperNoviceSc.Rulebreak) == true;

    /// <summary>The SELFSTUDY_SOCERY amplification after RE_LVL_DMOD, then SC_RULEBREAK.</summary>
    private static void Amplify(BattleUnit src, ref int ratio, int socery, int ruleBreak)
    {
        ratio += ratio * socery / 100;
        if (RuleBreak(src)) ratio += ratio * ruleBreak / 100;
    }

    /// <summary>map_foreachinrange(skill_area_sub, target, splash, BL_CHAR, ..., flag | BCT_ENEMY | extra | 1, skill_castend_damage_id).</summary>
    private static int Splash(MapInstance map, Unit src, Unit center, int skillId, int lv, long tick, int flag, int extra) =>
        SkillAttack.ForEachInRange(map, center, map.Data!.Skills.Get(skillId)!.GetSplash(lv), src, flag | SkillFlag.BctEnemy | extra | 1,
            bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, flag | SkillFlag.BctEnemy | extra | 1));

    /// <summary>skill_attack(skill_get_type(skill_id), src, src, target, ...) for flag &amp; 1.</summary>
    private static void Hit(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick, int flag) =>
        SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(skillId)!), src, src, target, skillId, lv, tick, flag);

    /// <summary>HN_DOUBLEBOWLINGBASH: every enemy in the splash; more hits the more were counted (miscflag); SC_HNNOWEAPON on the caster.</summary>
    public sealed class DoubleBowlingBash() : SkillImpl(HN_DOUBLEBOWLINGBASH)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (d.MiscFlag > 1) d.Div += Math.Min(4, d.MiscFlag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 250 + 400 * lv;
            ratio += Lv(src, HN_SELFSTUDY_TATICS) * 3 * lv;
            ratio += 5 * src.Status.Pow;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                Hit(map, src, target, SkillId, lv, tick, SkillAttack.AreaTemp[0] & 0xFFF);
                return;
            }
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.AreaTemp[0] = SkillAttack.ForEachInRange(map, target, splash, src, SkillFlag.BctEnemy, null);
            Splash(map, src, target, SkillId, lv, tick, flag, SkillFlag.Splash);
            StatusChange.ScStart1(map, src, src, HyperNoviceSc.Hnnoweapon, 100, lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>HN_MEGA_SONIC_BLOW: double ratio on a target below half HP; may stun.</summary>
    public sealed class MegaSonicBlow() : WeaponSkillImpl(HN_MEGA_SONIC_BLOW)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 2 * lv + 10, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 900 + 750 * lv;
            ratio += Lv(src, HN_SELFSTUDY_TATICS) * 5 * lv;
            ratio += 5 * src.Status.Pow;
            if (target.Unit is { } t && Combat.Hp(t) < Combat.MaxHp(t) / 2) ratio *= 2;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>HN_SHIELD_CHAIN_RUSH: a splash that leaves SC_SHIELDCHAINRUSH on the targets; SC_HNNOWEAPON on the caster.</summary>
    public sealed class ShieldChainRush() : WeaponSkillImpl(HN_SHIELD_CHAIN_RUSH)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, HyperNoviceSc.Shieldchainrush, 100, 0, UnitSkill.Time2(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 600 + 1300 * lv;
            ratio += Lv(src, HN_SELFSTUDY_TATICS) * 3 * lv;
            ratio += 5 * src.Status.Pow;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                base.CastEndDamageId(map, src, target, lv, tick, flag);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            Splash(map, src, target, SkillId, lv, tick, flag, SkillFlag.Splash);
            StatusChange.ScStart1(map, src, src, HyperNoviceSc.Hnnoweapon, 100, lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>HN_SPIRAL_PIERCE_MAX: +50% / +30% / +20% on small / medium / big targets.</summary>
    public sealed class SpiralPierceMax() : WeaponSkillImpl(HN_SPIRAL_PIERCE_MAX)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1000 + 1500 * lv;
            ratio += Lv(src, HN_SELFSTUDY_TATICS) * 3 * lv;
            ratio += 5 * src.Status.Pow;
            ratio = target.Size switch
            {
                SzSmall => ratio * 150 / 100,
                SzMedium => ratio * 130 / 100,
                SzBig => ratio * 120 / 100,
                _ => ratio,
            };
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>The ground skills' first hit: every enemy in the splash square with SKILL_ALTDMG_FLAG.</summary>
    private static void FirstHit(MapInstance map, Unit src, int skillId, int lv, int x, int y, long tick, int flag)
    {
        var splash = map.Data!.Skills.Get(skillId)!.GetSplash(lv);
        var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | AltDmgFlag | 1;
        SkillAttack.ForEachInArea(map, x - splash, y - splash, x + splash, y + splash, src, f,
            bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f));
    }

    /// <summary>The ground skills fail on a Land Protector cell and then take nothing.</summary>
    public abstract class GroundSkill(int skillId) : SkillImpl(skillId)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (map.Cells.HasCell(x, y, MapCells.CellLandProtector))
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId, UseskillFail);
                _noConsume = true;
                return;
            }
            Place(map, src, x, y, lv, tick, flag);
        }

        protected abstract void Place(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0) Hit(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>HN_METEOR_STORM_BUSTER: the first fall, then one meteor every time2 on a random cell within 4.</summary>
    public sealed class MeteorStormBuster() : GroundSkill(HN_METEOR_STORM_BUSTER)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 3 * lv, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if ((d.MiscFlag & AltDmgFlag) != 0) d.Div = -3; // the fall
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var fall = (mflag & AltDmgFlag) != 0;
            ratio += fall ? -100 + 300 + 320 * lv : -100 + 450 + 160 * lv;
            ratio += Lv(src, HN_SELFSTUDY_SOCERY) * 5 * lv;
            ratio += 3 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Amplify(src, ref ratio, fall ? Lv(src, HN_SELFSTUDY_SOCERY) : 0, 50);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        protected override void Place(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            FirstHit(map, src, SkillId, lv, x, y, tick, flag);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, sk.UnitInterval);
            var time2 = sk.GetTime2(lv);
            if (time2 <= 0) return;
            for (var i = 1; i <= sk.GetTime(lv) / time2; i++)
                SkillTimers.Add(map, src, tick + (long)i * time2, 0, x, y, SkillId, lv, 0, flag);
        }
    }

    /// <summary>skill_timerskill (skill.cpp:3945-3960): one more meteor on a random cell within 4 of the target cell.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick)
    {
        if (skl.SkillId != HN_METEOR_STORM_BUSTER) return false;
        const int area = 4;
        var x = skl.X - area + map.Random.Next(2 * area + 1); // rnd_value(x - area, x + area)
        var y = skl.Y - area + map.Random.Next(2 * area + 1);
        if (map.Cells.HasCell(x, y, MapCells.CellLandProtector)) return true;
        UnitSkill.PosEffect(map, src, skl.SkillId, skl.SkillLv, x, y, tick);
        FirstHit(map, src, skl.SkillId, skl.SkillLv, x, y, tick, skl.Flag);
        SkillUnits.Place(map, src, skl.SkillId, skl.SkillLv, x, y, tick, map.Data!.Skills.Get(skl.SkillId)!.UnitInterval);
        return true;
    }

    /// <summary>skill_unitsetting (skill.cpp:5825-5828): the flag is the meteor's limit.</summary>
    public static void UnitValues(int skillId, ref long limit, ref int flag)
    {
        if (skillId != HN_METEOR_STORM_BUSTER) return;
        limit = flag;
        flag = 0;
    }

    /// <summary>The units that only hit when they expire, like WZ_METEOR (skill.cpp:12363-12474).</summary>
    public static bool IsFallingUnit(int skillId) => skillId == HN_METEOR_STORM_BUSTER;

    /// <summary>HN_JUPITEL_THUNDER_STORM: a magic splash.</summary>
    public sealed class JupitelThunderStorm() : SplashSkillImpl(HN_JUPITEL_THUNDER_STORM)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1800 * lv;
            ratio += Lv(src, HN_SELFSTUDY_SOCERY) * 3 * lv;
            ratio += 3 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Amplify(src, ref ratio, Lv(src, HN_SELFSTUDY_SOCERY), 70);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>HN_JACK_FROST_NOVA: a first hit, then the unit's explosions; SC_MISTYFROST on a hit.</summary>
    public sealed class JackFrostNova() : GroundSkill(HN_JACK_FROST_NOVA)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, HyperNoviceSc.Mistyfrost, 100, 0, UnitSkill.Time2(map, SkillId, lv));

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if ((d.MiscFlag & AltDmgFlag) != 0) d.Div = 1;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var first = (mflag & AltDmgFlag) != 0;
            if (first)
            {
                ratio += -100 + 200 * lv;
                ratio += 2 * src.Status.Spl;
            }
            else
            {
                ratio += -100 + 400 + 500 * lv;
                ratio += 4 * src.Status.Spl;
            }
            ratio += Lv(src, HN_SELFSTUDY_SOCERY) * 3 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Amplify(src, ref ratio, first ? 0 : Lv(src, HN_SELFSTUDY_SOCERY), 70);
        }

        protected override void Place(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            FirstHit(map, src, SkillId, lv, x, y, tick, flag);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, flag);
        }
    }

    /// <summary>HN_GROUND_GRAVITATION: a first hit, then the field's hits; SC_GROUNDGRAVITY on a hit.</summary>
    public sealed class GroundGravitation() : GroundSkill(HN_GROUND_GRAVITATION)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, HyperNoviceSc.Groundgravity, 100, 0, UnitSkill.Time2(map, SkillId, lv));

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if ((d.MiscFlag & AltDmgFlag) != 0) d.Div = -2;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var first = (mflag & AltDmgFlag) != 0;
            if (first)
            {
                ratio += -100 + 3000 + 1500 * lv;
                ratio += Lv(src, HN_SELFSTUDY_SOCERY) * 4 * lv;
                ratio += 5 * src.Status.Spl;
            }
            else
            {
                ratio += -100 + 800 + 700 * lv;
                ratio += Lv(src, HN_SELFSTUDY_SOCERY) * 2 * lv;
                ratio += 2 * src.Status.Spl;
            }
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Amplify(src, ref ratio, first ? 0 : Lv(src, HN_SELFSTUDY_SOCERY), 50);
        }

        protected override void Place(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            FirstHit(map, src, SkillId, lv, x, y, tick, flag);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, flag);
        }
    }

    /// <summary>skill_unit_onplace_timer UNT_GROUND_GRAVITATION / UNT_JACK_FROST_NOVA (skill.cpp:6826-6829): hit from the caster.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId is not (HN_GROUND_GRAVITATION or HN_JACK_FROST_NOVA)) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        Hit(map, ss, bl, g.SkillId, g.SkillLv, tick, 0);
        return true;
    }

    /// <summary>HN_HELLS_DRIVE: a self-centred magic splash.</summary>
    public sealed class HellsDrive() : SkillImpl(HN_HELLS_DRIVE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1700 + 900 * lv;
            ratio += Lv(src, HN_SELFSTUDY_SOCERY) * 4 * lv;
            ratio += 3 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Amplify(src, ref ratio, Lv(src, HN_SELFSTUDY_SOCERY), 70);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0) Hit(map, src, target, SkillId, lv, tick, flag);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            Splash(map, src, target, SkillId, lv, tick, flag, 0);
        }
    }

    /// <summary>HN_NAPALM_VULCAN_STRIKE: a magic splash that may curse.</summary>
    public sealed class NapalmVulcanStrike() : SkillImpl(HN_NAPALM_VULCAN_STRIKE)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Curse, 5 * lv, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 350 + 650 * lv;
            ratio += Lv(src, HN_SELFSTUDY_SOCERY) * 4 * lv;
            ratio += 3 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Amplify(src, ref ratio, 2 * Lv(src, HN_SELFSTUDY_SOCERY), 40);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                Hit(map, src, target, SkillId, lv, tick, flag);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            Splash(map, src, target, SkillId, lv, tick, flag, SkillFlag.Splash);
        }
    }

    /// <summary>HN_OVERCOMING_CRISIS: the status, then a full HP heal.</summary>
    public sealed class OvercomingCrisis() : StatusSkillImpl(HN_OVERCOMING_CRISIS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            SkillHelpers.Heal(map, target, Combat.MaxHp(target), 0); // status_percent_heal(target, 100, 0)
        }
    }

    // ---- hooks (ThirdJobHooks2.cs) ----

    /// <summary>status_change_start values (status.cpp:13015-13018).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3)
    {
        if (type != HyperNoviceSc.OvercomingCrisis) return;
        val2 = 3 * val1; // P.ATK and S.MATK
        val3 = 15000 * val1; // Max HP
    }

    /// <summary>status_calc_patk / smatk (status.cpp:8574-8575, 8611-8612).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(HyperNoviceSc.OvercomingCrisis) is not { } oc) return;
        s.Patk = Math.Clamp(s.Patk + oc.Val2, 0, short.MaxValue);
        s.Smatk = Math.Clamp(s.Smatk + oc.Val2, 0, short.MaxValue);
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_FIX (status.cpp:3190-3191).</summary>
    public static int MaxHpFix(StatusChanges sc) => sc.Get(HyperNoviceSc.OvercomingCrisis)?.Val3 ?? 0;

    /// <summary>status_calc_speed (status.cpp:8132-8135).</summary>
    public static int Slow(StatusChanges sc) => sc.Has(HyperNoviceSc.Shieldchainrush) || sc.Has(HyperNoviceSc.Groundgravity) ? 20 : 0;

    /// <summary>battle_calc_damage on the target (battle.cpp:1738-1741).</summary>
    public static long TargetDamage(Unit target, long damage, int flag)
    {
        var sc = target.Sc;
        if (sc.Has(HyperNoviceSc.Groundgravity) && (flag & (BfMagic | BfWeapon)) != 0) damage += damage * 10 / 100;
        if (sc.Has(HyperNoviceSc.Shieldchainrush)) damage += damage / 10;
        return damage;
    }

    /// <summary>battle_calc_damage on the caster (battle.cpp:1965-1979): SC_BREAKINGLIMIT.</summary>
    public static long SourceDamage(Unit? src, int skillId, long damage)
    {
        if (src is null || !src.Sc.Has(HyperNoviceSc.Breakinglimit)) return damage;
        return skillId switch
        {
            HN_SHIELD_CHAIN_RUSH or HN_DOUBLEBOWLINGBASH => damage + damage * 120 / 100,
            HN_MEGA_SONIC_BLOW => damage * 2,
            HN_SPIRAL_PIERCE_MAX => damage + damage * 130 / 100,
            _ => damage,
        };
    }
}
