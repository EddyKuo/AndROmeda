// skill_attack and the area helpers skills use. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skill.cpp skill_attack 2700-3190, skill_area_sub 3618-3650, skill_area_sub_count 3660-3663,
//     skill_additional_effect 1050-1345 (only the impl->applyAdditionalEffects hook and the dmg_lv checks);
//   src/map/battle.cpp battle_calc_attack 7040-7075, battle_delay_damage 414-490 (with additional effects),
//     battle_check_target (enemy / not enemy only).
// Magic reflection (Kaite, Maya, Magic Mirror) is in Battle/MagicReflect.cs (skill.cpp:2780-2860).
// Left out: pet skills and the per-skill packet variants other than the first-job ones.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Skills;

/// <summary>battle.hpp e_battle_flag attack types (BF_WEAPON, BF_MAGIC, BF_MISC).</summary>
public enum BattleFlagType { Weapon = 0x0001, Magic = 0x0002, Misc = 0x0004 }

/// <summary>A finished skill damage roll (struct Damage with the flag that tells weapon / magic / misc and range).</summary>
public sealed record SkillDamage(long Damage1, long Damage2, DamageType Type, DamageLevel Level, int Div, int Amotion, int Dmotion, int Flag)
{
    public long Total => Damage1 + Damage2;
    /// <summary>struct Damage blewcount: skill_get_blewcount, changed by SkillImpl.ModifyDamageData.</summary>
    public int Blewcount { get; init; }
}

public static class SkillAttack
{
    /// <summary>skill_area_temp: per map thread (each map runs on its own actor thread).</summary>
    [ThreadStatic] private static int[]? _areaTemp;
    public static int[] AreaTemp => _areaTemp ??= new int[8];

    public static BattleFlagType TypeOf(SkillData s) =>
        (s.SkillType & 2) != 0 ? BattleFlagType.Magic : (s.SkillType & 4) != 0 ? BattleFlagType.Misc : BattleFlagType.Weapon;

    /// <summary>battle_check_target for the flags skills pass (no parties, guilds or PvP yet).</summary>
    public static bool CheckTarget(Unit src, Unit target, int flag)
    {
        if (target.IsDead || target.Map is null) return false;
        if (Battle.Combat.PermissionDisables(src, target)) return false; // disable_pvm / disable_pvp (battle.cpp:7894-7908)
        if (target is SkillUnitBl su) return SkillUnitBlocks.CheckTarget(src, su, flag); // battle.cpp:7940-7988
        if (target is not (Player or Mob or Companion)) return false;
        if (target is Player p && !p.OnMap) return false;
        var bct = flag & SkillFlag.BctAll;
        if (bct == SkillFlag.BctAll) return true;
        if (bct == 0) return false; // BCT_NOONE
        // battle_check_target (battle.cpp:8125-8221): self / party / guild state first; alliance takes precedence over enemy
        var state = WoeBattle.FriendState(src, target);
        if ((state & SkillFlag.BctSelf) == 0 && Combat.IsEnemy(src, target)) state |= SkillFlag.BctEnemy;
        if (state == 0) state = SkillFlag.BctNeutral;
        else if ((state & SkillFlag.BctEnemy) != 0 && (state & (SkillFlag.BctSelf | SkillFlag.BctParty | SkillFlag.BctGuild)) != 0)
            state &= ~SkillFlag.BctEnemy;
        return (bct & state) != 0;
    }

    /// <summary>map_foreachinallrange(skill_area_sub, center, range, BL_CHAR, src, ..., flag, func): returns the count.</summary>
    public static int ForEachInRange(MapInstance map, Unit center, int range, Unit src, int flag, Action<Unit>? func, bool skillUnits = false,
        bool hidden = false, (int SkillId, int Lv, long Tick)? preamble = null) =>
        ForEachInArea(map, center.X - range, center.Y - range, center.X + range, center.Y + range, src, flag, func, skillUnits, hidden, preamble);

    /// <summary>map_foreachinshootrange: like ForEachInRange, but with skill_wall_check only units in line of sight.</summary>
    // Ported from rathena src/map/map.cpp map_foreachinshootrange (commit 1c33058), GPL-3.0
    public static int ForEachInShootRange(MapInstance map, Unit center, int range, Unit src, int flag, Action<Unit>? func)
    {
        if (map.Data!.Battle.Get("skill_wall_check", 1) == 0) return ForEachInRange(map, center, range, src, flag, func);
        return ForEachInArea(map, center.X - range, center.Y - range, center.X + range, center.Y + range, src, flag,
            func is null ? null : bl =>
            {
                if (Battle.Combat.PathSearchLong(map.Cells, center.X, center.Y, bl.X, bl.Y)) func(bl);
            });
    }

    /// <summary>
    /// map_foreachindir(skill_area_sub, ...): the units in a band of width range*2+1, length cells long, from (x0, y0)
    /// towards (x1, y1), starting offset cells out. skill_eightpath_same_cell is yes (the caster's cell counts).
    /// </summary>
    // Ported from rathena src/map/map.cpp:1453-1585 (commit 1c33058), GPL-3.0
    public static int ForEachInDir(MapInstance map, int x0, int y0, int x1, int y1, int range, int length, int offset, Unit src, int flag,
        Action<Unit>? func)
    {
        var dir = SkillUnits.CalcDirXy(x0, y0, x1, y1, 6); // DIR_EAST
        var dx = World.PathSearchPort.DirX[dir];
        var dy = World.PathSearchPort.DirY[dir];
        if (range < 0 || length < 1 || offset < 0) return 0;
        var diagonal = dir % 2 == 1;
        if (offset != 0 && diagonal)
        {
            offset = 2 * offset - 1;
            length++;
        }
        var mx0 = x0 + dx * (offset / (dir % 2 + 1));
        var my0 = y0 + dy * (offset / (dir % 2 + 1));
        var mx1 = x0 + dx * (offset / (dir % 2 + 1) + length - 1);
        var my1 = y0 + dy * (offset / (dir % 2 + 1) + length - 1);
        if (mx0 > mx1) (mx0, mx1) = (mx1, mx0);
        if (my0 > my1) (my0, my1) = (my1, my0);
        var side = (dir + 2) % 8;
        mx0 -= Math.Abs(range * World.PathSearchPort.DirX[side]);
        my0 -= Math.Abs(range * World.PathSearchPort.DirY[side]);
        mx1 += Math.Abs(range * World.PathSearchPort.DirX[side]);
        my1 += Math.Abs(range * World.PathSearchPort.DirY[side]);
        mx0 = Math.Max(mx0, 0);
        my0 = Math.Max(my0, 0);
        mx1 = Math.Min(mx1, map.Cells.Width - 1);
        my1 = Math.Min(my1, map.Cells.Height - 1);
        var list = new List<Unit>();
        if (mx0 > mx1 || my0 > my1) return 0; // the box is off the map: nothing in it
        // map_foreachindir: the blocks of the box, non-monsters then monsters (map.cpp:1510-1560), like map.Units cut to it
        foreach (var bl in map.ForArea(mx0, my0, mx1, my1))
        {
            var rx = (bl.X - x0) * dx;
            var ry = (bl.Y - y0) * dy;
            if (diagonal)
            {
                if (rx + ry < offset || rx + ry > 2 * (length + offset / 2 - 1)) continue;
                if (Math.Abs(rx - ry) > 2 * range) continue;
            }
            if (!Combat.PathSearchLong(map.Cells, x0, y0, bl.X, bl.Y)) continue;
            list.Add(bl);
        }
        var count = 0;
        foreach (var bl in list)
        {
            if (!CheckTarget(src, bl, flag)) continue; // skill_area_sub
            if (StatusChange.HasOptionHide(bl) && bl != src) continue; // OPTION_HIDE only: a cloaked unit is hit (status.cpp:2230-2231)
            if ((flag & SkillFlag.Splash) != 0) AreaTemp[2]++;
            count++;
            func?.Invoke(bl);
        }
        return count;
    }

    /// <summary>
    /// map_foreachinallarea(skill_area_sub, ...) over BL_CHAR, or BL_CHAR|BL_SKILL when skillUnits is set. hidden: keep
    /// hidden units (skill_area_sub itself does not skip them; skill_attack only checks with SD_ANIMATION, skill.cpp:2722-2730;
    /// RA_SENSITIVEKEEN relies on it). Without it only OPTION_HIDE is skipped: that check uses flag 2, where Cloaking,
    /// Chase Walk and Camouflage do not protect (status.cpp:2230-2254). Difference kept: rathena skips the hidden only in
    /// skill_attack's two cases and skill_unit_onplace, not in every area search (docs/4-status/42-coverage/423-server-skills-coverage.md).
    /// </summary>
    public static int ForEachInArea(MapInstance map, int x0, int y0, int x1, int y1, Unit src, int flag, Action<Unit>? func,
        bool skillUnits = false, bool hidden = false, (int SkillId, int Lv, long Tick)? preamble = null)
    {
        var count = 0;
        if (x0 > x1 || y0 > y1) return 0; // an empty box (map_foreachinallarea would swap the corners)
        // map_foreachinallarea collects the units first (bl_list), then runs the function on each. BL_CHAR|BL_SKILL: the skill
        // units (Ice Wall, traps) come in their blocks among the players, before the monsters (map.cpp:868-894)
        var list = map.UnitsInArea(x0, y0, x1, y1, skills: skillUnits);
        foreach (var bl in list)
        {
            if (!CheckTarget(src, bl, flag)) continue;
            // status_check_skilluse flag 2: hide_flag is OPTION_HIDE alone, so Cloaking does not protect (status.cpp:2230-2231)
            if (!hidden && StatusChange.HasOptionHide(bl) && bl != src) continue;
            // skill.cpp:3340-3345: with SD_PREAMBLE the first target gets a dummy clif_skill_damage
            if ((flag & SkillFlag.Preamble) != 0 && AreaTemp[2] == 0 && preamble is var (pid, plv, ptick))
                UnitSkill.Damage(map, src, bl, ptick, Combat.StatusOf(src).Amotion, 0, -30000 /* DMGVAL_IGNORE */, 1, pid, plv, DamageType.Single);
            if ((flag & (SkillFlag.Splash | SkillFlag.Preamble)) != 0) AreaTemp[2]++;
            count++;
            func?.Invoke(bl);
        }
        return count;
    }

    /// <summary>battle_calc_attack: the weapon, magic or misc roll of a skill.</summary>
    public static SkillDamage Calc(MapInstance map, BattleFlagType type, Unit src, Unit target, int skillId, int lv, int flag)
    {
        var data = map.Data!;
        var rnd = new MapBattleRandom(map.Random);
        SkillDamage d;
        switch (type)
        {
            case BattleFlagType.Magic:
                d = MagicAttack.Calc(Combat.Side(src), Combat.Side(target), data, rnd, skillId, lv, flag);
                break;
            case BattleFlagType.Misc:
                d = MiscAttack.Calc(Combat.Side(src), Combat.Side(target), data, rnd, skillId, lv, flag);
                break;
            default:
                var wd = WeaponAttack.Calc(Combat.Side(src), Combat.Side(target), data, rnd, skillId, lv, flag);
                wd = StalkerSkills.RejectSword(map, src, target, wd, map.Now); // SC_REJECTSWORD (battle.cpp:5176-5194)
                ThirdJobExtras.WeaponCalcCost(map, src, target); // SC_FUSION, SC_VIGOR (battle.cpp:5224-5237)
                d = new SkillDamage(wd.Damage1, wd.Damage2, wd.Type, wd.Level, wd.Div, wd.Amotion, wd.Dmotion, wd.Flag) { Blewcount = wd.Blewcount };
                break;
        }
        ItemVanish.AfterCalc(map, src, target, d.Damage1 + d.Damage2, d.Flag); // battle_vanish_damage (battle.cpp:6789-6794)
        return d;
    }

    private const int Opt1StoneWait = 6, Opt1Burning = 7;

    /// <summary>
    /// status_check_skilluse(skill_caster_check ? src : nullptr, target, skill_id, 2): the check skill_attack makes for a hit
    /// from a ground unit. The caster (when checked) must not be a dead non-player, held by an opt1 state (stun, freeze,
    /// stone, sleep...), Trick Dead, its own Gospel, Su Hide, Blade Stop, hiding (a player, unless the skill is
    /// AllowWhenHidden) or Chase Walk; Hermode blocks support skills. The target: Storm Gust, Frost Nova and Hyousyouraku
    /// pass over a frozen one, Lex Aeterna over a frozen or stoned one, Man Hole keeps out all but TargetManHole skills,
    /// and flag 2's hiding rules (Combat.HiddenFrom); a caster on a rental mount (SC_ALL_RIDING) hits nothing. Left out:
    /// the SC_VOLCANO / WZ_ICEWALL and SC_NOCHAT pairs (no unit skill reaches them).
    /// </summary>
    // Ported from rathena src/map/status.cpp:2040-2283 (commit 1c33058), GPL-3.0
    public static bool AreaUseAllowed(Unit src, Unit target, SkillData? s, bool casterCheck = true)
    {
        var skillId = s?.Id ?? 0;
        if (casterCheck)
        {
            if (src is not Player && src.IsDead) return false;
            var sc = src.Sc;
            if (!sc.Empty)
            {
                if (sc.Has(Status.Sc.AllRiding)) return false; // status.cpp:2093-2095
                if (skillId > 0 && sc.Opt1 != 0 && sc.Opt1 != Opt1StoneWait && sc.Opt1 != Opt1Burning
                    && skillId is not (RuneKnightSkills.RK_REFRESH or SummonerSkills.SU_GROOMING or SuraSkills.SR_GENTLETOUCH_CURE))
                    return false; // status.cpp:2106-2108: "casted stuff can't damage"
                if (sc.Has(Status.Sc.TrickDead) && skillId != SkillIds.NV_TRICKDEAD) return false;
                if (PaladinSkills.BlocksSkill(src, skillId)) return false; // SC_GOSPEL with val4 BCT_SELF
                if (sc.Has(SummonerSc.SuHide) && skillId != SummonerSkills.SU_HIDE) return false;
                if (!MonkSkills.BladeStopAllows(src, skillId)) return false;
                if (s is not null && skillId > 0 && !(src is Player ip && ip.SkillState.SkillItem == skillId)
                    && sc.Has(ClownSc.Hermode) && (s.Inf & 0x10) != 0) return false; // INF_SUPPORT_SKILL
            }
            var option = StatusChange.Option(src);
            if ((option & OptionHide) != 0 && src is Player && (s is null || !s.Inf2.Contains("AllowWhenHidden"))) return false;
            if ((option & OptionChasewalk) != 0 && skillId != StalkerSkills.ST_CHASEWALK) return false;
        }
        if (target == src) return true;
        var tsc = target.Sc;
        if (!tsc.Empty)
        {
            if (skillId is SkillIds.WZ_STORMGUST or SkillIds.WZ_FROSTNOVA or NinjaSkills.NJ_HYOUSYOURAKU or NpcAttackSkills.NPC_STORMGUST2
                && tsc.Has(Status.Sc.Freeze)) return false; // status.cpp:2221-2223
            if (skillId == SkillIds.PR_LEXAETERNA && (tsc.Has(Status.Sc.Freeze) || tsc.Has(Status.Sc.Stone))) return false;
            if (tsc.Has(ShadowChaserSc.Manhole) && !(s?.Inf2.Contains("TargetManHole") ?? false)) return false;
        }
        if (target is Player tp && Pvp.IsInvisible(tp)) return false;
        return !Combat.HiddenFrom(casterCheck ? src : null, target, s, 2);
    }

    /// <summary>skill_attack: roll the damage, show it with the skill's packet and apply it after the attack motion.</summary>
    // Ported from rathena src/map/skill.cpp:2700-3190 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The skill_attack packet cases that show the hit from another unit, under another skill id, at another level or with
    /// another damage type than the default (skill.cpp:3009-3105, RENEWAL: no NJ_HUUMA). False: the default packet.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:3009-3105 (commit 1c33058), GPL-3.0
    private static bool SpecialPacket(MapInstance map, Unit src, Unit dsrc, Unit bl, long tick, SkillDamage dmg, long damage,
        int skillId, int lv, int flag, DamageType dmgType, int dsrcId)
    {
        var amotion = dmg.Amotion;
        switch (skillId)
        {
            case SuraSkills.SR_EARTHSHAKER: // one hit at level -2 from the caster
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, 1, skillId, -2, DamageType.Single, 0);
                return true;
            case WarlockSkills.WL_SOULEXPANSION or WarlockSkills.WL_COMET or NpcAttackSkills.NPC_COMET or KagerouOboroSkills.KO_MUCHANAGE:
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, lv, DamageType.MultiHit, 0);
                return true;
            case WarlockSkills.WL_CHAINLIGHTNING_ATK:
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, 1, skillId, -2, DamageType.Single, 0);
                return true;
            case WarlockSkills.WL_TETRAVORTEX_FIRE:
                UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, WarlockSkills.WL_TETRAVORTEX_WIND, -1, DamageType.Splash, dsrcId);
                return true;
            case RoyalGuardSkills.LG_SHIELDPRESS:
                UnitSkill.Damage(map, dsrc, bl, tick, Combat.StatusOf(src).Amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, DamageType.Single, dsrcId);
                return true;
            case ElementalSkills.EL_FIRE_BOMB or ElementalSkills.EL_FIRE_BOMB_ATK or ElementalSkills.EL_FIRE_WAVE or ElementalSkills.EL_FIRE_WAVE_ATK
                or ElementalSkills.EL_FIRE_MANTLE or ElementalSkills.EL_CIRCLE_OF_FIRE or ElementalSkills.EL_FIRE_ARROW or ElementalSkills.EL_ICE_NEEDLE
                or ElementalSkills.EL_WATER_SCREW or ElementalSkills.EL_WATER_SCREW_ATK or ElementalSkills.EL_WIND_SLASH or ElementalSkills.EL_TIDAL_WEAPON
                or ElementalSkills.EL_ROCK_CRUSHER or ElementalSkills.EL_ROCK_CRUSHER_ATK or ElementalSkills.EL_HURRICANE or ElementalSkills.EL_HURRICANE_ATK
                or KagerouOboroSkills.KO_BAKURETSU or GeneticSkills.GN_HELLS_PLANT_ATK or SummonerSkills.SU_SV_ROOTTWIST_ATK:
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, DamageType.Splash, 0);
                return true;
            case GeneticSkills.GN_FIRE_EXPANSION_ACID:
                UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, SkillIds.CR_ACIDDEMONSTRATION, lv, DamageType.MultiHit, dsrcId);
                return true;
            case GeneticSkills.GN_SLINGITEM_RANGEMELEEATK:
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, GeneticSkills.GN_SLINGITEM, -2, DamageType.Single, 0);
                return true;
            case ElementalSkills.EL_STONE_RAIN:
                UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, (flag & 1) != 0 ? DamageType.MultiHit : DamageType.Splash, dsrcId);
                return true;
            case MinstrelSkills.WM_SEVERE_RAINSTORM_MELEE:
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, MinstrelSkills.WM_SEVERE_RAINSTORM, -2, DamageType.Splash, 0);
                return true;
            case SkillIds.WZ_SIGHTBLASTER: // never two packets
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, (flag & SkillFlag.Level) != 0 ? -1 : lv, DamageType.Splash, 0);
                return true;
            case RebellionSkills.RL_R_TRIP_PLUSATK or RebellionSkills.RL_S_STORM:
                UnitSkill.Damage(map, dsrc, bl, tick, Combat.StatusOf(src).Amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, DamageType.Splash, dsrcId);
                return true;
            case SummonerSkills.SU_LUNATICCARROTBEAT or SummonerSkills.SU_LUNATICCARROTBEAT2 or SoulReaperSkills.SP_CURSEEXPLOSION
                or SoulReaperSkills.SP_SPA or SoulReaperSkills.SP_SHA:
                if (dmg.Div < 2) dmgType = DamageType.Splash;
                if ((flag & SkillFlag.Animation) == 0) UnitSkill.NoDamage(map, dsrc, bl, skillId, lv);
                UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -2, dmgType, dsrcId);
                return true;
            case MinstrelSkills.WM_REVERBERATION:
                UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -2, dmgType, dsrcId);
                return true;
            case StarEmperorSkills.SJ_FALLINGSTAR_ATK or StarEmperorSkills.SJ_FALLINGSTAR_ATK2:
                UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -2, DamageType.MultiHit, 0);
                return true;
            case StarEmperorSkills.SJ_NOVAEXPLOSING:
                UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -2, DamageType.Single, dsrcId);
                return true;
            case MinstrelSkills.TR_SOUNDBLEND: // the caster reacts on the splash flag: amotion 10 then
                if ((flag & SkillFlag.Animation) != 0)
                    UnitSkill.Damage(map, dsrc, bl, tick, 10, dmg.Dmotion, damage, dmg.Div, skillId, -1, DamageType.Splash, dsrcId);
                else
                    UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, lv, dmgType, dsrcId);
                return true;
        }
        return false;
    }

    public static long Attack(MapInstance map, BattleFlagType attackType, Unit src, Unit dsrc, Unit bl, int skillId, int lv, long tick, int flag,
        int dsrcId = 0)
    {
        if (skillId > 0 && lv == 0) return 0;
        var data = map.Data!;
        if (bl is Mob tm && (tm.Mode & MobMode.SkillImmune) != 0) return 0;
        if (bl.Sc.Has(Status.Sc.TrickDead)) return 0;
        if (bl.IsDead || bl.Map != map) return 0;
        var sk = data.Skills.Get(skillId);
        // skill.cpp:2722-2725: a hit from a ground unit (src != dsrc) checks status_check_skilluse(caster, target, 2)
        if (dsrcId != 0 && !AreaUseAllowed(src, bl, sk, data.Battle.Get("skill_caster_check", 1) != 0)) return 0;

        var dmg = Calc(map, attackType, src, bl, skillId, lv, flag & 0xFFF);
        // battle_calc_attack_gvg_bg (weapon skills except NJ_ISSEN and GN_FIRE_EXPANSION_ACID, battle.cpp:5772-5779)
        if (dsrcId == 0 && attackType == BattleFlagType.Weapon && skillId is not (NinjaSkills.NJ_ISSEN or GeneticSkills.GN_FIRE_EXPANSION_ACID))
            StatusDamage.ItemReturn(map, dmg.Total, dmg.Flag, dmg.Amotion, src, bl, tick, skillId);
        if (dsrcId == 0) StatusDamage.Reflect(map, attackType, dmg.Total, dmg.Flag, dmg.Amotion, src, bl, skillId, tick); // battle_do_reflect (in the calc)
        if (dsrcId == 0 && attackType is BattleFlagType.Weapon or BattleFlagType.Misc && dmg.Total > 0
            && ThirdJobExtras.ReturnDamage(map, src, bl, dmg.Total, dmg.Flag, skillId, tick) is { } kept) dmg = dmg with { Damage1 = kept, Damage2 = 0 }; // SC_DEATHBOUND (battle.cpp:6850-6859)
        var reflected = false;
        // magic reflection (skill.cpp:2780-2860, Battle/MagicReflect.cs): Earthquake on several targets is not a target skill
        if (attackType == BattleFlagType.Magic && dmg.Total != 0
            && (skillId != MagicReflect.NPC_EARTHQUAKE || (data.Battle.Get("eq_single_target_reflectable", 1) != 0 && (flag & 0xFFF) == 1))
            && MagicReflect.Check(map, src, bl, dsrcId == 0 && src == dsrc) is var reflectType and > 0)
        {
            reflected = true;
            if (MagicReflect.SpiritBlocksKaite(map, src, bl, skillId, reflectType)) // Spirit of Wizard blocks Kaite's reflection (skill.cpp:2798-2810)
                dmg = dmg with { Damage1 = 0, Damage2 = 0, Level = DamageLevel.Miss };
            dmg = MagicReflect.Damage(map, bl, src, dmg, skillId, lv, reflectType);
            (src, bl) = (bl, src);
            dsrc = src;
            dsrcId = 0;
            flag |= 2 | 4; // no Double Cast trigger, no knockback
        }
        if (attackType == BattleFlagType.Magic) dmg = SageSkills.MagicRodAbsorb(map, src, dsrc, bl, dmg, skillId, lv); // skill.cpp:2863-2874
        if (attackType == BattleFlagType.Magic && dmg.Total != 0 && GuillotineCrossSkills.DodgesMagic(map, bl)) // SC_HALLUCINATIONWALK (skill.cpp:2875-2878)
            dmg = dmg with { Damage1 = 0, Damage2 = 0, Level = DamageLevel.Miss };
        if (attackType == BattleFlagType.Magic) Units.MobSkills.MaxPain(map, bl, src, dmg.Total, true, flag, tick); // SC_MAXPAIN (skill.cpp:2883-2889)
        if (MercenarySkills.ChangeUndeadHit(map, bl, skillId)) dmg = dmg with { Damage1 = 1, Damage2 = 0 }; // skill.cpp:2889-2892
        if (attackType == BattleFlagType.Magic && dmg.Total != 0 && NinjaGunHooks.MagicHitTaken(map, src, bl, dmg.Total, dmg.Div, tick) is var gensou
            && gensou != dmg.Total) dmg = dmg with { Damage1 = gensou, Damage2 = 0 }; // SC_GENSOU (skill.cpp:2896-2903)
        dmg = NpcAttackSkills.BeforePacket(src, skillId, dmg); // NPC_SELFDESTRUCTION: no delay (skill.cpp:2990-2994)
        var amotion = dmg.Amotion;
        var damage = dmg.Total;

        HomunSSkills.AfterAttackCalc(map, src, skillId); // MH_BLAZING_AND_FURIOUS spends every sphere (skill.cpp:2973-2978)
        Combo.Run(map, src, dsrc, bl, skillId, lv, tick); // combo handling (skill.cpp:2982)

        var dmgType = skillId == 0 || sk is null ? DamageType.Splash : (DamageType)sk.Hit;
        // default packet (skill.cpp:3075-3092)
        if ((flag & SkillFlag.Animation) != 0 && dmg.Div < 2) dmgType = DamageType.Splash;
        if (skillId is SkillIds.CR_GRANDCROSS or SkillIds.NPC_GRANDDARKNESS && src == bl) dmgType = DamageType.Endure; // skill.cpp:2920-2928
        if (skillId is SkillIds.KN_AUTOCOUNTER or SkillIds.TF_DOUBLE or GunslingerSkills.GS_CHAINACTION) // shown as a normal attack (skill.cpp:2988-3000)
            Combat.ClifDamage(map, src, bl, tick, amotion, dmg.Dmotion, dmg.Damage1, dmg.Div, dmg.Type, dmg.Damage2, false);
        else if (NpcAttackSkills.SendDamage(map, src, bl, tick, dmg, damage, skillId, lv)) { } // NPC_ packets (skill.cpp:2990-3054)
        else if (skillId == PaladinSkills.PA_GOSPEL) // Should look like Holy Cross [Skotlex] (skill.cpp:2986-2988)
            UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, SkillIds.CR_HOLYCROSS, -1, DamageType.Splash, 0);
        else if (skillId == SkillIds.AS_SPLASHER) // the surrounding targets -1, the central target -2 (skill.cpp:3003-3008)
            UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, (flag & SkillFlag.Animation) != 0 ? -1 : -2, DamageType.Splash, dsrcId);
        else if (skillId is SkillIds.HT_CLAYMORETRAP or SkillIds.HT_BLASTMINE or SkillIds.HT_FLASHER or SkillIds.HT_FREEZINGTRAP
                 or RangerSkills.RA_CLUSTERBOMB or RangerSkills.RA_FIRINGTRAP or RangerSkills.RA_ICEBOUNDTRAP)
        {
            // skill.cpp:3067-3079 (rathena 1c33058, GPL-3.0): the trap damage is shown from the caster as a splash; a
            // hit from the trap itself (dsrc != src) stops there, otherwise it falls through to the HT_LANDMINE packet.
            // Live (batch 19): rathena showed Claymore Trap's hit from the Hunter (DMG_SPLASH), ro_server from the trap.
            UnitSkill.Damage(map, src, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, (flag & SkillFlag.Level) != 0 ? -1 : lv, DamageType.Splash, 0);
            if (dsrcId == 0)
                UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, dmgType, dsrcId);
        }
        else if (skillId == SkillIds.HT_LANDMINE) // from the trap at level -1 (skill.cpp:3078-3080)
            UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, dmgType, dsrcId);
        else if (SpecialPacket(map, src, dsrc, bl, tick, dmg, damage, skillId, lv, flag, dmgType, dsrcId)) { } // skill.cpp:3009-3105
        else
        {
            var shownLv = (flag & SkillFlag.Level) != 0 ? -1 : lv;
            switch (skillId) // the fourth-job packets (skill.cpp:3108-3118)
            {
                case DragonKnightSkills.DK_HACKANDSLASHER_ATK: shownLv = -1; break;
                case ArchMageSkills.AG_STORM_CANNON or ArchMageSkills.AG_CRIMSON_ARROW: shownLv = lv; dmgType = DamageType.Splash; break;
                case TroubadourSkills.TR_ROSEBLOSSOM_ATK or AbyssChaserSkills.ABC_FROM_THE_ABYSS_ATK: shownLv = -1; dmgType = DamageType.Splash; break;
            }
            UnitSkill.Damage(map, dsrc, bl, tick, amotion, dmg.Dmotion, damage, dmg.Div, skillId, shownLv, dmgType, dsrcId);
        }

        RogueSkills.DoCopy(map, src, bl, skillId, lv, damage); // Plagiarism (skill.cpp:3145-3148)
        RogueSkills.AfterAttack(map, src, bl, skillId, lv, damage, tick, flag); // RG_INTIMIDATE (skill.cpp:3248-3253)
        NpcAttackSkills.AfterAttack(map, src, bl, skillId, lv, damage, tick, flag); // NPC_FATALMENACE (skill.cpp:3254-3259)
        if (src is Player drainSd && src != bl && damage > 0 && ((dmg.Flag & (int)BattleFlagType.Weapon) != 0
            || ((dmg.Flag & (int)BattleFlagType.Misc) != 0 && skillId is RangerSkills.RA_CLUSTERBOMB or RangerSkills.RA_FIRINGTRAP or RangerSkills.RA_ICEBOUNDTRAP)))
            ItemDrain.Apply(map, drainSd, bl, dmg.Damage1, dmg.Damage2); // battle_drain (skill.cpp:3261-3269)
        WindhawkSkills.WindSignAp(map, src, bl, dmg.Flag); // SC_WINDSIGN gives AP (skill.cpp:3271-3272)
        GuillotineCrossSkills.AfterAttack(map, src, bl, skillId, lv, damage); // GC_VENOMPRESSURE (skill.cpp:3276-3284)
        if (damage > 0 && src is Player usd) ItemAutoEffects.OnSkillUsage(map, usd, bl, skillId, tick); // bAutoSpellOnSkill (skill.cpp:3286-3287)
        ProfessorSkills.DoubleCast(map, src, bl, skillId, lv, dmg.Amotion, tick, flag); // SC_DOUBLECAST (skill.cpp:3291-3298)
        ThirdJobExtras.AfterSkillAttack(map, src, bl, skillId, damage); // SC_CHARGINGPIERCE_COUNT (skill.cpp:2950-2965)

        // Skills with can't-walk delay also stop normal attacking for that long
        var walkDelay = sk?.GetWalkDelay(lv) ?? 0; // skill 0: the bSplashRange splash of a normal attack
        if (dmg.Level >= DamageLevel.Miss && walkDelay > 0 && src.AttackableTime < tick + walkDelay)
            src.AttackableTime = tick + walkDelay;

        var shadowFlag = ThirdJobExtras.ShadowForm(map, bl, damage, dmg.Div); // skill_check_shadowform (skill.cpp:3158)
        if (amotion == 0)
        {
            // deal damage before knockback to allow stuff like firewall + storm gust combo; a devoted target's
            // Crusader takes it below (skill.cpp:3163-3166)
            if ((reflected || !bl.Sc.Has(Devotion.Sc)) && !bl.Sc.Has(ElementalSc.WaterScreenOption) && !shadowFlag) Combat.BattleDamage(map, src, bl, damage, dmg.Div, dmg.Level, tick, attackType: dmg.Flag, skillId: skillId);
            if (!bl.IsDead) AdditionalEffect(map, src, bl, skillId, lv, dmg.Flag, dmg.Level, tick);
            if (damage > 0) CounterAdditionalEffect(map, src, bl, skillId, lv, dmg.Flag, tick); // skill.cpp:3171-3172
        }
        // Blow! (skill.cpp:2908-2917, 3176-3177): only pushback when it hit for at least one per hit
        var blewcount = skillId > 0 ? dmg.Blewcount : 0;
        if (skillId == ShadowChaserSkills.SC_TRIANGLESHOT) { if (map.Random.Next(100) > 1 + lv) blewcount = 0; } // skill.cpp:2909-2911
        else if (damage < dmg.Div && skillId != ChampionSkills.CH_PALMSTRIKE) blewcount = 0; // Palm Strike always pushes (skill.cpp:2914)
        if ((flag & 4) == 0)
            Knockback.AttackBlow(map, dsrc, bl, blewcount, skillId, tick, dsrcId != 0 ? SkillUnits.FindCell(map, dsrcId) : null);
        // delayed damage must be dealt after the knockback (it needs to know actual position of target)
        if (amotion != 0)
        {
            if (shadowFlag) // skill.cpp:3182-3186
            {
                if (!bl.IsDead) AdditionalEffect(map, src, bl, skillId, lv, dmg.Flag, dmg.Level, tick);
                if (dmg.Flag > (int)DamageLevel.Block) CounterAdditionalEffect(map, src, bl, skillId, lv, dmg.Flag, tick); // compares dmg.flag, as rathena does
            }
            else DelayDamage(map, tick, amotion, src, bl, skillId, lv, damage, dmg.Level, dmg.Div, dmg.Flag);
        }
        // Devotion (skill.cpp:3190-3230): the Crusader takes it, or the link breaks and the target is hit now
        // a reflected hit stays on the caster (devotion_rdamage 0)
        if (!reflected && bl.Sc.Has(Devotion.Sc) && !Devotion.Redirect(map, src, bl, damage, 0, 0, weapon: false) && amotion == 0)
            Combat.StatusDamage(map, src, bl, damage, dmg.Dmotion);
        ElementalSkills.AfterSkillHit(map, src, bl, damage, dmg.Div, skillId, tick); // the Water Screen spirit takes it (skill.cpp:3232-3245)
        return damage;
    }

    /// <summary>battle_delay_damage with skill_additional_effect run when the hit lands.</summary>
    // Ported from rathena src/map/battle.cpp:384-490 (commit 1c33058), GPL-3.0
    private static void DelayDamage(MapInstance map, long tick, int amotion, Unit src, Unit target, int skillId, int lv,
        long damage, DamageLevel dmgLv, int div, int flag)
    {
        Devotion.Absorb(map, target, skillId, ref damage, ref dmgLv); // battle.cpp:433-452
        var bc = map.Data!.Battle;
        if (bc.Get("delay_battle_damage", 1) == 0) amotion = 1;
        else if (src is not Player && amotion > 1000) amotion = 1000;
        if (amotion <= 1)
        {
            Combat.BattleDamage(map, src, target, damage, div, dmgLv, tick, attackType: flag, skillId: skillId);
            if (!target.IsDead) AdditionalEffect(map, src, target, skillId, lv, flag, dmgLv, tick);
            if (dmgLv > DamageLevel.Block) CounterAdditionalEffect(map, src, target, skillId, lv, flag, tick); // battle.cpp:341-342
            return;
        }
        var distance = Combat.Distance(src, target) + (bc.Get("snap_dodge", 0) != 0 ? 10 : 14);
        map.Actor.AddTimer(tick + amotion, now =>
        {
            if (target.Map != map || target.IsDead) return;
            if (src.Map != map || !Combat.CheckDistance(src, target, distance)) return;
            Combat.BattleDamage(map, src, target, damage, div, dmgLv, now, attackType: flag, skillId: skillId);
            if (!target.IsDead) AdditionalEffect(map, src, target, skillId, lv, flag, dmgLv, now);
            if (dmgLv > DamageLevel.Block) CounterAdditionalEffect(map, src, target, skillId, lv, flag, now); // battle.cpp:341-342
        });
    }

    /// <summary>skill_additional_effect: the skill's status chances after a hit.</summary>
    // Ported from rathena src/map/skill.cpp:1050-1345 (commit 1c33058), GPL-3.0
    public static void AdditionalEffect(MapInstance map, Unit src, Unit bl, int skillId, int lv, int attackType, DamageLevel dmgLv, long tick)
    {
        if (skillId > 0 && lv == 0) return;
        if (dmgLv < DamageLevel.Block) return; // don't apply the effect on a miss
        // item status effects apply even when the damage was blocked (skill.cpp:1261-1321)
        if (src is Player asd && bl is not SkillUnitBl) ItemAutoEffects.OnAttack(map, asd, bl, skillId, attackType);
        if (src is Player esd && bl is not SkillUnitBl) ShadowCrossSkills.EnchantingShadowOnHit(map, esd, bl, skillId); // skill.cpp:1300-1308
        if (dmgLv < DamageLevel.Def) return; // no damage
        if (bl is SkillUnitBl) return; // status_get_sc is null for BL_SKILL: no status can start
        if (skillId == 0 && (attackType & 0x100) == 0 && src is Player sd) // normal attacks, not splash (BF_SKILL)
        {
            WindhawkSkills.NormalAttackTriggers(map, sd, bl, tick); // Blitz Beat, Warg Strike, Hawk Rush (skill.cpp:1350-1379)
            TaekwonSkills.StanceTrigger(map, sd); // the Taekwon stances open their kick (skill.cpp:1225-1255)
            // Gank (skill.cpp:1380-1388): RG_SNATCHER steals with TF_STEAL's level on a monster hit without a bow
            if (bl is Mob && sd.Status.Weapon != 11 /* W_BOW */ && SkillTree.Check(sd, SkillIds.RG_SNATCHER) is var gank and > 0
                && gank * 15 + 55 + SkillTree.Check(sd, SkillIds.TF_STEAL) * 10 > map.Random.Next(1000))
            {
                if (ThiefSkills.StealItem(map, sd, bl, SkillTree.Check(sd, SkillIds.TF_STEAL))) UnitSkill.NoDamage(map, src, bl, SkillIds.TF_STEAL, gank);
                else UnitSkill.Fail(sd, SkillIds.RG_SNATCHER);
            }
            AssassinCrossSkills.EdpPoison(map, src, bl); // SC_EDP deadly poison chance (skill.cpp:1397-1400)
            // Lux Anima autocasts Storm Blast (skill.cpp:1401-1402)
            if (sd.Sc.Get(RuneKnightSc.LuxAnima) is { } lux && map.Random.Next(100) < lux.Val2)
                UnitSkill.CastEndNoDamageId(map, src, bl, RuneKnightSkills.RK_STORMBLAST, 1, tick, 0);
        }
        SkillImpls.Get(skillId)?.ApplyAdditionalEffects(map, src, bl, lv, tick, attackType, dmgLv);
        WhitesmithSkills.BreakOnHit(map, src, bl, skillId, attackType); // Breaking Equipment, SC_MELTDOWN (skill.cpp:1413-1456)
        if (src is Player raceSd) ItemAutoEffects.RaceStatuses(map, raceSd, bl, skillId); // bSetDefRace ... (skill.cpp:1455-1465)
        if (src is Player autoSd) ItemAutoEffects.AutoSpellOnAttack(map, autoSd, bl, attackType, tick); // bAutoSpell (skill.cpp:1491-1575)
        if (src is Player ccSd) MobSkills.Polymorph(map, ccSd, bl, attackType); // bClassChange (skill.cpp:1578-1585)
    }

    /// <summary>
    /// skill_counter_additional_effect, the parts ported: the impl's applyCounterAdditionalEffects, Soul Drain and the item
    /// effects (bAddEffWhenHit, the kill gains, bAutoSpellWhenHit). The impl hook may change the attack type for what follows;
    /// bAddEffWhenHit still sees the type before it, as in rathena where it runs first.
    /// Older impls with their own counter effects still run them in their skill code.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:1693-1860 (commit 1c33058), GPL-3.0
    public static void CounterAdditionalEffect(MapInstance map, Unit src, Unit bl, int skillId, int lv, int attackType, long tick)
    {
        if (skillId > 0 && lv == 0) return; // don't forget auto attacks! - celest
        var atkedType = attackType; // bAddEffWhenHit (skill.cpp:1704-1735) runs before the impl hook
        if (skillId > 0) SkillImpls.Get(skillId)?.ApplyCounterAdditionalEffects(map, src, bl, lv, tick, ref attackType); // skill.cpp:1738-1740
        TaekwonSkills.TryMiracle(map, src); // skill.cpp:1742-1748
        HighWizardSkills.SoulDrain(map, src, bl, skillId, attackType); // skill.cpp:1749-1757
        SummonerSkills.SpearCounter(map, src, bl, skillId, attackType, tick); // SC_DORAM_SVSP (skill.cpp:1788-1793)
        ItemAutoEffects.Counter(map, src, bl, skillId, attackType, tick, atkedType);
    }
}
