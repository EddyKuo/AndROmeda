// Professor skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/mage/indulge.cpp (PF_HPCONVERSION), soulexhale.cpp (PF_SOULCHANGE), soulsiphon.cpp (PF_SOULBURN),
//   mindbreaker.cpp (PF_MINDBREAKER), blindingmist.cpp (PF_FOGWALL), fiberlock.cpp (PF_SPIDERWEB) and
//   skill_factory_mage.cpp:285-300 (PF_MEMORIZE, PF_DOUBLECASTING as StatusSkillImpl);
//   src/map/skill.cpp: skill_check_condition_castbegin PF_HPCONVERSION 8691-8693 (not at full SP), skill_castend_id_check
//   PF_SOULBURN 4698-4701 (players only) and the SC_FOGWALL 75% fail 4826-4829, skill_castend_id PF_SPIDERWEB turned into a
//   ground cast 4957-4968 (map_random_dir, src/map/map.cpp:3251-3277), the SC_DOUBLECAST bolt repeat of skill_attack
//   3291-3298, the SC_MEMORIZE cast reduction of skill_vfcastfix 10325-10331, skill_unitsetting's Deluge / Suiton doubling
//   6314-6318, skill_unit_onplace UNT_SPIDERWEB 6404-6450 and UNT_FOGWALL 6587-6593, skill_unit_onleft PF_FOGWALL
//   7775-7788, skill_cell_overlap PF_FOGWALL 11271-11282, skill_delunitgroup PF_SPIDERWEB 11996-12016, the PF_FOGWALL layout
//   of skill_init_unit_layout 14201-14209;
//   src/map/status.cpp: SC_MEMORIZE 11440-11443, SC_MINDBREAKER 11700-11703, SC_DOUBLECAST 11798-11800 start values,
//   SC_MINDBREAKER MATK rate 4941-4942 and soft MDEF 7997-7998, SC_SPIDERWEB flee 7677-7678, the SC_SPIDERWEB end with unit
//   groups left 13453-13487, SC_BLIND kept while on the fog 14571-14575;
//   src/map/battle.cpp: SC_SPIDERWEB fire damage +100% (RENEWAL ratio) 590-600, the SC_FOGWALL damage cut 1844-1849, its hit
//   penalty for normal ranged attacks 3280-3282, PF_SOULBURN damage (target SP * 2) 5930-5932, Lex Aeterna not on Soul
//   Siphon 1743.
// Coverage (Professor, job 4017 / 4018 baby):
//   PF_HPCONVERSION   done (10% MaxHP for lv * that SP; not at full SP)
//   PF_SOULCHANGE     done (swap halves of SP, RENEWAL; 3% MaxSP once per monster)
//   PF_SOULBURN       done (drains the target's or own SP; lv 5 hits for 2 * SP)
//   PF_MINDBREAKER    done (SC_MINDBREAKER: +20% MATK a level on players, -12% soft MDEF a level; cancels the cast)
//   PF_MEMORIZE       done (SC_MEMORIZE: 5 casts at half variable cast time)
//   PF_FOGWALL        done (UNT_FOGWALL: SC_FOGWALL, blind on enemies, the damage cut and the miss chance)
//   PF_SPIDERWEB      done (UNT_SPIDERWEB: SC_SPIDERWEB up to 3 webs, flee -50%, fire ends one web)
//   PF_DOUBLECASTING  done (SC_DOUBLECAST: a second bolt after amotion)
// SC_DELUGE cures the blindness of the fog when it starts (status.cpp:10723-10726, StatusChange.Start); a webbed monster
// counts as unable to reach its attacker for MSC_RUDEATTACKED (mob.cpp:1943-1967, MobAi.HeldInPlace).
// Left out: the bolt repeat of the autocast and copy paths (they go through skill_attack and get it here too),
// map_moveblock of a webbed unit onto the web cell (the web is placed under the target, so it is there already).
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>The Professor sc_type values (status.hpp).</summary>
public static class ProfessorSc
{
    public const int MindBreaker = 130, Memorize = 131, FogWall = 132, SpiderWeb = 133, DoubleCast = 154;
}

public static class ProfessorSkills
{
    public const int PF_HPCONVERSION = 373, PF_SOULCHANGE = 374, PF_SOULBURN = 375, PF_MINDBREAKER = 402, PF_MEMORIZE = 403,
        PF_FOGWALL = 404, PF_SPIDERWEB = 405, PF_DOUBLECASTING = 482;
    private const int NJ_SUITON = 538, TK_JUMPKICK = 421, NPC_DRAGONBREATH = 731;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Indulge());
        add(new SoulExhale());
        add(new SoulSiphon());
        add(new MindBreakerSkill());
        add(new StatusSkillImpl(PF_MEMORIZE));
        add(new BlindingMist());
        add(new FiberLock());
        add(new StatusSkillImpl(PF_DOUBLECASTING));
    }

    /// <summary>status_heal(bl, 0, sp, 2): the SP and its number shown to the player.</summary>
    private static void HealSpShown(MapInstance map, Unit bl, int sp)
    {
        if (sp <= 0) return;
        if (bl is not Player p) { SkillHelpers.Heal(map, bl, 0, sp); return; }
        var before = p.Character.Sp;
        PlayerCommands.Heal(map, p, 0, sp);
        if (p.Character.Sp > before) p.Send(new ZcRecovery { Type = Sp.Sp_, Amount = p.Character.Sp - before });
    }

    /// <summary>status_set_sp for players (monsters have no SP here).</summary>
    private static void SetSp(Unit bl, int sp)
    {
        if (bl is not Player p) return;
        p.Character.Sp = Math.Clamp(sp, 0, p.Status.MaxSp);
        EnterSequence.Par(p, Sp.Sp_, p.Character.Sp);
    }

    private static int CurrentSp(Unit bl) => bl is Player p ? p.Character.Sp : 0;

    /// <summary>PF_HPCONVERSION (SkillIndulge): 10% of MaxHP buys lv times that in SP.</summary>
    public sealed class Indulge() : SkillImpl(PF_HPCONVERSION)
    {
        // skill_check_condition_castbegin: unusable at full SP (no message)
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => p.Character.Sp != p.Status.MaxSp;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var hp = Combat.MaxHp(src) / 10;
            var sp = hp * lv;
            if (!StatusChange.Charge(map, src, hp, 0))
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            HealSpShown(map, target, sp);
        }
    }

    private static readonly ConditionalWeakTable<Mob, StrongBox<bool>> SoulChanged = new();

    /// <summary>PF_SOULCHANGE (SkillSoulExhale): swap SP with a player (RENEWAL halves), or take 3% MaxSP from a monster once.</summary>
    public sealed class SoulExhale() : SkillImpl(PF_SOULCHANGE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Mob md)
            {
                var box = SoulChanged.GetOrCreateValue(md);
                if (box.Value)
                {
                    if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                    return;
                }
                box.Value = true; // md->state.soul_change_flag
                HealSpShown(map, src, Combat.StatusOf(src).MaxSp * 3 / 100);
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                return;
            }
            int sp1 = CurrentSp(src), sp2 = CurrentSp(target);
            // RENEWAL
            sp1 /= 2;
            sp2 /= 2;
            if (target.Sc.Has(MonkSc.ExtremityFist)) sp1 = CurrentSp(target);
            if (target.Sc.Has(ScNoRecoverState)) sp1 = CurrentSp(target);
            SetSp(src, sp2);
            SetSp(target, sp1);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>status_percent_damage(src, bl, 0, 100, false): all of the unit's SP.</summary>
    private static void DrainAllSp(Unit bl) => SetSp(bl, 0);

    /// <summary>PF_SOULBURN (SkillSoulSiphon): drains the target's SP, or on failure the caster's; level 5 also hits.</summary>
    public sealed class SoulSiphon() : SkillImpl(PF_SOULBURN)
    {
        public override SkillFail? CheckTarget(Unit src, Unit target) => target is Player ? null : SkillFail.Level; // only on players

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var bl = map.Random.Next(100) < (lv < 5 ? 30 + lv * 10 : 70) ? target : src;
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            if (lv == 5) SkillAttack.Attack(map, BattleFlagType.Magic, src, src, bl, SkillId, lv, tick, flag);
            DrainAllSp(bl);
        }
    }

    /// <summary>battle_calc_magic_attack PF_SOULBURN: the target's SP times two.</summary>
    public static long SoulBurnDamage(BattleUnit target) => (target.Unit is { } u ? CurrentSp(u) : 0) * 2L;

    /// <summary>PF_MINDBREAKER: 55 + 5 * lv% to start SC_MINDBREAKER, which stops the target's cast.</summary>
    public sealed class MindBreakerSkill() : SkillImpl(PF_MINDBREAKER)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var ts = Combat.StatusOf(target);
            if ((target is Mob m && (m.Mode & MobMode.StatusImmune) != 0) || StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle))
            {
                _noConsume = true;
                return;
            }
            // silently fails when the target already has it
            if (target.Sc.Has(ProfessorSc.MindBreaker)) { _noConsume = true; return; }
            var ok = StatusChange.ScStart1(map, src, target, ProfessorSc.MindBreaker, 55 + 5 * lv, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
            if (!ok)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            UnitSkill.CastCancel(map, target);
            if (target is Mob md) MobAi.Target(map, md, src);
        }
    }

    /// <summary>status_change_start's val setup for the Professor statuses.</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3, ref long tick)
    {
        switch (type)
        {
            case ProfessorSc.Memorize: // status.cpp:11440-11443
                val2 = 5; // Memorized casts.
                tick = StatusChange.Infinite;
                break;
            case ProfessorSc.MindBreaker: // status.cpp:11700-11703
                val2 = 20 * val1; // matk increase.
                val3 = 12 * val1; // mdef2 reduction.
                break;
            case ProfessorSc.DoubleCast: // status.cpp:11798-11800
                val2 = 30 + 10 * val1; // Trigger rate
                break;
        }
    }

    /// <summary>status_calc_pc: SC_MINDBREAKER adds val2 to SP_MATK_RATE (status.cpp:4941-4942).</summary>
    public static int MatkRate(StatusChanges sc) => sc.Get(ProfessorSc.MindBreaker)?.Val2 ?? 0;

    /// <summary>status_calc_mdef2 (status.cpp:7997-7998) and status_calc_flee's rate part (7677-7678).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        if (sc.Get(ProfessorSc.MindBreaker) is { } mb) s.Mdef2 -= s.Mdef2 * mb.Val3 / 100;
        if (sc.Has(ProfessorSc.SpiderWeb)) s.Flee -= s.Flee * 50 / 100;
    }

    /// <summary>skill_vfcastfix: Foresight halves the variable cast of a learned skill; every such cast uses one charge.</summary>
    public static int MemorizeRate(Unit bl, int skillId)
    {
        if (bl.Sc.Get(ProfessorSc.Memorize) is not { } sce) return 0;
        // Foresight only decreases cast times from learned skills, not skills granted by items
        if (bl is Player sd && SkillTree.Check(sd, skillId) <= 0) return 0;
        if (--sce.Val2 <= 0 && bl.Map is { } map) StatusChange.End(map, bl, ProfessorSc.Memorize);
        return 50;
    }

    /// <summary>skill_attack: under SC_DOUBLECAST a bolt may be cast again after amotion (flag 2 stops the chain).</summary>
    public static void DoubleCast(MapInstance map, Unit src, Unit bl, int skillId, int lv, int amotion, long tick, int flag)
    {
        if ((flag & 2) != 0 || skillId is not (SkillIds.MG_COLDBOLT or SkillIds.MG_FIREBOLT or SkillIds.MG_LIGHTNINGBOLT)) return;
        if (src.Sc.Get(ProfessorSc.DoubleCast) is not { } sce || map.Random.Next(100) >= sce.Val2) return;
        SkillTimers.Add(map, src, tick + amotion, bl.Id, 0, 0, skillId, lv, (int)BattleFlagType.Magic, flag | 2);
    }

    /// <summary>skill_castend_id_check: offensive targeted skills fail 75% of the time on a unit in the fog.</summary>
    public static bool FogMiss(Unit target, bool enemy, int skillId) =>
        (enemy || skillId is TK_JUMPKICK or ElementalMasterSkills.EM_PSYCHIC_STREAM) && target.Sc.Has(ProfessorSc.FogWall)
        && target.Map is { } map && map.Random.Next(100) < 75;

    /// <summary>is_attack_hitting: the fog's -50 hit for normal ranged attacks.</summary>
    public static int FogHitPenalty(Unit? target, int flag, int skillId) =>
        (flag & (BfLong | BfMagic)) == BfLong && skillId == 0 && target is not null && target.Sc.Has(ProfessorSc.FogWall) ? 50 : 0;

    /// <summary>battle_calc_damage: SC_FOGWALL cuts skills by 25%, normal ranged weapon hits by 75%.</summary>
    public static long FogWallDamage(Unit target, long damage, int flag, int skillId)
    {
        if (!target.Sc.Has(ProfessorSc.FogWall)
            || skillId is RuneKnightSkills.RK_DRAGONBREATH or RuneKnightSkills.RK_DRAGONBREATH_WATER or NPC_DRAGONBREATH) return damage;
        if ((flag & BfSkill) != 0) damage -= damage * 25 / 100; //25% reduction
        else if ((flag & (BfLong | BfWeapon)) == (BfLong | BfWeapon)) damage /= 4; //75% reduction
        return damage;
    }

    /// <summary>battle_attr_fix: fire on a webbed unit gets +100% (RENEWAL) and burns one web.</summary>
    public static int SpiderWebFire(StatusChanges? tsc, Unit? target, int atkElem)
    {
        if (atkElem != EleFire || tsc is null || !tsc.Has(ProfessorSc.SpiderWeb)) return 0;
        if (target?.Map is { } map) BurnWeb(map, target); //Remove a unit group or end whole status change
        return 100;
    }

    /// <summary>status_change_end(SC_SPIDERWEB) not from its timer: the web that ends soonest goes; the status stays while
    /// other webs still hold the unit.</summary>
    public static void BurnWeb(MapInstance map, Unit bl)
    {
        if (bl.Sc.Get(ProfessorSc.SpiderWeb) is not { } sce) return;
        SkillUnitGroup? group = null;
        var pos = 1;
        long Left(SkillUnitGroup g) => g.Limit - (map.Now - g.Tick);
        if (sce.Val2 != 0 && (group = SkillUnits.Group(map, sce.Val2)) is null) sce.Val2 = 0;
        if (sce.Val3 != 0)
        {
            var g2 = SkillUnits.Group(map, sce.Val3);
            if (g2 is null) sce.Val3 = 0;
            else if (group is null || Left(group) > Left(g2)) { group = g2; pos = 2; }
        }
        if (sce.Val4 != 0)
        {
            var g2 = SkillUnits.Group(map, sce.Val4);
            if (g2 is null) sce.Val4 = 0;
            else if (group is null || Left(group) > Left(g2)) { group = g2; pos = 3; }
        }
        if (pos == 1) sce.Val2 = 0;
        else if (pos == 2) sce.Val3 = 0;
        else sce.Val4 = 0;
        if (group is not null) SkillUnits.DelGroup(map, group);
        if (!bl.IsDead && (sce.Val2 != 0 || sce.Val3 != 0 || sce.Val4 != 0)) return; // still held by another web
        StatusChange.End(map, bl, ProfessorSc.SpiderWeb);
    }

    /// <summary>skill_castend_id: Fiber Lock aimed at a unit is cast on the ground under it. True when it was.</summary>
    public static bool CastEndIdToPos(MapInstance map, Unit src, Unit target, int skillId, long tick)
    {
        if (skillId != PF_SPIDERWEB) return false;
        var ud = src.Cast;
        //Find a random spot to place the skill. [Skotlex]
        var splash = map.Data!.Skills.Get(skillId)?.GetSplash(ud.SkillLv) ?? 0;
        int x = target.X + splash, y = target.Y + splash;
        if (splash != 0 && !RandomDir(map, target, ref x, ref y)) { x = target.X; y = target.Y; }
        ud.X = x;
        ud.Y = y;
        UnitSkill.CastEndPos(map, src, tick);
        return true;
    }

    /// <summary>map_random_dir: a random walkable cell as far from bl as (x, y).</summary>
    // Ported from rathena src/map/map.cpp:3251-3277 (commit 1c33058), GPL-3.0
    private static bool RandomDir(MapInstance map, Unit bl, ref int x, ref int y)
    {
        int xi = x - bl.X, yi = y - bl.Y;
        var dist2 = xi * xi + yi * yi;
        var dist = Math.Max(1, (int)Math.Sqrt(dist2));
        var i = 0;
        do
        {
            var j = 1 + 2 * map.Random.Between(0, 3); //Pick a random diagonal direction
            var segment = map.Random.Between(1, dist); //Pick a random interval from the whole vector in that direction
            xi = bl.X + segment * PathSearchPort.DirX[j];
            segment = (int)Math.Sqrt(dist2 - segment * segment); //The complement of the previously picked segment
            yi = bl.Y + segment * PathSearchPort.DirY[j];
        } while ((!map.Cells.Walkable(xi, yi) || PathSearchPort.Search(map.Cells, bl.X, bl.Y, xi, yi) is null) && ++i < 100);
        if (i >= 100) return false;
        x = xi;
        y = yi;
        return true;
    }

    /// <summary>PF_FOGWALL: the mist; enemies it covers are blinded (skill_additional_effect with BF_MISC).</summary>
    public sealed class BlindingMist() : SkillImpl(PF_FOGWALL)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (src != target && !target.Sc.Has(SageSc.Deluge))
                StatusChange.ScStart1(map, src, target, Sc.Blind, 100, lv, UnitSkill.Time2(map, SkillId, lv));
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is not { } g) return;
            //Double duration of cells on top of Deluge/Suiton
            var onWater = g.Units.Any(u => SkillUnits.Groups(map).Any(o => o != g && o.SkillId is SkillIds.SA_DELUGE or NJ_SUITON
                && o.Units.Any(c => c.Alive && c.X == u.X && c.Y == u.Y)));
            if (onWater) g.Limit *= 2;
        }
    }

    /// <summary>skill_cell_overlap: the mist is not placed on Volcano or Violent Gale cells.</summary>
    public static bool FogBlocked(int newSkillId, int oldSkillId) =>
        newSkillId == PF_FOGWALL && oldSkillId is SkillIds.SA_VOLCANO or SkillIds.SA_VIOLENTGALE;

    private static readonly (int, int)[] FogLayout =
    [
        (-2, -1), (-1, -1), (0, -1), (1, -1), (2, -1), (-2, 0), (-1, 0), (0, 0), (1, 0), (2, 0), (-2, 1), (-1, 1), (0, 1), (1, 1), (2, 1),
    ];

    /// <summary>skill_init_unit_layout: the 5x3 mist.</summary>
    public static List<(int Dx, int Dy)>? Layout(SkillData sk) => sk.Id == PF_FOGWALL ? [.. FogLayout] : null;

    /// <summary>PF_SPIDERWEB: one web cell; it catches the units on it when placed only (never on skill_unit_move).</summary>
    public sealed class FiberLock() : SkillImpl(PF_SPIDERWEB)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is not { } g) return;
            var target = SkillUnits.TargetFlag(map.Data!.Skills.Get(SkillId)!);
            foreach (var u in g.Units.Where(u => u.Alive).ToList())
                foreach (var bl in map.UnitsInRange(u.X, u.Y, u.Range).Where(b => u.Covers(b.X, b.Y) && !b.IsDead && b is Player or Mob).ToList())
                {
                    if (SkillUnits.UnitCheckTarget(map, g, src, bl, target) <= 0) continue;
                    WebOnPlace(map, g, src, bl, tick);
                    break;
                }
        }
    }

    /// <summary>skill_unit_onplace UNT_SPIDERWEB: 8 s (4 s in PvP), longer for the second (third in PvP) web.</summary>
    private static void WebOnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl, long tick)
    {
        //Duration in PVM is: 1st - 8s, 2nd - 16s, 3rd - 8s
        //Duration in PVP is: 1st - 4s, 2nd - 8s, 3rd - 12s
        long sec = UnitSkill.Time2(map, g.SkillId, g.SkillLv);
        var vs = map.World is { } w && WoeBattle.FlagVs(w, map.Name);
        if (vs) sec /= 2;
        if (bl.Sc.Get(ProfessorSc.SpiderWeb) is { } sce)
        {
            if (sce.Val2 != 0 && sce.Val3 != 0 && sce.Val4 != 0)
            {
                //Already triple affected, immune
                g.Limit = tick - g.Tick;
                return;
            }
            //Don't increase val1 here, we need a higher val in status_change_start so it overwrites the old one
            if (vs && sce.Val1 < 3) sec *= sce.Val1 + 1;
            else if (!vs && sce.Val1 < 2) sec *= sce.Val1 + 1;
            //Add group id to status change
            if (sce.Val2 == 0) sce.Val2 = g.GroupId;
            else if (sce.Val3 == 0) sce.Val3 = g.GroupId;
            else if (sce.Val4 == 0) sce.Val4 = g.GroupId;
            //Overwrite status change with new duration
            StatusChange.Start(map, ss, bl, ProfessorSc.SpiderWeb, 10000, sce.Val1 + 1, sce.Val2, sce.Val3, sce.Val4,
                Math.Max(sce.EndTick - tick, sec), ScStart.NoRateDef);
        }
        else if (StatusChange.Start(map, ss, bl, ProfessorSc.SpiderWeb, 10000, 1, g.GroupId, 0, 0, sec, ScStart.NoRateDef))
        {
            if (bl.Sc.Get(ProfessorSc.SpiderWeb) is { } now) sec = now.EndTick - tick;
            if (bl.IsWalking) Combat.StopWalking(map, bl, StopFlag.FixPos);
        }
        else sec = 3000; //Couldn't trap it?
        g.Val2 = bl.Id;
        g.Limit = tick - g.Tick + sec;
    }

    /// <summary>skill_unit_onplace for the Professor units. True when handled.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl, long tick)
    {
        switch (g.SkillId)
        {
            case PF_SPIDERWEB: // only when placed (FiberLock)
                return true;
            case PF_FOGWALL:
                if (!bl.Sc.Has(ProfessorSc.FogWall))
                {
                    StatusChange.ScStart4(map, ss, bl, ProfessorSc.FogWall, 100, g.SkillLv, g.Val1, g.Val2, g.GroupId, g.Limit);
                    if (SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy))
                        SkillAttack.AdditionalEffect(map, ss, bl, g.SkillId, g.SkillLv, BfMisc, DamageLevel.Def, tick);
                }
                return true;
        }
        return false;
    }

    /// <summary>skill_unit_onleft PF_FOGWALL: off the mist, SC_FOGWALL ends; a player's blindness too, others keep it 30 s.</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        if (!bl.Sc.Has(ProfessorSc.FogWall)) return;
        if (SkillUnits.Groups(map).Any(g => g.SkillId == PF_FOGWALL && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y)))) return;
        StatusChange.End(map, bl, ProfessorSc.FogWall);
        if (bl.Sc.Get(Sc.Blind) is not { } blind) return;
        if (bl is Player) StatusChange.End(map, bl, Sc.Blind);
        else
        {
            StatusChange.End(map, bl, Sc.Blind, silent: true);
            StatusChange.Start(map, null, bl, Sc.Blind, 10000, blind.Val1, blind.Val2, blind.Val3, blind.Val4, 30000,
                ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
        }
    }

    /// <summary>skill_delunitgroup PF_SPIDERWEB: the web's id leaves the caught unit's status, which ends with its last web.</summary>
    public static void OnDelGroup(MapInstance map, SkillUnitGroup g)
    {
        if (g.SkillId != PF_SPIDERWEB || map.Find(g.Val2) is not { } target || target.Sc.Get(ProfessorSc.SpiderWeb) is not { } sce) return;
        var removed = true;
        if (sce.Val2 == g.GroupId) sce.Val2 = 0;
        else if (sce.Val3 == g.GroupId) sce.Val3 = 0;
        else if (sce.Val4 == g.GroupId) sce.Val4 = 0;
        else removed = false; //Group was already removed in status_change_end, don't call it again!
        //The last group was cleared, end status change
        if (removed && sce.Val2 == 0 && sce.Val3 == 0 && sce.Val4 == 0) StatusChange.End(map, target, ProfessorSc.SpiderWeb);
    }

    /// <summary>status_change_timer SC_BLIND: it lasts while the unit stands in the mist (checked every 5 s).</summary>
    public static int? Tick(Unit bl, StatusChangeEntry e) => e.Type == Sc.Blind && bl.Sc.Has(ProfessorSc.FogWall) ? 5000 : null;
}
