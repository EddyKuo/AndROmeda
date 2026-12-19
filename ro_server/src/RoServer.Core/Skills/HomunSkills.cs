// A homunculus using its skills: the master's request, the checks of a homunculus caster and the four basic skills.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - clif.cpp: clif_parse_skill_toid 12876-12890 (passive / ground skill, SKILL_CHK_HOMUN), clif_parse_UseSkillToPosSub
//    13005-13016, clif_parse_UseSkillToId_homun 12761-12787, clif_parse_UseSkillToPos_homun 12789-12820
//  - skill.cpp: skill_isNotOk_hom 990-1101 (cooldown, HFLI_SBR44, HVAN_EXPLOSION, then the master's skill_isNotOk),
//    skill_check_condition_mercenary 3552-3655 (BL_HOM: HP/SP from the homunculus, items from the master),
//    skill_consume_hpspap 3531-3543, skill_castend_id 5063 and 5088-5095 / skill_castend_pos 5327 (the hooks in
//    UnitSkill.CastEndId / CastEndPos)
//  - unit.cpp: unit_skilluse_id2 2174-2187 (HLIF_HEAL, HLIF_AVOID, HAMI_DEFENCE, HAMI_CASTLE aim at the master)
//  - battle.cpp: battle_gettargeted 78-127; unit.cpp: unit_changetarget_sub 3557-3568
//  - skills/homunculus/homunculus_healingtouch.cpp, homunculus_castling.cpp, homunculus_moonlight.cpp,
//    homunculus_caprice.cpp
// The MH_* checks of skill_isNotOk_hom and the spirit spheres are in HomunSSkills.cs.
// Left out: ST_MOVE_ENABLE of skill_check_condition_mercenary (only checked with type 0, which nothing calls for a homunculus),
// the HLIF_BRAIN heal bonus inside
// skill_calc_heal (MagicAttack.Heal has no homunculus branch for it), the MH_* skills besides the four ground units
// (HLIF_AVOID .. HVAN_EXPLOSION are in HomunBasicSkills.cs, the other MH_* skills in HomunSSkills.cs), the homunculus AI using skills by itself, and mercenary casters.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Units.HomunSkillTree;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

public static class HomunSkills
{
    private const byte EtThink = 9; // emotion_type ET_THINK (clif.hpp:273)
    private const SkillFail RelationGrade = (SkillFail)80; // USESKILL_FAIL_RELATIONGRADE (clif.hpp:488)
    private const int MaxEnemySearchCount = 30; // battle.cpp:44

    public static void Register(Action<SkillImpl> add)
    {
        add(new HealingTouch());
        add(new Castling());
        add(new Moonlight());
        add(new Caprice());
        add(new GroundUnit(MH_POISON_MIST, clear: true)); // homunculus S ground units (the end of this file)
        add(new GroundUnit(MH_LAVA_SLIDE, clear: true));
        add(new GroundUnit(MH_BLAST_FORGE, clear: true));
        add(new GroundUnit(MH_VOLCANIC_ASH, clear: false));
    }

    // ---- the master's requests ----

    /// <summary>CZ_USE_SKILL2 with a homunculus skill id (clif_parse_skill_toid -> clif_parse_UseSkillToId_homun).</summary>
    // Ported from rathena src/map/clif.cpp:12876-12890 and 12761-12787 (commit 1c33058), GPL-3.0
    public static bool RequestId(MapInstance map, Player sd, int skillId, int lv, int targetId)
    {
        if (map.Data?.Skills.Get(skillId) is not { } s) return false;
        if ((s.Inf & 0x02) != 0 || s.Inf == 0) return false; // using a ground / passive skill on a target
        if (lv < 1) lv = 1;
        if (sd.Homun is not { } hd || !CanAct(map, hd)) return false;
        if (IsNotOk(map, hd, sd, skillId, lv)) { Emotion(map, hd); return false; }
        if (hd.Id != targetId && (s.Inf & 0x04) != 0) targetId = hd.Id; // INF_SELF_SKILL
        if (!Ready(map, hd, sd, skillId)) return false;
        lv = Math.Min(lv, Check(hd, skillId));
        if (lv <= 0) return false;
        // unit_skilluse_id2: the homunculus auto-target skills aim at the master (unit.cpp:2174-2187)
        if (skillId is HLIF_HEAL or HLIF_AVOID or HAMI_DEFENCE or HAMI_CASTLE)
        {
            if (sd.Map != map) return false;
            targetId = sd.Id;
        }
        return UnitSkill.UseId(map, hd, targetId, skillId, lv);
    }

    /// <summary>CZ_USE_SKILL_TOGROUND2 with a homunculus skill id (clif_parse_UseSkillToPos_homun).</summary>
    // Ported from rathena src/map/clif.cpp:13005-13016 and 12789-12820 (commit 1c33058), GPL-3.0
    public static bool RequestPos(MapInstance map, Player sd, int skillId, int lv, int x, int y)
    {
        if (map.Data?.Skills.Get(skillId) is not { } s) return false;
        if ((s.Inf & 0x02) == 0) return false; // using a target skill on the ground
        if (sd.Homun is not { } hd || !CanAct(map, hd)) return false;
        if (IsNotOk(map, hd, sd, skillId, lv)) { Emotion(map, hd); return false; }
        if (!Ready(map, hd, sd, skillId)) return false;
        lv = Math.Min(lv, Check(hd, skillId));
        if (lv <= 0) return false;
        return UnitSkill.UsePos(map, hd, x, y, skillId, lv);
    }

    /// <summary>hom_is_active and on this map (unit_skilluse_id2 / pos2 refuse a unit that is not on a map).</summary>
    private static bool CanAct(MapInstance map, Homunculus hd) => hd.IsActive && hd.Map == map;

    /// <summary>The skilltimer / canact_tick part of clif_parse_UseSkillToId_homun.</summary>
    private static bool Ready(MapInstance map, Homunculus hd, Player sd, int skillId)
    {
        if (hd.Cast.Casting)
            return skillId is SkillIds.SA_CASTCANCEL or SorcererSkills.SO_SPELLFIST;
        if (map.Now < hd.CanActTick)
        {
            Emotion(map, hd);
            UnitSkill.Fail(sd, skillId, SkillFail.SkillInterval);
            return false;
        }
        return true;
    }

    /// <summary>skill_isNotOk_hom: true when the skill cannot be used.</summary>
    // Ported from rathena src/map/skill.cpp:990-1101 (commit 1c33058), GPL-3.0
    public static bool IsNotOk(MapInstance map, Homunculus hd, Player sd, int skillId, int lv)
    {
        if (Blocked(hd, skillId, map.Now))
        {
            UnitSkill.Fail(sd, skillId, SkillFail.SkillInterval);
            return true;
        }
        switch (skillId)
        {
            case HFLI_SBR44: // hom_get_intimacy_grade <= HOMGRADE_HATE_WITH_PASSION (below 400)
                if (hd.Intimacy < 400) { UnitSkill.Fail(sd, skillId, RelationGrade); return true; }
                break;
            case HVAN_EXPLOSION:
                if (hd.Intimacy < (map.Data?.Battle.Get("hvan_explosion_intimate", 45000) ?? 45000))
                {
                    UnitSkill.Fail(sd, skillId, RelationGrade);
                    return true;
                }
                break;
            default:
                if (HomunSSkills.IsNotOk(map, hd, sd, skillId)) return true; // the MH_* cases (skill.cpp:1022-1086)
                break;
        }
        // the spirit spheres (skill.cpp:1088-1097)
        if (map.Data?.Skills.Get(skillId) is { } sk && sk.Require.SpiritBall[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1] is var spiritball and > 0)
        {
            if (hd.SpiritBall < spiritball)
            {
                UnitSkill.Fail(sd, skillId, SkillFail.Spirits, spiritball);
                return true;
            }
            // Blazing And Furious removes all spirit balls after calculating the amount of hits
            if (skillId != HomunSSkills.MH_BLAZING_AND_FURIOUS) HomunSSkills.DelSpiritBall(map, hd, spiritball, 1);
        }
        return UnitSkill.IsNotOk(map, sd, skillId); // use the master's criteria
    }

    private static void Emotion(MapInstance map, Homunculus hd) =>
        map.SendArea(hd.X, hd.Y, new ZcEmotion { Gid = hd.Id, Type = EtThink });

    // ---- cast end ----

    /// <summary>
    /// skill_castend_id / skill_castend_pos for a homunculus caster: skill_check_condition_mercenary(type 1) and, for
    /// skill_castend_id, skill_blockhomun_start with the skill's cooldown (RENEWAL). True for any other caster.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:5063, 5088-5095 and 5327 (commit 1c33058), GPL-3.0
    public static bool CastEnd(MapInstance map, Unit src, SkillData s, int lv, long tick, bool block)
    {
        if (src is not Homunculus hd) return true;
        if (!CheckCondition(map, hd, s, lv)) return false;
        if (block) BlockStart(hd, s.Id, UnitSkill.Cooldown(s, Math.Max(1, lv)), tick);
        return true;
    }

    /// <summary>skill_check_condition_mercenary with type 1 for BL_HOM: HP / SP, the master's items, then consume.</summary>
    // Ported from rathena src/map/skill.cpp:3552-3655 (commit 1c33058), GPL-3.0
    public static bool CheckCondition(MapInstance map, Homunculus hd, SkillData s, int lv)
    {
        var sd = hd.Owner;
        var data = map.Data!;
        lv = Math.Clamp(lv, 1, SkillData.MaxSkillLevel);
        var q = s.Require;
        int hp = q.Hp[lv - 1], sp = q.Sp[lv - 1], hpRate = q.HpRate[lv - 1], spRate = q.SpRate[lv - 1];
        var mhp = q.MaxHpTrigger[lv - 1];
        if (mhp > 0) hp += hd.MaxHp * mhp / 100;
        hp += hpRate > 0 ? hd.Hp * hpRate / 100 : hd.MaxHp * -hpRate / 100;
        sp += spRate > 0 ? hd.Sp * spRate / 100 : hd.MaxSp * -spRate / 100;
        if (hp > 0 && hd.Hp <= hp)
        {
            UnitSkill.Fail(sd, s.Id, SkillFail.HpInsufficient);
            return false;
        }
        if (sp > 0 && hd.Sp <= sp)
        {
            UnitSkill.Fail(sd, s.Id, SkillFail.SpInsufficient);
            return false;
        }
        // check item existences (pc_search_inventory: the first stack of that item)
        var take = new List<(int Index, int Amount)>();
        for (var i = 0; i < q.ItemId.Length; i++)
        {
            if (q.ItemId[i] == 0) continue;
            var it = sd.Inventory.FirstOrDefault(x => x.NameId == q.ItemId[i] && x.Amount > 0);
            if (it is null || it.Amount < q.Amount[i])
            {
                UnitSkill.Fail(sd, s.Id);
                return false;
            }
            take.Add((it.Index, q.Amount[i]));
        }
        foreach (var (index, amount) in take) InventoryOps.Delete(sd, data, index, amount, reason: 1); // LOG_TYPE_CONSUME
        // skill_consume_hpspap -> status_zap
        if (hp > 0) hd.Hp = Math.Max(0, hd.Hp - hp);
        if (sp > 0) hd.Sp = Math.Max(0, hd.Sp - sp);
        if (hp > 0 || sp > 0) HomunculusPort.Heal(hd, hp > 0, sp > 0);
        return true;
    }

    // ---- battle_gettargeted / unit_changetarget_sub ----

    /// <summary>battle_gettargeted: one random unit (BL_CHAR) in AREA_SIZE whose target or skill target is this unit.</summary>
    // Ported from rathena src/map/battle.cpp:78-127 (commit 1c33058), GPL-3.0
    public static Unit? GetTargeted(MapInstance map, Unit target)
    {
        var list = new List<Unit>();
        foreach (var u in map.ForRange(target.X, target.Y, MapInstance.AreaSize))
        {
            if (list.Count >= MaxEnemySearchCount) break;
            if (u.Id == target.Id || u is not (Player or Mob or Companion)) continue;
            if (!Combat.CheckDistance(u, target, MapInstance.AreaSize)) continue;
            if (u.Target == target.Id || u.Cast.TargetId == target.Id) list.Add(u);
        }
        return list.Count == 0 ? null : list[map.Random.Next(list.Count)];
    }

    /// <summary>unit_changetarget_sub.</summary>
    // Ported from rathena src/map/unit.cpp:3557-3568 (commit 1c33058), GPL-3.0
    public static void ChangeTargetSub(MapInstance map, Unit u, Unit target)
    {
        if (target.IsDead) return;
        if (u is Mob md) md.TargetId = target.Id;
        if (u.TargetTo > 0) u.TargetTo = target.Id;
        if (u.Cast.TargetId > 0) u.Cast.TargetId = target.Id;
        Combat.SetTarget(map, u, target.Id);
    }

    /// <summary>
    /// map_foreachinallrange(unit_changetarget, src, AREA_SIZE, types, src, target): every unit around src that targets or
    /// chases src turns to target (unit.cpp:3532-3550). The search includes hidden units. Skips target itself (推論 in
    /// docs/4-status/42-coverage/423-server-skills-coverage.md: rathena would make it target itself, which its AI then drops).
    /// </summary>
    // Ported from rathena src/map/unit.cpp:3532-3550 (commit 1c33058), GPL-3.0
    public static void ChangeTargetAround(MapInstance map, Unit src, Unit target, bool monstersOnly)
    {
        foreach (var u in map.UnitsInRange(src.X, src.Y, MapInstance.AreaSize))
        {
            if (u == target || !MapInstance.InArea(u.X, u.Y, src.X, src.Y)) continue;
            if (monstersOnly ? u is not Mob : u is not (Player or Mob or Companion)) continue;
            if (u.Target == target.Id) continue;
            if (u.Target <= 0 && u.TargetTo <= 0) continue;
            if (u.Target != src.Id && u.TargetTo != src.Id) continue;
            ChangeTargetSub(map, u, target);
        }
    }

    // ---- the skills ----

    /// <summary>HLIF_HEAL: heals the master (the target unit_skilluse_id2 chose) like Heal.</summary>
    // Ported from rathena src/map/skills/homunculus/homunculus_healingtouch.cpp (commit 1c33058), GPL-3.0
    public sealed class HealingTouch() : SkillImpl(HLIF_HEAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var heal = MagicAttack.Heal(Combat.Side(src), Combat.Side(target), map.Data!, new MapBattleRandom(map.Random), SkillId, lv, heal: true);
            var dst = AcolyteSkills.HealTarget(map, src, target, ref heal); // isimmune, Emperium, Kaite bounce, Berserk (homunculus_healingtouch.cpp:21-40)
            Status.StatusChange.End(map, dst, SummonerSc.BiteScar); // homunculus_healingtouch.cpp:42
            UnitSkill.NoDamage(map, src, dst, SkillId, heal);
            SkillHelpers.Heal(map, dst, heal, 0);
            // heal_exp goes to a player caster only
        }
    }

    /// <summary>HAMI_CASTLE: 20 % per level, the homunculus and its master swap cells; one monster after the master switches.</summary>
    // Ported from rathena src/map/skills/homunculus/homunculus_castling.cpp (commit 1c33058), GPL-3.0
    public sealed class Castling() : SkillImpl(HAMI_CASTLE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src != target && map.Random.Next(100) < 20 * lv)
            {
                // get one of the monsters targeting the player and set the homunculus as its new target
                if (GetTargeted(map, target) is Mob tbl) ChangeTargetSub(map, tbl, src);
                int x = src.X, y = src.Y;
                if (Knockback.MovePos(map, src, target.X, target.Y, false, false))
                {
                    Knockback.Blown(map, src);
                    if (Knockback.MovePos(map, target, x, y, false, false)) Knockback.Blown(map, target);
                    UnitSkill.NoDamage(map, src, src, SkillId, lv); // the animation on the homunculus only
                }
            }
            else if (src is Homunculus hd) UnitSkill.Fail(hd.Owner, SkillId);
            else if (target is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>HFLI_MOON: a weapon multi-hit, 10 + 110 % per level more.</summary>
    // Ported from rathena src/map/skills/homunculus/homunculus_moonlight.cpp (commit 1c33058), GPL-3.0
    public sealed class Moonlight() : WeaponSkillImpl(HFLI_MOON)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 10 + 110 * lv;
    }

    /// <summary>HVAN_CAPRICE: a random Cold Bolt, Fire Bolt, Lightning Bolt or Earth Spike of the same level.</summary>
    // Ported from rathena src/map/skills/homunculus/homunculus_caprice.cpp (commit 1c33058), GPL-3.0
    public sealed class Caprice() : SkillImpl(HVAN_CAPRICE)
    {
        private static readonly int[] SubSkills = [SkillIds.MG_COLDBOLT, SkillIds.MG_FIREBOLT, SkillIds.MG_LIGHTNINGBOLT, SkillIds.WZ_EARTHSPIKE];

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sub = SubSkills[map.Random.Next(SubSkills.Length)];
            if (map.Data!.Skills.Get(sub) is not { } s) return;
            SkillAttack.Attack(map, SkillAttack.TypeOf(s), src, src, target, sub, lv, tick, flag);
        }
    }

    // ---- Homunculus S ground units. Ported from rathena (commit 1c33058), GPL-3.0:
    //  skills/homunculus/homunculus_poisonmist.cpp, homunculus_lavaslide.cpp, homunculus_blastforge.cpp,
    //  homunculus_volcanicash.cpp (castendPos2: skill_unitsetting; the ratios); skill.cpp skill_unitsetting 6121-6128
    //  (skill_clear_group(src, 1) for Poison Mist / Lava Slide / Blast Forge; Volcanic Ash targets enemies off PvP maps),
    //  skill_clear_group 11005-11025 (flag 1), skill_unit_onplace 6645-6648 (UNT_VOLCANIC_ASH: SC_ASH),
    //  skill_unit_onplace_timer 6795 (UNT_LAVA_SLIDE: skill_attack) and 7508-7511 (UNT_POISON_MIST: attack, then
    //  SC_POISON_MIST at (10 + 10 * lv)%); status.cpp status_change_start 12443-12454 (SC_ASH values),
    //  status_calc_batk 7308-7309, status_calc_hit 7577-7578, status_calc_flee 7625-7626 (SC_POISON_MIST: FLEE 0) and
    //  7701-7702, status_calc_def 7830-7831, status_calc_def2 7900-7901.
    // Left out: SC_ASH's 50% skill failure (status_check_skilluse 2099, like SC_KYOMU it has no hook yet), the
    //  homunculus AI casting these by itself, skill_clear_group's other skills (Deluge, Kaensin ... a homunculus has none).
    public const int MH_POISON_MIST = 8020, MH_LAVA_SLIDE = 8041, MH_VOLCANIC_ASH = 8043, MH_BLAST_FORGE = 8044;
    public const int UntPoisonMist = 0xf5, UntLavaSlide = 0xf6, UntVolcanicAsh = 0xf7;
    /// <summary>sc_type SC_ASH, SC_POISON_MIST (status.hpp).</summary>
    public const int ScAsh = 549, ScPoisonMist = 752;

    public sealed class GroundUnit(int skillId, bool clear) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (clear) // skill_clear_group(src, 1): the caster's Poison Mist and Lava Slide groups
                foreach (var g in SkillUnits.Groups(map).Where(g => g.SrcId == src.Id && g.SkillId is MH_POISON_MIST or MH_LAVA_SLIDE).ToList())
                    SkillUnits.DelGroup(map, g);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // skill_unitsetting(src, ..., x, y, 0)
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            switch (SkillId)
            {
                case MH_POISON_MIST: ratio += -100 + 200 * lv * src.Level / 100 + src.Status.Dex; break;
                case MH_LAVA_SLIDE: ratio += -100 + 50 * lv; break;
                case MH_BLAST_FORGE: ratio += -100 + 70 * lv * src.Level / 100 + src.Status.Str; break;
            }
        }
    }

    /// <summary>skill_unit_onplace(_timer) for the homunculus units; false when the unit is not one of them.</summary>
    internal static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, SkillData sk, long tick)
    {
        switch (g.UnitId)
        {
            case UntLavaSlide:
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(sk)) || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                return true;
            case UntPoisonMist:
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(sk)) || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                Status.StatusChange.Start(map, ss, bl, ScPoisonMist, (10 + 10 * g.SkillLv) * 100, g.SkillLv, g.SkillId, 0, 0,
                    sk.GetTime2(g.SkillLv), Status.ScStart.NoTickDef | Status.ScStart.NoRateDef);
                return true;
            case UntVolcanicAsh:
            {
                // skill_unitsetting 6126-6128: enemies only, except on PvP maps (BCT_ALL there)
                var vs = map.World is { } w && WoeBattle.FlagVs(w, map.Name);
                if (!SkillAttack.CheckTarget(ss, bl, vs ? SkillFlag.BctAll : SkillFlag.BctEnemy)) return true;
                if (!bl.Sc.Has(ScAsh))
                    Status.StatusChange.ScStart1(map, ss, bl, ScAsh, 100, g.SkillLv, sk.GetTime(g.SkillLv));
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>status_change_start's SC_ASH values (status.cpp:12443-12454): HIT, DEF and ATK / FLEE reductions in %.</summary>
    public static void StartValues(Unit bl, int type, ref int val2, ref int val3, ref int val4)
    {
        if (type != ScAsh) return;
        val2 = val3 = val4 = 0;
        if (bl is Mob m && (m.Mode & MobMode.StatusImmune) != 0) return;
        val2 = 50;
        var st = Combat.StatusOf(bl);
        if (st.Race == RcPlant) val3 = 50;
        if (st.DefEle == EleWater) val4 = 50;
    }

    /// <summary>SC_ASH and SC_POISON_MIST in status_calc_hit / flee / def / def2 (see above).</summary>
    public static void Derived(Status.StatusChanges sc, Data.StatusData s)
    {
        if (sc.Get(ScAsh) is { } ash)
        {
            s.Hit -= s.Hit * ash.Val2 / 100;
            s.Flee -= s.Flee * ash.Val4 / 100;
            s.Def -= s.Def * ash.Val3 / 100;
            s.Def2 -= s.Def2 * ash.Val3 / 100;
        }
        if (sc.Has(ScPoisonMist)) s.Flee = 0;
    }

    /// <summary>SC_ASH in status_calc_batk (status.cpp:7308-7309).</summary>
    public static int Batk(Status.StatusChanges sc, int batk) => sc.Get(ScAsh) is { } ash ? batk - batk * ash.Val4 / 100 : batk;
}
