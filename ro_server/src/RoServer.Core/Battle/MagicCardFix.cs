// The item bonus parts of magic damage, Renewal. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/battle.cpp battle_calc_cardfix BF_MAGIC 769-806 (setup, cardfix_monster_physical), 808-935
//     (APPLY_CARDFIX_RE: magic_addsize, magic_addrace2 + add_mdmg, magic_addele, battle_calc_cardfix_debuff,
//     magic_atk_ele, magic_addrace, magic_addclass; the target's subele, subele2, magic_subdefele, subsize,
//     magic_subsize, subrace2, subrace, subrace3, subclass, add_mdef, magic_def_rate);
//   battle_calc_cardfix BF_MISC 1162-1211 (CalcMisc, for bMiscAtkDef);
//   battle_calc_magic_attack: ignore_mdef_ele / ignore_mdef_race 6030-6035, ignore_mdef_by_race / _class / _race2 6072-6091.
// status_get_race2 (status.cpp:9260-9269) is Race2 below: the mob_db RaceGroups of a monster or pet.
// Left out: SC_MDEF_RATE on the target (no such status in ro_server yet).
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Core.Status;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

public static class MagicCardFix
{
    private static int Idx(int v, int max) => v >= 0 && v < max ? v : 0;
    /// <summary>status_get_class_ (e_aegis_monsterclass): CLASS_NORMAL for anything that is not a monster.</summary>
    private static int AegisClass(BattleUnit u) => u.Unit is Units.Mob m ? (int)m.Data.Class : 0;
    /// <summary>status_get_class: the monster id or the player's job.</summary>
    private static int ClassId(BattleUnit u) => u.Unit is Units.Mob m ? m.Data.Id : u.Player?.Character.Class ?? 0;

    /// <summary>status_get_race2: the race groups of a monster or a pet; none for anything else.</summary>
    // Ported from rathena src/map/status.cpp:9260-9269 (commit 1c33058), GPL-3.0
    public static IReadOnlyList<int> Race2(Units.Unit? u) => u switch
    {
        Units.Mob m => m.Data.Race2,
        Units.Pet pet => pet.Mob.Race2,
        _ => [],
    };

    /// <summary>APPLY_CARDFIX_RE (battle.cpp:816): rounded down after every step.</summary>
    private static long Re(long damage, int fix) => damage - damage * (100 - Math.Max(0, 100 + fix)) / 100;
    /// <summary>APPLY_CARDFIX (battle.cpp:803): base 1000.</summary>
    private static long Apply(long damage, int fix) => damage - damage * (1000 - Math.Max(0, fix)) / 1000;

    private static bool FlagMatches(int bonusFlag, int flag) =>
        (bonusFlag & flag & BonusDims.BfWeaponMask) != 0 && (bonusFlag & flag & BonusDims.BfRangeMask) != 0 && (bonusFlag & flag & BonusDims.BfSkillMask) != 0;

    /// <summary>
    /// battle_calc_cardfix(BF_MAGIC, ...) for Renewal: the damage after the attacker's and the target's card bonuses
    /// (and the target's elemental debuffs). <paramref name="ignoreAtkCard"/>, <paramref name="ignoreDefCard"/> and
    /// <paramref name="ignoreElement"/> are NK_IGNOREATKCARD, NK_IGNOREDEFCARD and NK_IGNOREELEMENT of the skill.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:769-935 (commit 1c33058), GPL-3.0
    public static long Calc(BattleUnit src, BattleUnit target, GameData data, int ele, long damage, int flag,
        bool ignoreAtkCard, bool ignoreDefCard, bool ignoreElement)
    {
        if (damage == 0) return 0;
        if (src.Type == BlType.Mob && data.Battle.Get("cardfix_monster_physical", 1) != 0)
        {
            flag |= BfWeapon;
            flag &= ~BfMagic;
        }
        var tSize = Idx(target.Size, BonusDims.SzMax);
        var tEle = Idx(target.DefElement, BonusDims.EleMax);
        var tRace = Idx(target.Race, BonusDims.RcMax);
        var tClass = Idx(AegisClass(target), BonusDims.ClassMax);
        const int rcAll = BonusDims.RcAll, eleAll = BonusDims.EleAll, szAll = BonusDims.SzAll, classAll = BonusDims.ClassAll;
        var sd = src.Player is { } sp ? StatusCalcPort.BonusOf(sp) : null;

        if (sd is not null && !ignoreAtkCard)
        {
            // size, race2, ele, atk_ele, race, class (battle.cpp:812-818)
            damage = Re(damage, sd.MagicAddSize[tSize] + sd.MagicAddSize[szAll]);
            var race2Val = 0; // race2 is the same as the bonus per class ID
            foreach (var r2 in Race2(target.Unit)) race2Val += sd.MagicAddRace2[r2];
            var tId = ClassId(target);
            foreach (var it in sd.AddMdmg)
                if (it.Id == tId) { race2Val += it.Val; break; }
            damage = Re(damage, race2Val);
            if (!ignoreElement)
                damage = Re(damage, sd.MagicAddEle[tEle] + sd.MagicAddEle[eleAll] + sd.MagicAddEleScript[tEle] + sd.MagicAddEleScript[eleAll]);
        }
        // Statuses that affect the target's element, right after magic_addele (battle.cpp:837-840)
        if (target.Unit?.Sc is { } tsc && !ignoreDefCard && !ignoreElement)
            damage = Skills.SorcererSkills.CardfixDebuff(tsc, ele, damage);
        if (sd is not null && !ignoreAtkCard)
        {
            if (!ignoreElement) damage = MagicAttack.MagicAtkEleFix(sd, ele, damage); // battle.cpp:841-844
            damage = Re(damage, sd.MagicAddRace[tRace] + sd.MagicAddRace[rcAll]);
            damage = Re(damage, sd.MagicAddClass[tClass] + sd.MagicAddClass[classAll]);
        }

        // Affected by target DEF bonuses (battle.cpp:869-934)
        if (target.Player is { } tp && !ignoreDefCard)
        {
            var tsd = StatusCalcPort.BonusOf(tp);
            var cardfix = 1000;
            var sSize = Idx(src.Size, BonusDims.SzMax);
            var sRace = Idx(src.Race, BonusDims.RcMax);
            var sClass = Idx(AegisClass(src), BonusDims.ClassMax);
            if (!ignoreElement)
            {
                var rh = Idx(ele, BonusDims.EleMax);
                var eleFix = tsd.SubEle[rh] + tsd.SubEle[eleAll] + tsd.SubEleScript[rh] + tsd.SubEleScript[eleAll];
                foreach (var it in tsd.SubEle2)
                    if ((it.Key == eleAll || it.Key == rh) && FlagMatches(it.Flag, flag)) eleFix += it.Rate;
                var sDefEle = Idx(src.DefElement, BonusDims.EleMax); // s_defele = status_get_element(src) when tsd
                eleFix += tsd.MagicSubDefEle[sDefEle] + tsd.MagicSubDefEle[eleAll];
                cardfix = cardfix * (100 - eleFix) / 100;
            }
            cardfix = cardfix * (100 - tsd.SubSize[sSize] - tsd.SubSize[szAll]) / 100;
            cardfix = cardfix * (100 - tsd.MagicSubSize[sSize] - tsd.MagicSubSize[szAll]) / 100;
            var race2Fix = 0; // subrace2 of the attacker's race2 (battle.cpp:899-903)
            foreach (var r2 in Race2(src.Unit)) race2Fix += tsd.SubRace2[r2];
            cardfix = cardfix * (100 - race2Fix) / 100;
            var raceFix = tsd.SubRace[sRace] + tsd.SubRace[rcAll];
            foreach (var it in tsd.SubRace3)
                if ((it.Key == rcAll || it.Key == sRace) && FlagMatches(it.Flag, flag)) raceFix += it.Rate;
            cardfix = cardfix * (100 - raceFix) / 100;
            cardfix = cardfix * (100 - tsd.SubClass[sClass] - tsd.SubClass[classAll]) / 100;
            var sId = ClassId(src);
            foreach (var it in tsd.AddMdef)
                if (it.Id == sId) { cardfix = cardfix * (100 - it.Val) / 100; break; }
            cardfix = cardfix * (100 - tsd.MagicDefRate) / 100;
            if (tp.Sc.Get(265) is { } mdefRate) cardfix = cardfix * (100 - mdefRate.Val1) / 100; // SC_MDEF_RATE (battle.cpp:932-933)
            damage = Apply(damage, cardfix);
        }
        return damage;
    }

    /// <summary>
    /// battle_calc_cardfix(BF_MISC, ...): the damage after the target's card bonuses (subele, subdefele, subrace, subsize,
    /// subrace2, subclass, bMiscAtkDef, bNearAtkDef / bLongAtkDef) and its elemental debuffs. The flags are NK_IGNOREDEFCARD,
    /// NK_IGNOREELEMENT and NK_IGNORELONGCARD of the skill.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:769-806 and 1162-1211 (commit 1c33058), GPL-3.0
    public static long CalcMisc(BattleUnit src, BattleUnit target, GameData data, int ele, long damage, int flag,
        bool ignoreDefCard, bool ignoreElement, bool ignoreLongCard)
    {
        if (damage == 0) return 0;
        if (src.Type == BlType.Mob && data.Battle.Get("cardfix_monster_physical", 1) != 0)
        {
            flag |= BfWeapon;
            flag &= ~BfMagic;
        }
        const int rcAll = BonusDims.RcAll, eleAll = BonusDims.EleAll, szAll = BonusDims.SzAll, classAll = BonusDims.ClassAll;
        // Affected by target DEF bonuses
        if (target.Player is { } tp && !ignoreDefCard)
        {
            var tsd = StatusCalcPort.BonusOf(tp);
            var cardfix = 1000;
            if (!ignoreElement)
            {
                var rh = Idx(ele, BonusDims.EleMax);
                var eleFix = tsd.SubEle[rh] + tsd.SubEle[eleAll] + tsd.SubEleScript[rh] + tsd.SubEleScript[eleAll];
                foreach (var it in tsd.SubEle2)
                    if (it.Key == rh && FlagMatches(it.Flag, flag)) eleFix += it.Rate;
                var sDefEle = Idx(src.DefElement, BonusDims.EleMax); // s_defele = status_get_element(src) when tsd
                eleFix += tsd.SubDefEle[sDefEle] + tsd.SubDefEle[eleAll];
                cardfix = cardfix * (100 - eleFix) / 100;
            }
            var sRace = Idx(src.Race, BonusDims.RcMax);
            var raceFix = tsd.SubRace[sRace] + tsd.SubRace[rcAll];
            foreach (var it in tsd.SubRace3)
                if ((it.Key == rcAll || it.Key == sRace) && FlagMatches(it.Flag, flag)) raceFix += it.Rate;
            cardfix = cardfix * (100 - raceFix) / 100;
            var sSize = Idx(src.Size, BonusDims.SzMax);
            cardfix = cardfix * (100 - tsd.SubSize[sSize] - tsd.SubSize[szAll]) / 100;
            raceFix = 0;
            foreach (var r2 in Race2(src.Unit)) raceFix += tsd.SubRace2[r2];
            cardfix = cardfix * (100 - raceFix) / 100;
            var sClass = Idx(AegisClass(src), BonusDims.ClassMax);
            cardfix = cardfix * (100 - tsd.SubClass[sClass] - tsd.SubClass[classAll]) / 100;
            cardfix = cardfix * (100 - tsd.MiscDefRate) / 100;
            if ((flag & BonusDims.BfShort) != 0) cardfix = cardfix * (100 - tsd.NearAttackDefRate) / 100;
            else if (!ignoreLongCard) cardfix = cardfix * (100 - tsd.LongAttackDefRate) / 100; // BF_LONG (there's no other choice)
            damage = Apply(damage, cardfix);
        }
        // Custom on BF_MISC to follow SC_ debuff BF_MAGIC renewal behavior
        if (target.Unit?.Sc is { } tsc && !ignoreDefCard && !ignoreElement)
            damage = Apply(damage, (int)Skills.SorcererSkills.CardfixDebuff(tsc, ele, 1000));
        return damage;
    }

    /// <summary>bIgnoreMdefEle / bIgnoreMdefRace: the attack ignores MDEF altogether (battle.cpp:6030-6035).</summary>
    public static bool IgnoresMdef(BattleUnit src, BattleUnit target)
    {
        if (src.Player is not { } sp) return false;
        var sd = StatusCalcPort.BonusOf(sp);
        int ele = Idx(target.DefElement, BonusDims.EleMax), race = Idx(target.Race, BonusDims.RcMax);
        return (sd.IgnoreMdefEle & (1 << ele)) != 0 || (sd.IgnoreMdefEle & (1 << BonusDims.EleAll)) != 0
            || (sd.IgnoreMdefRace & (1 << race)) != 0 || (sd.IgnoreMdefRace & (1 << BonusDims.RcAll)) != 0;
    }

    /// <summary>The % of MDEF the attacker's bonuses ignore: ignore_mdef_by_race / _class (+ _race2) (battle.cpp:6080-6088).</summary>
    public static int IgnoreMdefRate(BattleUnit src, BattleUnit target)
    {
        if (src.Player is not { } sp) return 0;
        var sd = StatusCalcPort.BonusOf(sp);
        int race = Idx(target.Race, BonusDims.RcMax), cls = Idx(AegisClass(target), BonusDims.ClassMax);
        var i = sd.IgnoreMdefByRace[race] + sd.IgnoreMdefByRace[BonusDims.RcAll] + sd.IgnoreMdefByClass[cls] + sd.IgnoreMdefByClass[BonusDims.ClassAll];
        foreach (var r2 in Race2(target.Unit)) i += sd.IgnoreMdefByRace2[r2]; // battle.cpp:6084-6087
        return i;
    }

    /// <summary>sd->bonus.skill_ratio (bSkillRatio), added to every skill ratio (battle.cpp:4423-4424, 5873-5874).</summary>
    public static int SkillRatioBonus(BattleUnit src) => src.Player is { } sp ? StatusCalcPort.BonusOf(sp).SkillRatio : 0;
}
