// Soul Ascetic (SOA_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/taekwon/talismanofprotection.cpp, talismanofwarrior.cpp, talismanofmagician.cpp,
//     talismanoffiveelements.cpp, talismanofsoulstealing.cpp, talismanofbluedragon.cpp, talismanofwhitetiger.cpp,
//     talismanofredphoenix.cpp, talismanofblacktortoise.cpp, talismanoffourbearinggod.cpp, soulgathering.cpp,
//     exorcismofmalicioussoul.cpp, circleofdirectionsandelementals.cpp, soulofheavenandearth.cpp, totemoftutelary.cpp;
//   src/map/skill.cpp:572-574 (skill_calc_heal: SOA_TALISMAN_OF_PROTECTION), 693 / 771 (no hp_bonus, no H.PLUS for it),
//     5884-5903 (skill_unitsetting: the Totem clears the caster's element field), 6892-6895 (the Black Tortoise unit hits
//     from the caster), 7571-7590 (UNT_TOTEM_OF_TUTELARY), 7635-7636 (off the totem SC_TOTEM_OF_TUTELARY ends),
//     8985-8996 (castbegin: Soul Gathering needs SC_SOULCOLLECT, the Circle needs SC_T_FOURTH_GOD or SC_T_FIFTH_GOD),
//     9283 (Exorcism checks soul spheres; skill_consume_requirement 9630-9645 does not list it, so the default branch
//     takes spirit spheres), 10990-11082 (skill_clear_group flag 1, skill_locate_element_field);
//   src/map/status.cpp:4333-4334 (SOA_SOUL_MASTERY SPL), 4947-4963 (SC_TALISMAN_OF_FIVE_ELEMENTS, SC_HEAVEN_AND_EARTH),
//     8568-8569 (SC_TALISMAN_OF_WARRIOR P.ATK), 8603-8606 (SC_TALISMAN_OF_MAGICIAN, SC_T_FIFTH_GOD S.MATK),
//     12970-12990 (start values), 15178-15197 (SC_TALISMAN_OF_PROTECTION heals every 3 s);
//   db/re/status.yml T_First_God .. T_Fifth_God (the Fail / EndOnStart chain, read by StatusChange from the status db).
// The soul spheres are SoulBalls (Skills/SoulReaperSkills.cs). SOA_TALISMAN_MASTERY's S.MATK is in StatusCalcPort.
// Left out: SC_TOTEM_OF_TUTELARY's CalcFlags Regen (status.cpp has no regen case for it); magic_atk_ele is set by
// PcBonus but the magic damage calc does not read it yet (Battle/MagicAttack.cs).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;

namespace RoServer.Core.Skills;

/// <summary>status.hpp sc_type of the Soul Ascetic statuses.</summary>
public static class SoulAsceticSc
{
    public const int TalismanOfProtection = 979, TalismanOfWarrior = 980, TalismanOfMagician = 981, TalismanOfFiveElements = 982,
        TFirstGod = 983, TSecondGod = 984, TThirdGod = 985, TFourthGod = 986, TFifthGod = 987, HeavenAndEarth = 988,
        TotemOfTutelary = 989;
}

public static class SoulAsceticSkills
{
    public const int SOA_TALISMAN_MASTERY = 5416, SOA_SOUL_MASTERY = 5417, SOA_TALISMAN_OF_PROTECTION = 5418,
        SOA_TALISMAN_OF_WARRIOR = 5419, SOA_TALISMAN_OF_MAGICIAN = 5420, SOA_SOUL_GATHERING = 5421, SOA_TOTEM_OF_TUTELARY = 5422,
        SOA_TALISMAN_OF_FIVE_ELEMENTS = 5423, SOA_TALISMAN_OF_SOUL_STEALING = 5424, SOA_EXORCISM_OF_MALICIOUS_SOUL = 5425,
        SOA_TALISMAN_OF_BLUE_DRAGON = 5426, SOA_TALISMAN_OF_WHITE_TIGER = 5427, SOA_TALISMAN_OF_RED_PHOENIX = 5428,
        SOA_TALISMAN_OF_BLACK_TORTOISE = 5429, SOA_TALISMAN_OF_FOUR_BEARING_GOD = 5430,
        SOA_CIRCLE_OF_DIRECTIONS_AND_ELEMENTALS = 5431, SOA_SOUL_OF_HEAVEN_AND_EARTH = 5432;

    private const SkillFail FailCondition = (SkillFail)23; // USESKILL_FAIL_CONDITION
    private const SkillFail FailNeedWeapon = (SkillFail)95; // USESKILL_FAIL_NEED_WEAPON (clif.hpp useskill_fail_cause)

    public static void Register(Action<SkillImpl> add)
    {
        add(new TalismanOfProtection());
        foreach (var id in new[] { SOA_TALISMAN_OF_WARRIOR, SOA_TALISMAN_OF_MAGICIAN, SOA_TALISMAN_OF_FIVE_ELEMENTS }) add(new WeaponTalisman(id));
        add(new SoulGathering());
        add(new TotemOfTutelary());
        add(new SoulStealing());
        add(new Exorcism());
        add(new BlueDragon());
        add(new WhiteTiger());
        add(new RedPhoenix());
        add(new BlackTortoise());
        add(new FourBearingGod());
        add(new CircleOfDirections());
        add(new SoulOfHeavenAndEarth());
    }

    private static int Lv(BattleUnit src, int skillId) => src.Player is { } p ? SkillTree.Check(p, skillId) : 0;
    private static bool Fifth(BattleUnit src) => src.Unit?.Sc.Has(SoulAsceticSc.TFifthGod) == true;

    /// <summary>The talisman ratio: base + Talisman Mastery * 15 * lv + 5 SPL (+ the fifth god bonus), then RE_LVL_DMOD(100).</summary>
    private static void Ratio(BattleUnit src, int lv, int baseRatio, int fifthBonus, ref int ratio)
    {
        ratio += -100 + baseRatio;
        ratio += Lv(src, SOA_TALISMAN_MASTERY) * 15 * lv;
        ratio += 5 * src.Status.Spl;
        if (Fifth(src)) ratio += fifthBonus;
        RangerSkills.LvlDmod(src, ref ratio, 100);
    }

    /// <summary>skill_check_condition_castbegin (skill.cpp:8985-8996).</summary>
    public static bool CastBeginAllowed(StatusChanges sc, int skillId) => skillId switch
    {
        SOA_SOUL_GATHERING => sc.Has(SoulReaperSc.SoulCollect),
        SOA_CIRCLE_OF_DIRECTIONS_AND_ELEMENTALS => sc.Has(SoulAsceticSc.TFourthGod) || sc.Has(SoulAsceticSc.TFifthGod),
        _ => true,
    };

    private static bool CheckCondition(Player p, int skillId)
    {
        if (CastBeginAllowed(p.Sc, skillId)) return true;
        UnitSkill.Fail(p, skillId, FailCondition);
        return false;
    }

    /// <summary>Exorcism checks soul spheres instead of spirit spheres (skill.cpp:9283).</summary>
    public static bool ChecksSouls(int skillId) => skillId == SOA_EXORCISM_OF_MALICIOUS_SOUL;

    /// <summary>The right hand holds a weapon (dstsd->inventory_data[equip_index[EQI_HAND_R]]->type == IT_WEAPON).</summary>
    private static bool HasRightWeapon(MapInstance map, Player p) =>
        p.EquippedAt(EquipPos.HandR) is { } w && map.Data!.Items.Get(w.NameId) is { Type: ItemType.Weapon };

    private static int Sc(MapInstance map, int skillId) => map.Data!.Skills.Get(skillId)?.Sc ?? -1;

    /// <summary>SOA_TALISMAN_OF_PROTECTION: SC_TALISMAN_OF_PROTECTION with the caster's id in val2.</summary>
    public sealed class TalismanOfProtection() : SkillImpl(SOA_TALISMAN_OF_PROTECTION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, SoulAsceticSc.TalismanOfProtection, 100, lv, src.Id, UnitSkill.Time(map, SkillId, lv)));
    }

    /// <summary>SOA_TALISMAN_OF_WARRIOR / MAGICIAN / FIVE_ELEMENTS: a player holding a weapon gets the status.</summary>
    public sealed class WeaponTalisman(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player dst && HasRightWeapon(map, dst))
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv,
                    StatusChange.ScStart1(map, src, target, Sc(map, SkillId), 100, lv, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            if (src is Player sd) UnitSkill.Fail(sd, SkillId, FailNeedWeapon);
        }
    }

    /// <summary>SOA_SOUL_GATHERING: needs SC_SOULCOLLECT; pc_addsoulball(limit) limit times.</summary>
    public sealed class SoulGathering() : SkillImpl(SOA_SOUL_GATHERING)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => CheckCondition(p, SkillId);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is not Player sd) return;
            var limit = 5 + SkillTree.Check(sd, SoulReaperSkills.SP_SOULENERGY) * 3;
            for (var i = 0; i < limit; i++) SoulBalls.Add(map, sd, limit); // the max stays MAX_SOUL_BALL
        }
    }

    /// <summary>SOA_TOTEM_OF_TUTELARY: one field per caster (skill_locate_element_field / skill_clear_group(src, 1)).</summary>
    public sealed class TotemOfTutelary() : SkillImpl(SOA_TOTEM_OF_TUTELARY)
    {
        private static readonly string[] ElementFields = ["SA_DELUGE", "SA_VOLCANO", "SA_VIOLENTGALE", "SA_LANDPROTECTOR", "NJ_SUITON",
            "SO_CLOUD_KILL", "NPC_CLOUD_KILL", "SO_WARMER", "SC_CHAOSPANIC", "MH_POISON_MIST", "MH_LAVA_SLIDE", "SOA_TOTEM_OF_TUTELARY"];
        private static readonly string[] ClearedByFlag1 = ["SA_DELUGE", "SA_VOLCANO", "SA_VIOLENTGALE", "SA_LANDPROTECTOR", "NJ_SUITON",
            "NJ_KAENSIN", "SC_CHAOSPANIC", "MH_POISON_MIST", "MH_LAVA_SLIDE", "SOA_TOTEM_OF_TUTELARY"];

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var skills = map.Data!.Skills;
            var fields = ElementFields.Select(skills.IdOf).ToHashSet();
            var cleared = ClearedByFlag1.Select(skills.IdOf).ToHashSet();
            var mine = SkillUnits.Groups(map).Where(g => g.SrcId == src.Id).ToList();
            if (mine.Any(g => fields.Contains(g.SkillId)))
                foreach (var g in mine.Where(g => cleared.Contains(g.SkillId))) SkillUnits.DelGroup(map, g);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }
    }

    /// <summary>SOA_TALISMAN_OF_SOUL_STEALING: a magic hit that gives the caster SP.</summary>
    public sealed class SoulStealing() : SkillImpl(SOA_TALISMAN_OF_SOUL_STEALING)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 1250 * lv;
            ratio += Lv(src, SOA_TALISMAN_MASTERY) * 7 * lv;
            ratio += Lv(src, SOA_SOUL_MASTERY) * 7 * lv;
            ratio += 3 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
            var sp = (100 + SkillHelpers.Level(src) / 50) * lv; // the target is never a skill unit here
            SkillHelpers.Heal(map, src, 0, sp);
            UnitSkill.NoDamage(map, src, src, SkillId, sp);
        }
    }

    /// <summary>SOA_EXORCISM_OF_MALICIOUS_SOUL: uses up every soul; the ratio is multiplied by them.</summary>
    public sealed class Exorcism() : SplashSkillImpl(SOA_EXORCISM_OF_MALICIOUS_SOUL)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 150 * lv;
            ratio += Lv(src, SOA_SOUL_MASTERY) * 2;
            ratio += src.Status.Spl;
            if (target.Unit.Sc.Has(SoulReaperSc.SoulCurse) || src.Unit?.Sc.Has(SoulAsceticSc.TotemOfTutelary) == true) ratio += 100 * lv;
            if (src.Player is { } sd) ratio *= sd.SkillState.SoulBallOld;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd)
            {
                sd.SkillState.SoulBallOld = sd.SkillState.SoulBall; // remove old souls if any exist
                SoulBalls.Del(map, sd, sd.SkillState.SoulBall);
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>SOA_TALISMAN_OF_BLUE_DRAGON: a magic hit, then SC_T_FIRST_GOD on the caster.</summary>
    public sealed class BlueDragon() : SkillImpl(SOA_TALISMAN_OF_BLUE_DRAGON)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 1250 + 2650 * lv, 850 * lv, ref ratio);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
            StatusChange.ScStart1(map, src, src, SoulAsceticSc.TFirstGod, 100, 1, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>SOA_TALISMAN_OF_WHITE_TIGER: a splash around the caster; after the first god, the second.</summary>
    public sealed class WhiteTiger() : SplashSkillImpl(SOA_TALISMAN_OF_WHITE_TIGER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 600 + 1200 * lv, 400 + 400 * lv, ref ratio);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src.Sc.Has(SoulAsceticSc.TFirstGod))
                StatusChange.ScStart1(map, src, src, SoulAsceticSc.TSecondGod, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>SOA_TALISMAN_OF_RED_PHOENIX: a splash on the target; after the second god, the third.</summary>
    public sealed class RedPhoenix() : SplashSkillImpl(SOA_TALISMAN_OF_RED_PHOENIX)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 1650 + 2150 * lv, 600 + 500 * lv, ref ratio);

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.AreaTemp[0] = SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, SkillFlag.BctEnemy, null);
            if (src.Sc.Has(SoulAsceticSc.TSecondGod))
                StatusChange.ScStart1(map, src, src, SoulAsceticSc.TThirdGod, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>SOA_TALISMAN_OF_BLACK_TORTOISE: a ground unit hitting from the caster; after the third god, the fourth.</summary>
    public sealed class BlackTortoise() : SkillImpl(SOA_TALISMAN_OF_BLACK_TORTOISE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 2150 + 1600 * lv, 150 + 500 * lv, ref ratio);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (src.Sc.Has(SoulAsceticSc.TThirdGod))
                StatusChange.ScStart1(map, src, src, SoulAsceticSc.TFourthGod, 100, lv, UnitSkill.Time2(map, SkillId, lv));
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }
    }

    /// <summary>SOA_TALISMAN_OF_FOUR_BEARING_GOD: the hit count follows the god step.</summary>
    public sealed class FourBearingGod() : SplashSkillImpl(SOA_TALISMAN_OF_FOUR_BEARING_GOD)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit?.Sc is not { } sc) return;
            if (sc.Has(SoulAsceticSc.TFirstGod)) d.Div = 2;
            else if (sc.Has(SoulAsceticSc.TSecondGod)) d.Div = 3;
            else if (sc.Has(SoulAsceticSc.TThirdGod)) d.Div = 4;
            else if (sc.Has(SoulAsceticSc.TFourthGod)) d.Div = 5;
            else if (sc.Has(SoulAsceticSc.TFifthGod)) d.Div = 7;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 50 + 250 * lv;
            ratio += Lv(src, SOA_TALISMAN_MASTERY) * 15 * lv;
            ratio += 5 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>SOA_CIRCLE_OF_DIRECTIONS_AND_ELEMENTALS: needs the fourth or fifth god; gives the fifth.</summary>
    public sealed class CircleOfDirections() : SplashSkillImpl(SOA_CIRCLE_OF_DIRECTIONS_AND_ELEMENTALS)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => CheckCondition(p, SkillId);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 2000 * lv;
            ratio += Lv(src, SOA_TALISMAN_MASTERY) * 15 * lv;
            ratio += Lv(src, SOA_SOUL_MASTERY) * 15 * lv;
            ratio += 5 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.AreaTemp[0] = SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, SkillFlag.BctEnemy, null);
            StatusChange.ScStart1(map, src, src, SoulAsceticSc.TFifthGod, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>SOA_SOUL_OF_HEAVEN_AND_EARTH: full SP and SC_HEAVEN_AND_EARTH for the party; AP too with the totem.</summary>
    public sealed class SoulOfHeavenAndEarth() : SkillImpl(SOA_SOUL_OF_HEAVEN_AND_EARTH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                if (Combat.CheckDistance(src, target, MapInstance.AreaSize)) // animations don't play outside the visible range
                    UnitSkill.NoDamage(map, target, target, SkillId, lv);
                SkillHelpers.Heal(map, target, 0, Combat.StatusOf(target).MaxSp); // status_percent_heal(target, 0, 100)
                if (src != target && src.Sc.Has(SoulAsceticSc.TotemOfTutelary)) ApPort.Heal(target, 3 * lv);
                StatusChange.ScStart1(map, src, target, SoulAsceticSc.HeavenAndEarth, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    // ---- skill_calc_heal ----

    /// <summary>skill_calc_heal's SOA_TALISMAN_OF_PROTECTION base (skill.cpp:572-574); null for other skills.</summary>
    public static int? HealBase(BattleUnit src, int skillId, int lv)
    {
        if (skillId != SOA_TALISMAN_OF_PROTECTION) return null;
        var s = src.Status;
        var hp = (500 + Lv(src, SOA_TALISMAN_MASTERY) * 50) * lv * src.Level / 100;
        hp += (src.Level + s.Int) / 5 * 30 * s.Crt / 100;
        return hp;
    }

    // ---- status ----

    /// <summary>status_change_start values (status.cpp:12970-12990).</summary>
    public static void StartValues(MapInstance map, Unit? src, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case SoulAsceticSc.TalismanOfProtection:
                // the heal value is fixed per cast; the first heal tick applies on cast
                val3 = src is null ? 0 : MagicAttack.Heal(Combat.Side(src), Combat.Side(bl), map.Data!, new MapBattleRandom(map.Random),
                    SOA_TALISMAN_OF_PROTECTION, val1, true);
                val4 = (int)(tick / 3000);
                tickTime = 100;
                break;
            case SoulAsceticSc.TalismanOfWarrior or SoulAsceticSc.TalismanOfMagician: val2 = 2 * val1; break;
            case SoulAsceticSc.TFifthGod: val2 = 5 * val1; break;
            case SoulAsceticSc.TalismanOfFiveElements: val2 = 4 * val1; break;
            case SoulAsceticSc.HeavenAndEarth: val2 = 5 + 2 * val1; break;
        }
    }

    /// <summary>status_change_timer (status.cpp:15178-15197): SC_TALISMAN_OF_PROTECTION heals every 3 s while the caster
    /// is alive on the map and in the same party. 0 = end.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != SoulAsceticSc.TalismanOfProtection) return null;
        if (--e.Val4 < 0) return 0;
        if (map.Find(e.Val2) is not Player ssd || ssd.IsDead || bl is not Player sd
            || (ssd.Character.PartyId ?? 0) != (sd.Character.PartyId ?? 0))
        {
            e.Val4 = 0;
            return 0;
        }
        SkillHelpers.Heal(map, bl, e.Val3, 0);
        UnitSkill.NoDamage(map, null, bl, SkillIds.AL_HEAL, e.Val3);
        return 3000;
    }

    /// <summary>status_calc_patk / status_calc_smatk (status.cpp:8568-8569, 8603-8606).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(SoulAsceticSc.TalismanOfWarrior) is { } w) s.Patk += w.Val2;
        if (sc.Get(SoulAsceticSc.TalismanOfMagician) is { } m) s.Smatk += m.Val2;
        if (sc.Get(SoulAsceticSc.TFifthGod) is { } f) s.Smatk += f.Val2;
    }

    /// <summary>status_calc_pc: SOA_SOUL_MASTERY adds SPL (status.cpp:4333-4334).</summary>
    public static void BaseStats(Player p, StatusData s) => s.Spl += SkillTree.Check(p, SOA_SOUL_MASTERY);

    /// <summary>status_calc_pc (status.cpp:4947-4963): SC_TALISMAN_OF_FIVE_ELEMENTS, SC_HEAVEN_AND_EARTH.
    /// left_cardfix_to_right is on (player.conf), so the element bonus goes to the right hand only.</summary>
    public static void PcBonus(StatusChanges sc, BonusState b)
    {
        if (sc.Empty) return;
        if (sc.Get(SoulAsceticSc.TalismanOfFiveElements) is { } fe)
            foreach (var ele in new[] { EleFire, EleWater, EleWind, EleEarth, EleNeutral })
            {
                b.MagicAddEle[ele] += fe.Val2;
                b.RightWeapon.AddEle[ele] += fe.Val2;
            }
        if (sc.Get(SoulAsceticSc.HeavenAndEarth) is { } he)
        {
            b.MagicAtkEle[EleAll] += he.Val2;
            b.ShortAttackAtkRate += he.Val2;
            b.LongAttackAtkRate += he.Val2;
        }
    }

    // ---- skill units ----

    /// <summary>skill_unit_onplace_timer UNT_TOTEM_OF_TUTELARY (skill.cpp:7571-7590): heal players and give
    /// SC_TOTEM_OF_TUTELARY for one interval. True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != SOA_TOTEM_OF_TUTELARY) return false;
        var sk = map.Data!.Skills.Get(g.SkillId)!;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(sk)) <= 0 || !hit()) return true;
        if (bl is not Player) return true;
        var lv = g.SkillLv;
        var mastery = ss is Player sp ? SkillTree.Check(sp, SOA_TALISMAN_MASTERY) : 0;
        var crt = Combat.StatusOf(ss).Crt;
        var level = SkillHelpers.Level(ss);
        var hp = 500 + 500 * lv + 50 * mastery * lv + 5 * crt * lv;
        hp *= level / 100;
        var spHeal = 50 * lv + 5 * mastery * lv + 5 * crt * lv;
        spHeal *= level / 100;
        SkillHelpers.Heal(map, bl, hp, spHeal);
        StatusChange.ScStart1(map, ss, bl, SoulAsceticSc.TotemOfTutelary, 100, lv, g.Interval + 100);
        return true;
    }

    /// <summary>skill_unit_onplace_timer UNT_DUMMYSKILL for SOA_TALISMAN_OF_BLACK_TORTOISE (skill.cpp:6892-6895): the caster
    /// is the damage source, not the unit.</summary>
    public static bool HitsFromCaster(int skillId) => skillId == SOA_TALISMAN_OF_BLACK_TORTOISE;
}
