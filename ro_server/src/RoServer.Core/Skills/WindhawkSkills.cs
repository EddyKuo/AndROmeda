// Windhawk skills. Ported from rathena src/map/skills/archer/hawkrush.cpp, hawkmastery.cpp, hawkboomerang.cpp,
// galestorm.cpp, crescivebolt.cpp, deepblindtrap.cpp, solidtrap.cpp, swifttrap.cpp, flametrap.cpp, wildwalk.cpp and
// skill_factory_archer.cpp:339-362 (WH_CALAMITYGALE and WH_WIND_SIGN are StatusSkillImpl), src/config/const.hpp:94-96
// (RE_LVL_DMOD) (commit 1c33058), GPL-3.0, with:
//   skill.cpp skill_additional_effect 1350-1379 (on a normal attack: Blitz Beat with the falcon and a bow, Warg Strike
//     with the warg, Hawk Rush with the falcon and a bow, in that order, before Gank), skill_attack 3271-3272 and
//     battle.cpp battle_weapon_attack 7765-7766 (a ranged hit on a target under SC_WINDSIGN gives the attacker 1 AP),
//     skill_blown 2263-2264 (knockback ends SC_CRESCIVEBOLT), skill_check_condition_castbegin 8778-8796 (RA_WUGMASTERY
//     and RA_WUGRIDER refuse a falcon unless WH_HAWK_M is learned or warg_can_falcon) and 9050-9055 (ST_FALCON),
//     skill_unitsetting 6147-6152 (the traps last 3000 ms longer per WH_ADVANCED_TRAP level), skill_unit_onplace_timer
//     6812-6822 (UNT_DEEPBLINDTRAP .. UNT_FLAMETRAP hit with skill_attack), skill_get_requirement 9819-9820
//     (SC_CRESCIVEBOLT raises the SP cost), skill_castend_id 5042-5046 and skill_castend_pos 5314-5319 (the Crescive
//     Bolt and Advanced Trap GiveAp bonuses, in Status/ApPort.cs);
//   clif.cpp clif_parse_WalkToXY 11411 (a walk request ends SC_CRESCIVEBOLT);
//   status.cpp status_change_start 12491-12492 (SC_UNLIMIT values), 12889-12896 (SC_WINDSIGN, SC_CALAMITYGALE starts
//     Unlimit level 5), 13011-13013 (SC_WILD_WALK), status_calc_flee 7663-7664, status_calc_speed 8192-8193;
//   battle.cpp is_attack_critical 3106-3108 (Gale Storm only crits under Calamity Gale), battle_attack_sc_bonus 4638-4648
//     (SC_UNLIMIT on ranged weapon hits).
// Coverage: all 14 WH_ skills. WH_ADVANCED_TRAP and WH_NATUREFRIENDLY are passives read by the formulas here;
// WH_HAWK_M toggles the falcon; RA_UNLIMIT's status (SC_UNLIMIT, also started by Calamity Gale) is ported here as well.
// AP: ApCost (Calamity Gale 120, Hawk Boomerang 12, Wild Walk 5) and GiveAp (traps, Crescive Bolt) go through the
// generic requirement code (Status/ApPort.cs); Gale Storm's 10 AP for 3+ targets and Wind Sign's AP are here.
// Line-level review 2026-12-12 against the files above: formulas, requirements (bow, arrows x5 / x1, ST_FALCON,
// Special_Alloy_Trap x2), cast/delay/cooldown (all from skill_db.yml) and statuses match; fixed then: the normal-attack
// trigger order and the missing Blitz Beat / Warg Strike triggers, the warg/falcon checks and all AP effects.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Core.Primitives;

namespace RoServer.Core.Skills;

/// <summary>The Windhawk sc_type values (status.hpp enum sc_type order).</summary>
public static class WindhawkSc
{
    public const int Unlimit = 561, WindSign = 797, CresciveBolt = 798, CalamityGale = 799, WildWalk = 1020;
}

public static class WindhawkSkills
{
    public const int WH_ADVANCED_TRAP = 5323, WH_WIND_SIGN = 5324, WH_NATUREFRIENDLY = 5325, WH_HAWKRUSH = 5326, WH_HAWK_M = 5327,
        WH_CALAMITYGALE = 5328, WH_HAWKBOOMERANG = 5329, WH_GALESTORM = 5330, WH_DEEPBLINDTRAP = 5331, WH_SOLIDTRAP = 5332,
        WH_SWIFTTRAP = 5333, WH_CRESCIVE_BOLT = 5334, WH_FLAMETRAP = 5335, WH_WILD_WALK = 6520;
    private const int RC_BRUTE = 2, RC_FISH = 5, W_BOW = 11;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(WH_WIND_SIGN));
        add(new StatusSkillImpl(WH_CALAMITYGALE));
        add(new HawkRush());
        add(new HawkMastery());
        add(new HawkBoomerang());
        add(new GaleStorm());
        add(new CresciveBolt());
        add(new WildWalk());
        add(new WindhawkTrap(WH_DEEPBLINDTRAP));
        add(new WindhawkTrap(WH_SOLIDTRAP));
        add(new WindhawkTrap(WH_SWIFTTRAP));
        add(new WindhawkTrap(WH_FLAMETRAP));
    }

    public static bool IsFalcon(Player p) => (p.Character.Option & UnitOption.OptionFalcon) != 0;

    /// <summary>pc_checkskill for a player, 0 for anything else.</summary>
    private static int Lv(BattleUnit u, int skillId) => u.Unit is Player p ? SkillTree.Check(p, skillId) : 0;

    private static bool BruteOrFish(BattleUnit t) => t.Race is RC_BRUTE or RC_FISH;

    private static bool Calamity(BattleUnit src) => src.Unit?.Sc.Has(WindhawkSc.CalamityGale) == true;

    /// <summary>skill_check_condition_castbegin's ST_FALCON (skill.cpp:9050-9055).</summary>
    private static bool NeedFalcon(Player p, int skillId)
    {
        if (IsFalcon(p)) return true;
        UnitSkill.Fail(p, skillId);
        return false;
    }

    /// <summary>WH_HAWKRUSH: also cast on its own by normal bow attacks (Hawk Rush auto trigger).</summary>
    public sealed class HawkRush() : WeaponSkillImpl(WH_HAWKRUSH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 * lv + 5 * src.Status.Con;
            if (src.Unit is Player) ratio += ratio * Lv(src, WH_NATUREFRIENDLY) / 10;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => NeedFalcon(p, SkillId);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>WH_HAWK_M: call the falcon or send it away.</summary>
    public sealed class HawkMastery() : SkillImpl(WH_HAWK_M)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var opt = sd.Character.Option;
            ScriptUnits.SetOption(sd, map.Data!, IsFalcon(sd) ? opt & ~UnitOption.OptionFalcon : opt | UnitOption.OptionFalcon);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class HawkBoomerang() : WeaponSkillImpl(WH_HAWKBOOMERANG)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 600 * lv + 10 * src.Status.Con;
            if (src.Unit is Player) ratio += ratio * Lv(src, WH_NATUREFRIENDLY) / 10;
            if (BruteOrFish(target)) ratio += ratio * 50 / 100;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => NeedFalcon(p, SkillId);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>WH_GALESTORM: SkillImplRecursiveDamageSplash; it can only crit under Calamity Gale (NoCritical).</summary>
    public sealed class GaleStorm() : SplashSkillImpl(WH_GALESTORM)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1350 * lv;
            ratio += 10 * src.Status.Con;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (Calamity(src) && BruteOrFish(target)) ratio += ratio * 50 / 100;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) // splashSearch: 10 AP when 3 or more enemies are in the splash area
            {
                var sk = map.Data!.Skills.Get(SkillId)!;
                if (src is Player sd && SkillAttack.ForEachInRange(map, target, sk.GetSplash(lv), src, SkillFlag.BctEnemy, null) >= 3)
                    Status.ApPort.Heal(sd, 10);
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            }
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>WH_CRESCIVE_BOLT: each cast adds a stack of SC_CRESCIVEBOLT (up to 3), each worth 20% more damage and SP.</summary>
    public sealed class CresciveBolt() : WeaponSkillImpl(WH_CRESCIVE_BOLT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 1300 * lv;
            ratio += 5 * src.Status.Con;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit?.Sc is not { } sc) return;
            if (sc.Get(WindhawkSc.CresciveBolt) is { } cb) ratio += ratio * (20 * cb.Val1) / 100;
            if (sc.Has(WindhawkSc.CalamityGale))
            {
                ratio += ratio * 20 / 100;
                if (BruteOrFish(target)) ratio += ratio * 50 / 100;
            }
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            var stacks = src.Sc.Get(WindhawkSc.CresciveBolt) is { } cb ? Math.Min(3, 1 + cb.Val1) : 1;
            StatusChange.ScStart1(map, src, src, WindhawkSc.CresciveBolt, 100, stacks, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>WH_WILD_WALK: a falcon hit, then SC_WILD_WALK (FLEE and movement speed) on the caster.</summary>
    public sealed class WildWalk() : WeaponSkillImpl(WH_WILD_WALK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1800 + 2800 * lv;
            ratio += 5 * src.Status.Con;
            ratio += ratio * Lv(src, WH_NATUREFRIENDLY) / 10;
            ratio += ratio * Lv(src, SkillIds.HT_STEELCROW) / 10;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => NeedFalcon(p, SkillId);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            StatusChange.ScStart1(map, src, src, WindhawkSc.WildWalk, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>WH_DEEPBLINDTRAP, WH_SOLIDTRAP, WH_SWIFTTRAP, WH_FLAMETRAP: a ground unit that hits every 500 ms.</summary>
    public sealed class WindhawkTrap(int skillId) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 850 * lv + 5 * src.Status.Con;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            ratio += ratio * (20 * AdvancedTrap(src.Unit)) / 100;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            // skill_unitsetting (skill.cpp:6147-6152): limit += 3000 * WH_ADVANCED_TRAP
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is { } g) g.Limit += 3000 * AdvancedTrap(src);
        }
    }

    /// <summary>WH_ADVANCED_TRAP's level: the player's, 5 for anything else.</summary>
    private static int AdvancedTrap(Unit? u) => u is Player p ? SkillTree.Check(p, WH_ADVANCED_TRAP) : 5;

    private static bool IsTrap(int skillId) => skillId is WH_DEEPBLINDTRAP or WH_SOLIDTRAP or WH_SWIFTTRAP or WH_FLAMETRAP;

    // ---- shared hooks ----

    /// <summary>skill_unit_onplace_timer (skill.cpp:6812-6822): the Windhawk trap units hit whoever stands in them.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (!IsTrap(g.SkillId)) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(map.Data!.Skills.Get(g.SkillId)!)) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(g.SkillId)!), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>
    /// skill_additional_effect (skill.cpp:1350-1379) on a normal attack: Blitz Beat (falcon and bow), Warg Strike (warg)
    /// and Hawk Rush (falcon and bow) may go off, in this order.
    /// </summary>
    public static void NormalAttackTriggers(MapInstance map, Player sd, Unit bl, long tick)
    {
        var st = sd.Status;
        int skill;
        if (IsFalcon(sd) && st.Weapon == W_BOW && (skill = SkillTree.Check(sd, SkillIds.HT_BLITZBEAT)) > 0
            && map.Random.Next(1000) <= st.Luk * 10 / 3 + 1)
        {
            var mapId = map.Data!.Jobs.Get(sd.Character.Class)?.MapId ?? 0;
            var rate = map.Data.Jobs.IsJob(mapId, 0xffff, "RANGER") ? 5 : (sd.Character.JobLevel + 9) / 10;
            UnitSkill.CastEndDamageId(map, sd, bl, SkillIds.HT_BLITZBEAT, skill < rate ? skill : rate, tick, SkillFlag.Level);
        }
        if (RangerSkills.IsWug(sd) && (skill = SkillTree.Check(sd, RangerSkills.RA_WUGSTRIKE)) > 0)
        {
            var rate = st.Luk * 10 / 3 + 1;
            if (IsFalcon(sd)) rate /= 3;
            if (map.Random.Next(1000) <= rate) UnitSkill.CastEndDamageId(map, sd, bl, RangerSkills.RA_WUGSTRIKE, skill, tick, 0);
        }
        if (IsFalcon(sd) && st.Weapon == W_BOW && (skill = SkillTree.Check(sd, WH_HAWKRUSH)) > 0)
        {
            var rate = st.Con * 10 / 3 + 1;
            rate += rate * (20 * SkillTree.Check(sd, WH_NATUREFRIENDLY)) / 100;
            if (map.Random.Next(1000) <= rate) UnitSkill.CastEndDamageId(map, sd, bl, WH_HAWKRUSH, skill, tick, 0);
        }
    }

    /// <summary>skill_attack (skill.cpp:3271-3272) and battle_weapon_attack (battle.cpp:7765-7766): a ranged hit on a
    /// target under SC_WINDSIGN gives the attacking player 1 AP with the status's chance.</summary>
    public static void WindSignAp(MapInstance map, Unit src, Unit target, int bflag)
    {
        if (src is not Player sd || (bflag & 0x40) == 0 || target.Sc.Get(WindhawkSc.WindSign) is not { } ws) return; // BF_LONG
        if (map.Random.Next(100) < ws.Val2) Status.ApPort.Heal(sd, 1);
    }

    /// <summary>skill_check_condition_castbegin for RA_WUGMASTERY / RA_WUGRIDER (skill.cpp:8778-8796): a falcon blocks the
    /// warg unless WH_HAWK_M is learned (or warg_can_falcon is on).</summary>
    public static bool FalconBlocksWarg(MapInstance map, Player sd) =>
        IsFalcon(sd) && SkillTree.Check(sd, WH_HAWK_M) == 0 && map.Data!.Battle.Get("warg_can_falcon", 0) == 0;

    /// <summary>is_attack_critical (battle.cpp:3106-3108): Gale Storm cannot crit without Calamity Gale.</summary>
    public static bool NoCritical(Unit? src, int skillId) =>
        skillId == WH_GALESTORM && src is not null && !src.Sc.Has(WindhawkSc.CalamityGale);

    /// <summary>battle_attack_sc_bonus (battle.cpp:4638-4648): SC_UNLIMIT on ranged non-magic hits, except the warg skills.</summary>
    public static int UnlimitRate(Unit? src, int skillId, int bflag)
    {
        if (src?.Sc.Get(WindhawkSc.Unlimit) is not { } u || (bflag & (0x40 | 0x2)) != 0x40) return 0; // BF_LONG, not BF_MAGIC
        return skillId is RangerSkills.RA_WUGDASH or RangerSkills.RA_WUGSTRIKE or RangerSkills.RA_WUGBITE ? 0 : u.Val2;
    }

    /// <summary>skill_get_requirement (skill.cpp:9819-9820): each Crescive Bolt stack costs 20% more SP.</summary>
    public static int AdjustSp(StatusChanges sc, int sp) =>
        sc.Get(WindhawkSc.CresciveBolt) is { } cb ? sp + sp * (20 * cb.Val1) / 100 : sp;

    /// <summary>skill_blown (skill.cpp:2263-2264) and clif_parse_WalkToXY (clif.cpp:11411) end SC_CRESCIVEBOLT.</summary>
    public static void EndCresciveBolt(MapInstance map, Unit bl)
    {
        if (bl.Sc.Has(WindhawkSc.CresciveBolt)) StatusChange.End(map, bl, WindhawkSc.CresciveBolt);
    }

    /// <summary>status_calc_flee (status.cpp:7663-7664): SC_WILD_WALK.</summary>
    public static int Flee(StatusChanges sc) => sc.Get(WindhawkSc.WildWalk)?.Val3 ?? 0;

    /// <summary>status_calc_speed's speed-up part (status.cpp:8192-8193): SC_WILD_WALK.</summary>
    public static int Haste(StatusChanges sc) => sc.Get(WindhawkSc.WildWalk)?.Val2 ?? 0;

    // ---- status hooks (ThirdJobHooks.cs) ----

    /// <summary>status_change_start's values (status.cpp:12491-12492, 12889-12896, 13011-13013).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val3)
    {
        switch (type)
        {
            case WindhawkSc.Unlimit:
                val2 = 50 * val1;
                break;
            case WindhawkSc.WindSign:
                val2 = 8 + 6 * val1; // chance to gain AP on attack
                if (val1 == 5) val2 += 2; // 40% on level 5
                break;
            case WindhawkSc.CalamityGale: // Unlimit runs along with this
                StatusChange.ScStart1(map, bl, bl, WindhawkSc.Unlimit, 100, 5, UnitSkill.Time(map, RangerSkills.RA_UNLIMIT, 5));
                break;
            case WindhawkSc.WildWalk:
                val2 = (1 + val1 / 2) * 25;
                val3 = 50 + 50 * val1;
                break;
        }
    }
}
