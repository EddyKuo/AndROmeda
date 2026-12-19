// Spirit Handler (SH_) skills, built on the Doram ones (Skills/SummonerSkills.cs). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/summoner/skill_factory_summoner.cpp:48-74 (SH_TEMPORARY_COMMUNION is a StatusSkillImpl),
//   blessingofmysticalcreatures.cpp, chulhobattering.cpp, chulhosonicclaw.cpp, colorsofhyunrok.cpp, hogogongstrike.cpp,
//   howlingofchulho.cpp, hyunrokbreeze.cpp, hyunrokcannon.cpp, hyunrokspiritpower.cpp, kisulrampage.cpp,
//   kisulwaterspraying.cpp, marinefestivalofkisul.cpp, sandyfestivalofkisul.cpp, catnipmeteor.cpp (modifyElement);
//   skill.cpp:2265-2266 (skill_blown ends SC_KI_SUL_RAMPAGE), 4736-4752 (SH_BLESSING_OF_MYSTICAL_CREATURES target
//   checks), 7593-7595 (UNT_HYUN_ROKS_BREEZE), 8997-9001 (SH_TEMPORARY_COMMUNION needs a commune skill);
//   status.cpp:7182-7283 (SC_MARINE_FESTIVAL, SC_SANDY_FESTIVAL traits), 8570-8573, 8607-8610, 8681-8682
//   (P.ATK, S.MATK, H.PLUS), 12990-13006 (values), 14027-14028 (SC_BLESSING_OF_M_CREATURES end), 15199-15204
//   (SC_KI_SUL_RAMPAGE timer); battle.cpp:3121-3125 (Sonic Claw crit only when communing), 6160-6164 (meteor bonus).
// Already elsewhere: SH_MYSTICAL_CREATURE_MASTERY (Status/StatusCalcPort.cs), SH_HYUN_ROK_CANNON's AP (Status/ApPort.cs).
// is_attack_critical: SH_CHUL_HO_SONIC_CLAW only crits with SH_COMMUNE_WITH_CHUL_HO or SC_TEMPORARY_COMMUNION
// (battle.cpp:3121-3125, NoCritical).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;

namespace RoServer.Core.Skills;

/// <summary>status.hpp sc_type of the Spirit Handler statuses.</summary>
public static class SpiritHandlerSc
{
    public const int Hogogong = 998, MarineFestival = 999, SandyFestival = 1000, KiSulRampage = 1001,
        ColorsOfHyunRok1 = 1002, ColorsOfHyunRok2 = 1003, ColorsOfHyunRok3 = 1004, ColorsOfHyunRok4 = 1005,
        ColorsOfHyunRok5 = 1006, ColorsOfHyunRok6 = 1007, ColorsOfHyunRokBuff = 1008, TemporaryCommunion = 1009,
        BlessingOfMCreatures = 1010, BlessingOfMCDebuff = 1011;
}

public static class SpiritHandlerSkills
{
    public const int SH_MYSTICAL_CREATURE_MASTERY = 5433, SH_COMMUNE_WITH_CHUL_HO = 5434, SH_CHUL_HO_SONIC_CLAW = 5435,
        SH_HOWLING_OF_CHUL_HO = 5436, SH_HOGOGONG_STRIKE = 5437, SH_COMMUNE_WITH_KI_SUL = 5438, SH_KI_SUL_WATER_SPRAYING = 5439,
        SH_MARINE_FESTIVAL_OF_KI_SUL = 5440, SH_SANDY_FESTIVAL_OF_KI_SUL = 5441, SH_KI_SUL_RAMPAGE = 5442,
        SH_COMMUNE_WITH_HYUN_ROK = 5443, SH_COLORS_OF_HYUN_ROK = 5444, SH_HYUN_ROKS_BREEZE = 5445, SH_HYUN_ROK_CANNON = 5446,
        SH_TEMPORARY_COMMUNION = 5447, SH_BLESSING_OF_MYSTICAL_CREATURES = 5448, SH_CHUL_HO_BATTERING = 5506,
        SH_HYUN_ROK_SPIRIT_POWER = 5507;

    public static void Register(Action<SkillImpl> add)
    {
        add(new TemporaryCommunion());
        add(new Blessing());
        add(new Ratio(SH_CHUL_HO_BATTERING, true));
        add(new Ratio(SH_HYUN_ROK_SPIRIT_POWER, true));
        add(new Ratio(SH_CHUL_HO_SONIC_CLAW, false));
        add(new Ratio(SH_HYUN_ROK_CANNON, false));
        add(new AreaAttack(SH_HOWLING_OF_CHUL_HO));
        add(new AreaAttack(SH_HOGOGONG_STRIKE));
        add(new Colors());
        add(new Breeze());
        add(new KiSulRampage());
        add(new PartySkill(SH_KI_SUL_WATER_SPRAYING));
        add(new PartySkill(SH_MARINE_FESTIVAL_OF_KI_SUL));
        add(new PartySkill(SH_SANDY_FESTIVAL_OF_KI_SUL));
    }

    private static int Lv(Unit? u, int skillId) => u is Player p ? SkillTree.Check(p, skillId) : 0;

    /// <summary>pc_checkskill(sd, SH_COMMUNE_WITH_*) &gt; 0 || SC_TEMPORARY_COMMUNION.</summary>
    public static bool Communes(Unit? u, int commune) => Lv(u, commune) > 0 || (u?.Sc.Has(SpiritHandlerSc.TemporaryCommunion) ?? false);

    /// <summary>is_attack_critical (battle.cpp:3121-3125): Sonic Claw cannot crit without the Chul Ho commune.</summary>
    public static bool NoCritical(Unit? src, int skillId) => skillId == SH_CHUL_HO_SONIC_CLAW && !Communes(src, SH_COMMUNE_WITH_CHUL_HO);

    /// <summary>calculateSkillRatio of the attack skills, before RE_LVL_DMOD.</summary>
    public static int RatioOf(int skillId, BattleUnit src, int lv)
    {
        var u = src.Unit;
        var m = Lv(u, SH_MYSTICAL_CREATURE_MASTERY);
        var s = src.Status;
        int r;
        switch (skillId)
        {
            case SH_CHUL_HO_SONIC_CLAW:
                r = -100 + 1450 + 2650 * lv + 50 * m + 5 * s.Pow;
                if (Communes(u, SH_COMMUNE_WITH_CHUL_HO)) r += -50 + 350 * lv + 50 * m;
                break;
            case SH_HOWLING_OF_CHUL_HO:
                r = -100 + 600 + 1050 * lv + 50 * m + 5 * s.Pow;
                if (Communes(u, SH_COMMUNE_WITH_CHUL_HO)) r += 100 + 100 * lv + 50 * m;
                break;
            case SH_HOGOGONG_STRIKE:
                r = -100 + 180 + 200 * lv + 10 * m + 5 * s.Pow;
                if (Communes(u, SH_COMMUNE_WITH_CHUL_HO)) r += 70 + 150 * lv + 10 * m;
                break;
            case SH_CHUL_HO_BATTERING: r = -100 + 550 + 250 * lv + 70 * m + 5 * s.Pow; break;
            case SH_HYUN_ROKS_BREEZE:
                r = -100 + 650 + 750 * lv + 20 * m + 5 * s.Spl;
                if (Communes(u, SH_COMMUNE_WITH_HYUN_ROK)) r += 100 + 200 * lv + 20 * m;
                break;
            case SH_HYUN_ROK_CANNON:
                r = -100 + 1450 + 2250 * lv + 50 * m + 5 * s.Spl;
                if (Communes(u, SH_COMMUNE_WITH_HYUN_ROK)) r += 450 * lv + 25 * m;
                break;
            case SH_HYUN_ROK_SPIRIT_POWER: r = -100 + 350 + 200 * lv + 30 * m + 5 * s.Spl; break;
            default: return 0;
        }
        return r;
    }

    /// <summary>skillratio += RatioOf; RE_LVL_DMOD(100) on the whole.</summary>
    public static void AddRatio(int skillId, BattleUnit src, int lv, ref int ratio)
    {
        ratio += RatioOf(skillId, src, lv);
        RangerSkills.LvlDmod(src, ref ratio, 100);
    }

    /// <summary>A plain attack (the splash ones are SkillImplRecursiveDamageSplash).</summary>
    public sealed class Ratio(int skillId, bool splash) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => AddRatio(SkillId, src, lv, ref ratio);

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (splash) { base.CastEndDamageId(map, src, target, lv, tick, flag); return; }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>SH_HOWLING_OF_CHUL_HO, SH_HOGOGONG_STRIKE: the cast goes out as an area of hits.</summary>
    public sealed class AreaAttack(int skillId) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => AddRatio(SkillId, src, lv, ref ratio);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == SH_HOWLING_OF_CHUL_HO)
                StatusChange.ScStart1(map, src, target, SpiritHandlerSc.Hogogong, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) return;
            if (SkillId == SH_HOGOGONG_STRIKE && !target.Sc.Has(SpiritHandlerSc.Hogogong)) return;
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var commune = Communes(src, SH_COMMUNE_WITH_CHUL_HO);
            if (SkillId == SH_HOWLING_OF_CHUL_HO && commune) range += 1;
            if (SkillId == SH_HOGOGONG_STRIKE && commune) ApPort.Heal(src, 1);
            SkillAttack.AreaTemp[0] = 0;
            SkillAttack.AreaTemp[1] = target.Id;
            SkillAttack.AreaTemp[2] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, range, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
        }
    }

    /// <summary>SH_TEMPORARY_COMMUNION: a status, only with one of the commune skills (skill.cpp:8997-9001).</summary>
    public sealed class TemporaryCommunion() : StatusSkillImpl(SH_TEMPORARY_COMMUNION)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (SkillTree.Check(p, SH_COMMUNE_WITH_CHUL_HO) > 0 || SkillTree.Check(p, SH_COMMUNE_WITH_HYUN_ROK) > 0
                || SkillTree.Check(p, SH_COMMUNE_WITH_KI_SUL) > 0) return true;
            UnitSkill.Fail(p, SkillId, (SkillFail)UseSkillFailShTemporaryCommunion);
            return false;
        }
    }

    /// <summary>USESKILL_FAIL_SH_TEMPORARY_COMMUNION (clif.hpp).</summary>
    public const int UseSkillFailShTemporaryCommunion = 86; // after USESKILL_FAIL_COINS = 85

    /// <summary>SH_BLESSING_OF_MYSTICAL_CREATURES: a party member who is not a Doram, AP to 200 and the status.</summary>
    public sealed class Blessing() : SkillImpl(SH_BLESSING_OF_MYSTICAL_CREATURES)
    {
        public override SkillFail? CheckTarget(Unit src, Unit target)
        {
            const SkillFail toTarget = (SkillFail)11; // USESKILL_FAIL_TOTARGET
            if (src == target || !SkillAttack.CheckTarget(src, target, SkillFlag.BctParty)) return toTarget;
            if (target is Player p && src.Map?.Data?.Jobs.Get(p.Character.Class) is { } j
                && (j.MapId & Data.JobDb.FirstMask) == Data.JobDb.MapIdSummoner) return toTarget;
            return target.Sc.Has(SpiritHandlerSc.BlessingOfMCDebuff) ? toTarget : null;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player tp) ApPort.Heal(tp, 200 - tp.Character.Ap);
            StatusChange.ScStart1(map, src, target, SpiritHandlerSc.BlessingOfMCreatures, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>SH_COLORS_OF_HYUN_ROK: level 1-6 picks an element for the Hyun Rok skills, level 7 ends them.</summary>
    public sealed class Colors() : SkillImpl(SH_COLORS_OF_HYUN_ROK)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (lv == 7)
            {
                for (var t = SpiritHandlerSc.ColorsOfHyunRok1; t <= SpiritHandlerSc.ColorsOfHyunRokBuff; t++) StatusChange.End(map, src, t);
                UnitSkill.NoDamage(map, src, src, SkillId, lv);
                return;
            }
            var time = UnitSkill.Time(map, SkillId, lv);
            if (Communes(src, SH_COMMUNE_WITH_HYUN_ROK)) StatusChange.ScStart1(map, src, target, SpiritHandlerSc.ColorsOfHyunRokBuff, 100, 1, time);
            if (lv is >= 1 and <= 6) StatusChange.ScStart1(map, src, target, SpiritHandlerSc.ColorsOfHyunRok1 + lv - 1, 100, lv, time);
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>SH_HYUN_ROKS_BREEZE: a ground unit that hits what stands in it (skill.cpp:7593-7595).</summary>
    public sealed class Breeze() : SkillImpl(SH_HYUN_ROKS_BREEZE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => AddRatio(SkillId, src, lv, ref ratio);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0);
    }

    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != SH_HYUN_ROKS_BREEZE) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(g.SkillId)!), ss, ss, bl, g.SkillId, g.SkillLv, tick, SkillFlag.Animation);
        return true;
    }

    /// <summary>SH_KI_SUL_RAMPAGE: the status, which every second gives the party around AP (flag 2 / 4).</summary>
    public sealed class KiSulRampage() : SkillImpl(SH_KI_SUL_RAMPAGE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 2) != 0)
            {
                if (src == target) return;
                ApPort.Heal(target, (flag & 4) != 0 ? 6 : 2);
            }
            else if ((flag & 1) != 0)
            {
                var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
                if (Communes(src, SH_COMMUNE_WITH_KI_SUL)) { range += 2; flag |= 4; }
                UnitSkill.NoDamage(map, src, target, SkillId, 0);
                var f = flag | SkillFlag.BctParty | 2;
                SkillAttack.ForEachInRange(map, target, range, target, f, t => UnitSkill.CastEndNoDamageId(map, target, t, SkillId, lv, tick, f));
            }
            else
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                StatusChange.ScStart1(map, src, target, SpiritHandlerSc.KiSulRampage, 100, lv, UnitSkill.Time(map, SkillId, lv));
            }
        }
    }

    /// <summary>SH_KI_SUL_WATER_SPRAYING (heal), SH_MARINE_FESTIVAL_OF_KI_SUL, SH_SANDY_FESTIVAL_OF_KI_SUL: the party around.</summary>
    public sealed class PartySkill(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            var commune = Communes(src, SH_COMMUNE_WITH_KI_SUL);
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                if (SkillId == SH_KI_SUL_WATER_SPRAYING)
                {
                    var heal = WaterSprayingHeal(src, lv);
                    SkillHelpers.Heal(map, target, heal, 0);
                    UnitSkill.NoDamage(map, target, target, SkillIds.AL_HEAL, heal);
                    return;
                }
                var time = UnitSkill.Time(map, SkillId, lv);
                if (commune) time *= 2;
                var type = SkillId == SH_MARINE_FESTIVAL_OF_KI_SUL ? SpiritHandlerSc.MarineFestival : SpiritHandlerSc.SandyFestival;
                StatusChange.ScStart1(map, src, target, type, 100, lv, time);
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                return;
            }
            if (SkillId == SH_KI_SUL_WATER_SPRAYING) UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv) + (commune ? 2 : 0);
            PriestSkills.ForEachPartyMember(map, sd, range,
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    /// <summary>kisulwaterspraying.cpp's heal.</summary>
    public static int WaterSprayingHeal(Unit src, int lv)
    {
        var s = Combat.StatusOf(src);
        var m = Lv(src, SH_MYSTICAL_CREATURE_MASTERY);
        long heal = 500 * lv + s.Int * 5 + m * 100;
        if (Communes(src, SH_COMMUNE_WITH_KI_SUL)) heal += 250 * lv + m * 50;
        heal = heal * (100 + s.Crt) * Combat.Side(src).Level / 10000;
        return (int)Math.Clamp(heal, 0, int.MaxValue);
    }

    /// <summary>modifyElement of the Hyun Rok skills and the catnip meteors: the colour picked.</summary>
    public static int Element(Unit? src, int skillId, int ele)
    {
        if (src is null || src.Sc.Empty || skillId is not (SH_HYUN_ROKS_BREEZE or SH_HYUN_ROK_CANNON or SH_HYUN_ROK_SPIRIT_POWER
                or SummonerSkills.SU_CN_METEOR or SummonerSkills.SU_CN_METEOR2)) return ele;
        int[] eles = [EleWater, EleWind, EleEarth, EleFire, EleDark, EleHoly];
        for (var i = 0; i < eles.Length; i++)
            if (src.Sc.Has(SpiritHandlerSc.ColorsOfHyunRok1 + i)) return eles[i];
        return ele;
    }

    /// <summary>battle.cpp:6160-6164: SC_COLORS_OF_HYUN_ROK_BUFF on the catnip meteors.</summary>
    public static int MeteorBonus(Unit src) => src.Sc.Get(SpiritHandlerSc.ColorsOfHyunRokBuff)?.Val2 ?? 0;

    /// <summary>status_change_start values (status.cpp:12990-13006).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case SpiritHandlerSc.TemporaryCommunion: val2 = val1 * 3; break;
            case SpiritHandlerSc.MarineFestival or SpiritHandlerSc.SandyFestival: val2 = 2 * val1; break;
            case SpiritHandlerSc.KiSulRampage: tickTime = 100; val4 = (int)(tick / 1000); break;
            case SpiritHandlerSc.BlessingOfMCreatures: val2 = val1 * 10; break;
            case SpiritHandlerSc.ColorsOfHyunRokBuff: val2 = 50; break;
        }
    }

    /// <summary>status_change_timer's SC_KI_SUL_RAMPAGE (status.cpp:15199-15204).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type != SpiritHandlerSc.KiSulRampage) return null;
        if (--e.Val4 < 0) return 0;
        UnitSkill.CastEndNoDamageId(map, bl, bl, SH_KI_SUL_RAMPAGE, e.Val1, now, 1);
        return 1000;
    }

    /// <summary>SC_BLESSING_OF_M_CREATURES's end (status.cpp:14027-14028): the debuff that blocks a new blessing.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == SpiritHandlerSc.BlessingOfMCreatures)
            StatusChange.ScStart1(map, bl, bl, SpiritHandlerSc.BlessingOfMCDebuff, 100, 1, UnitSkill.Time2(map, SH_BLESSING_OF_MYSTICAL_CREATURES, 1));
    }

    /// <summary>status_calc_pow .. crt (status.cpp:7182-7283).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(SpiritHandlerSc.MarineFestival) is { } mf) { s.Pow += mf.Val2; s.Con += mf.Val2; s.Crt += mf.Val2; }
        if (sc.Get(SpiritHandlerSc.SandyFestival) is { } sf) { s.Sta += sf.Val2; s.Wis += sf.Val2; s.Spl += sf.Val2; }
    }

    /// <summary>status_calc_patk / smatk / hplus (status.cpp:8570-8573, 8607-8610, 8681-8682).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(SpiritHandlerSc.TemporaryCommunion) is { } tc) { s.Patk += tc.Val2; s.Smatk += tc.Val2; s.Hplus += tc.Val2; }
        if (sc.Get(SpiritHandlerSc.BlessingOfMCreatures) is { } b) { s.Patk += b.Val2; s.Smatk += b.Val2; }
    }

    /// <summary>skill_blown (skill.cpp:2265-2266): knockback ends SC_KI_SUL_RAMPAGE.</summary>
    public static void Blown(MapInstance map, Unit target)
    {
        if (target.Sc.Has(SpiritHandlerSc.KiSulRampage)) StatusChange.End(map, target, SpiritHandlerSc.KiSulRampage);
    }
}
