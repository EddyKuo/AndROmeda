// Normal attacks between players and monsters: the attack request and its timer, the damage
// packet, delayed damage, HP loss, walk delay and death. Ported from rathena (commit 1c33058), GPL-3.0:
//  - unit.cpp: unit_update_chase 113-174, unit_set_attackdelay 1869-1980, unit_set_walkdelay 2003-2060,
//    unit_set_target 2782-2800, unit_stop_attack 2826-2842, unit_unattackable 2874-2890,
//    unit_attack 2902-2993, unit_attack_timer_sub 3187-3350, unit_attack_timer 3354-3367, unit_can_move 1799-1830.
//  - battle.cpp: battle_calc_walkdelay 274-301, battle_damage 320-365, battle_delay_damage_sub 384-412,
//    battle_delay_damage 414-490, battle_weapon_attack 7133-7560, battle_check_range 8215-8240.
//  - status.cpp: status_damage 1492-1790 (HP only), status_isendure 9311-9346, status_check_visibility 2292-2340.
//  - mob.cpp: mob_damage 2774-2808, mob_dead 2934-3653 (the part around the rewards), mob_linksearch 1013-1037,
//    mob_set_attacked_id 2259-2306 (BL_PC attackers).
//  - pc.cpp: pc_damage 9682-9708, pc_dead 9771-9990 (basics), pc_setrestartvalue 1139-1156,
//    pc_respawn 9653-9665; status.cpp:4380-4398 (respawn HP/SP rates).
//  - clif.cpp: clif_damage 5235-5320, clif_calc_delay 5143-5172, clif_movetoattack 8173-8186,
//    clif_monster_hp_bar 19957-19967, clif_clearunit_area 969-983, clif_fixpos 2204-2218.
//  - path.cpp: path_search_long 132-193, distance_client 510-521.
// The skill and status parts of an attack (autospell, triple attack, autocounter, devotion, shadow form, coma, ammo,
// endure, hiding...) are calls into Skills/ and Status/; Kaizel / Ultimate Sacrifice are in Battle/DeathRevive.cs.
// Left out: pet attacks (pet_target_check / pet_attackskill), NPC clicks through attacks (unit.cpp:2926-2928),
// MD_RANDOMTARGET (the mode bit is read, no target is picked at random), synchronize_damage (default off),
// hide_woe_damage. Step actions run on the next cell instead of half a step later.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Battle;

/// <summary>unit.hpp e_unit_stop_walking.</summary>
[Flags]
public enum StopFlag { None = 0, FixPos = 0x1, MoveOnce = 0x2, MoveFullCell = 0x4, ForceStop = 0x8, ReleaseTarget = 0x10 }

/// <summary>rnd() for the battle formulas, taken from the map's random source.</summary>
public sealed class MapBattleRandom(IRandom random) : IBattleRandom
{
    public int Next(int n) => n <= 0 ? 0 : random.Next(n);
}

public static class Combat
{
    private const int AreaSize = MapInstance.AreaSize;
    private const int AmotionDividerPc = 2;   // status.hpp:61
    private const int MinMobLinkTime = 1000;  // mob.hpp:37
    private static readonly BattleConfig NoConfig = BattleConfig.FromValues(new Dictionary<string, int>());

    internal static BattleConfig Conf(MapInstance map) => map.Data?.Battle ?? NoConfig;

    // ---- distances (path.cpp, map.hpp without CIRCULAR_AREA) ----

    public static int Distance(int dx, int dy) => Math.Max(Math.Abs(dx), Math.Abs(dy));
    public static int Distance(Unit a, Unit b) => Distance(a.X - b.X, a.Y - b.Y);
    public static bool CheckDistance(Unit a, Unit b, int range) => Distance(a, b) <= range;

    // Ported from rathena src/map/path.cpp:485-521 (commit 1c33058), GPL-3.0
    /// <summary>check_distance_client_bl: the client's circular distance, one cell short on straight lines.</summary>
    public static bool CheckDistanceClient(Unit a, Unit b, int range) => CheckDistanceClient(a.X - b.X, a.Y - b.Y, range);

    public static bool CheckDistanceClient(int dx, int dy, int range)
    {
        var d = Math.Sqrt(dx * dx + dy * dy) - 0.1;
        if (d < 0) d = 0;
        return (int)d <= Math.Max(range, 0);
    }

    // Ported from rathena src/map/path.cpp:132-193 (commit 1c33058), GPL-3.0
    /// <summary>path_search_long: a straight shot line; wallOnly = CELL_CHKWALL, else CELL_CHKNOPASS.</summary>
    public static bool PathSearchLong(MapCells cells, int x0, int y0, int x1, int y1, bool wallOnly = true)
    {
        var dx = x1 - x0;
        if (dx < 0)
        {
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
            dx = -dx;
        }
        var dy = y1 - y0;
        int wx = 0, wy = 0;
        var weight = dx > Math.Abs(dy) ? dx : Math.Abs(y1 - y0);
        while (x0 != x1 || y0 != y1)
        {
            wx += dx;
            wy += dy;
            if (wx >= weight) { wx -= weight; x0++; }
            if (wy >= weight) { wy -= weight; y0++; }
            else if (wy < 0) { wy += weight; y0--; }
            if ((x0 != x1 || y0 != y1) && (wallOnly ? !cells.Shootable(x0, y0) : !cells.Walkable(x0, y0)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// bl->m: the map a unit counts as being on. A player between maps counts as on the map being loaded: pc_setpos sets
    /// sd->m, x and y before clif_parse_LoadEndAck puts the player back (pc.cpp:7121-7124, commit 1c33058, GPL-3.0), so
    /// map_id2bl's result for a player warped on the same map (@jump, Teleport) still has md->m (local batch 24).
    /// </summary>
    public static MapInstance? MapOf(Unit u) => u.Map ?? (u as Player)?.PendingMap;

    // Ported from rathena src/map/battle.cpp:8215-8240 (commit 1c33058), GPL-3.0
    /// <summary>battle_check_range: in range (circular for players) and with a clear shot line.</summary>
    public static bool BattleCheckRange(Unit src, Unit bl, int range)
    {
        if (src.Map is null || src.Map != MapOf(bl)) return false;
        return BattleCheckRange(src, bl.X, bl.Y, range);
    }

    // Ported from rathena src/map/battle.cpp:8215-8240 (commit 1c33058), GPL-3.0
    /// <summary>battle_check_range against a cell (the BL_NUL block of a ground skill, unit.cpp:2665-2669).</summary>
    public static bool BattleCheckRange(Unit src, int x, int y, int range)
    {
        if (src.Map is null) return false;
        if (src is Player ? !CheckDistanceClient(src.X - x, src.Y - y, range) : Distance(src.X - x, src.Y - y) > range) return false;
        var d = Distance(src.X - x, src.Y - y);
        if (d < 2) return true;
        if (d > AreaSize) return false;
        return PathSearchLong(src.Map.Cells, src.X, src.Y, x, y);
    }

    // ---- target rules (simplified battle_check_target / status_check_skilluse) ----

    /// <summary>battle_check_target(src, target, BCT_ENEMY) &gt; 0 without PvP: players and monsters are enemies.</summary>
    public static bool IsEnemy(Unit src, Unit target) => !PermissionDisables(src, target) && (target is Skills.SkillUnitBl su
        ? Skills.SkillUnitBlocks.CheckTarget(src, su, Skills.SkillFlag.BctEnemy) // battle.cpp:7940-7988
        : !(target is Player hidden && (Pvp.IsInvisible(hidden) || WarpInvincibility.Active(hidden))) // invincible_timer, @hide: "Cannot be targeted yet." (battle.cpp:7916)
          && !Skills.RoyalGuardSkills.KingsGraceShields(src, target) // SC_KINGS_GRACE (battle.cpp:8010)
          && !Skills.MinstrelSkills.SirenCharmed(src, target) // SC_VOICEOFSIREN (battle.cpp:7919, unit.cpp:3391)
          && (MobSummons.EnemyRule(src, target) ?? WoeBattle.IsEnemy(src, target, BaseEnemy(src, target)))); // summons fight as their master // guardians, Emperium, versus maps

    // Ported from rathena src/map/battle.cpp:7795-7830 battle_get_master and 7894-7908 battle_check_target
    // (commit 1c33058), GPL-3.0. Local batch 26.
    /// <summary>
    /// The group permission part of battle_check_target: when the attack's master (battle_get_master of src) is a player
    /// with disable_pvm and the target's master a monster, or with disable_pvp and the target's master a player, the
    /// target is invalid (0) for every flag. Read only with a loaded groups.yml (without it every permission counts as
    /// granted, which would leave unit tests unable to attack).
    /// </summary>
    public static bool PermissionDisables(Unit src, Unit target)
    {
        if (BattleMaster(src) is not Player sp) return false;
        if ((sp.Map ?? src.Map)?.Data?.Groups is not { Loaded: true } groups) return false;
        return BattleMaster(target) switch
        {
            Mob => sp.HasPermission(groups, PcPermission.DisablePvm),
            Player => sp.HasPermission(groups, PcPermission.DisablePvp),
            _ => false, // anything else goes
        };
    }

    /// <summary>battle_get_master: the upmost master of a pet, monster (master_id), homunculus, mercenary, elemental or
    /// skill unit (group src_id); a master that cannot be found ends the walk at the unit before it.</summary>
    public static Unit BattleMaster(Unit u)
    {
        for (var depth = 0; depth < 16; depth++) // the do / while (src != prev) of rAthena; a cycle stops here
        {
            Unit? next = u switch
            {
                Pet pet => pet.Master,
                Mob m when m.MasterId != 0 => m.Map?.Find(m.MasterId),
                Companion c => c.Owner,
                Skills.SkillUnitBl su when su.Group is { SrcId: not 0 } g => su.Map?.Find(g.SrcId),
                _ => null,
            };
            if (next is null || next == u) return u;
            u = next;
        }
        return u;
    }

    private static bool BaseEnemy(Unit src, Unit target) =>
        !target.ImmuneAttack // ud->immune_attack (setunitdata *_DMGIMMUNE)
        && !(target is Player tp && (ScriptUnits.BlockOf(tp) & ScriptUnits.PcBlockImmune) != 0) // PCBLOCK_IMMUNE (battle.cpp:8010)
        && ((target is Player { Killable: true } && target != src) // sd->state.killable: "Everything can kill it" (battle.cpp:8014-8017)
        || (src is Player && target is Mob) || (src is Mob && target is Player)
        || (src is Companion && target is Mob) || (src is Mob && target is Companion)); // homunculi and mercenaries fight monsters

    /// <summary>status_check_skilluse(src, target, 0, 0) for a normal attack: both alive, the attacker not on a rental mount
    /// (SC_ALL_RIDING, status.cpp:2093-2095), target on the map, not a GM under @hide (OPTION_INVISIBLE, status.cpp:2243-2244).</summary>
    public static bool CanTarget(Unit src, Unit target) =>
        !src.IsDead && !src.Sc.Has(Sc.AllRiding) && !target.IsDead && target.Map is not null && (target is not Player p || (p.OnMap && !Pvp.IsInvisible(p)))
        && !HiddenFrom(src, target, null, 0); // hiding, cloaking, Camouflage... (status.cpp:2229-2276 with skill_id 0)

    private static (bool Boss, bool Detector) Senses(Unit? src) =>
        (src is Mob { Data.Class: MobClass.Boss }, src is Mob m && (m.Mode & MobMode.Detector) != 0);

    /// <summary>
    /// The hiding part of status_check_skilluse for a target (status.cpp:2229-2276): flag 0 (normal attacks and the
    /// skill request) is stopped by hiding, cloaking and Chase Walk, flag 1 and 2 (cast end, area hits) by hiding only;
    /// a TargetHidden skill sees through hiding. A player target is also kept by Cloaking Exceed / New Moon (from bosses'
    /// opposites: perfect hiding or a detector), Feint Bomb (from bosses and detectors) and Camouflage, Stealth Field
    /// and Su Hide (normal attacks and flag 0 skills, not from bosses and detectors). Other targets: hidden from all but
    /// detectors.
    /// </summary>
    // Ported from rathena src/map/status.cpp:2229-2276 (commit 1c33058), GPL-3.0
    public static bool HiddenFrom(Unit? src, Unit target, SkillData? skill, int flag) =>
        target != src && HiddenFrom(Senses(src), src is not null, target, skill, flag);

    /// <summary>
    /// status_check_skilluse(src, target, 0, 0)'s target part for a source read beforehand (its boss class and
    /// detector mode): the target is alive, on a map and not hidden from it. For a monster whose target is on another
    /// map's actor (MobSummons.SlaveOfFarMaster): only the target's actor reads the target.
    /// </summary>
    public static bool CanTargetFrom((bool Boss, bool Detector) senses, Unit target) =>
        !target.IsDead && target.Map is not null && (target is not Player p || (p.OnMap && !Pvp.IsInvisible(p)))
        && !HiddenFrom(senses, true, target, null, 0);

    /// <summary>The boss class and detector mode HiddenFrom reads from a source.</summary>
    public static (bool Boss, bool Detector) SensesOf(Unit? src) => Senses(src);

    private static bool HiddenFrom((bool Boss, bool Detector) senses, bool hasSrc, Unit target, SkillData? skill, int flag)
    {
        var hideFlag = flag != 0 ? OptionHide : OptionHide | OptionCloak | OptionChasewalk;
        if (skill is not null && skill.Inf2.Contains("TargetHidden")) hideFlag &= ~OptionHide;
        var option = StatusChange.Option(target);
        var (isBoss, isDetect) = senses;
        if (target is not Player tp) return (option & hideFlag) != 0 && !isDetect;
        var sc = target.Sc;
        var perfect = tp.Status?.Bonus.PerfectHiding == true;
        if ((option & hideFlag) != 0 && !isBoss && (perfect || !isDetect)) return true;
        if ((sc.Has(Skills.GuillotineCrossSc.CloakingExceed) || sc.Has(Skills.MechanicSc.NewMoon)) && !isBoss && (perfect || isDetect)) return true;
        if (sc.Has(Skills.ShadowChaserSc.FeintBomb) && (isBoss || isDetect)) return true;
        return (sc.Has(Skills.RangerSc.Camouflage) || sc.Has(Skills.MechanicSc.StealthField) || sc.Has(Skills.SummonerSc.SuHide))
            && !(isBoss || isDetect) && (skill is null || (flag == 0 && hasSrc));
    }

    // Ported from rathena src/map/status.cpp:2292-2343 (commit 1c33058), GPL-3.0
    /// <summary>status_check_visibility: within the chase range for monsters, the view area for others, and not hidden.</summary>
    public static bool CheckVisibility(Unit src, Unit target)
    {
        var view = src is Mob m ? m.Data.ChaseRange : AreaSize;
        return src.Map is not null && src.Map == MapOf(target) && CheckDistance(src, target, view)
            && !HiddenFromView(src, target)
            && !Skills.ElementalVeilHide.Hides(src, target, skillTargeted: false); // SC_ELEMENTAL_VEIL (status.cpp:2336)
    }

    /// <summary>status_check_visibility's hidden check (status.cpp:2319-2341); NPCs see everything.</summary>
    private static bool HiddenFromView(Unit src, Unit target) =>
        src is not Npc && HiddenFromView(Senses(src), target);

    /// <summary>
    /// Whether a player (no boss class, no detector) cannot see the unit: status_check_visibility's hidden check
    /// (status.cpp:2319-2341), or OPTION_INVISIBLE, which clif_getareachar_unit shows to the unit itself only
    /// (clif.cpp:4084-4086). ro_server's map-wide boss marks leave such a boss out (World/MapInstance.BossMarks.cs).
    /// </summary>
    public static bool HiddenFromPlayers(Unit target) =>
        (StatusChange.Option(target) & OptionInvisible) != 0 || HiddenFromView((false, false), target);

    private static bool HiddenFromView((bool Boss, bool Detector) senses, Unit target)
    {
        if (target is Elemental) return false; // BL_ELEM: Elemental Veil only (ElementalVeilHide)
        var (isBoss, isDetect) = senses;
        var sc = target.Sc;
        var hides = (StatusChange.Option(target) & (OptionHide | OptionCloak | OptionChasewalk)) != 0
            || sc.Has(Skills.RangerSc.Camouflage) || sc.Has(Skills.MechanicSc.StealthField) || sc.Has(Skills.SummonerSc.SuHide);
        if (target is not Player tp) return hides && !isBoss && !isDetect;
        var perfect = tp.Status?.Bonus.PerfectHiding == true;
        return hides && !isBoss && (perfect || !isDetect)
            || (sc.Has(Skills.GuillotineCrossSc.CloakingExceed) || sc.Has(Skills.MechanicSc.NewMoon)) && !isBoss && (perfect || isDetect)
            || sc.Has(Skills.ShadowChaserSc.FeintBomb) && !isBoss && !isDetect;
    }

    // Ported from rathena src/map/unit.cpp:1799-1830 (commit 1c33058), GPL-3.0
    /// <summary>unit_can_move: not casting, no walk delay, no status that blocks moving (sc.cant.move), not dead (sitting and vending: see callers).</summary>
    /// <summary>SC_HIDING's NoMoveCond (status.cpp:5628-5633): hidden units cannot walk, except a player with RG_TUNNELDRIVE.</summary>
    internal static bool HidingBlocksMove(Unit unit) =>
        unit.Sc.Has(Sc.Hiding) && !(unit is Player tp && Skills.SkillTree.Check(tp, Skills.SkillIds.RG_TUNNELDRIVE) > 0)
        || Skills.RangerSkills.CamouflageBlocksMove(unit) // SC_CAMOUFLAGE's NoMoveCond (status.cpp:5610-5614)
        || Skills.ThirdJobHooks2.BlocksMove(unit) // SC_MAGNETICFIELD (status.cpp:5616-5619)
        || Skills.ClownSkills.BlocksMove(unit) // RENEWAL SC_DANCING of Moonlit (status.cpp:5636-5651)
        || Skills.PaladinSkills.BlocksMove(unit); // SC_GOSPEL's NoMoveCond (status.cpp:5588-5592)

    public static bool CanMove(Unit unit, long now) => !Skills.SageSkills.CastBlocksWalk(unit) && unit.CanMoveTick <= now && unit.Sc.CantMove == 0 && !HidingBlocksMove(unit) && !unit.IsDead
        && !(unit is Player bp && (ScriptUnits.BlockOf(bp) & ScriptUnits.PcBlockMove) != 0); // PCBLOCK_MOVE (unit.cpp:1819)

    public static StatusData StatusOf(Unit u) => u switch
    {
        Player p => p.Status,
        Mob m => m.Status,
        Companion c => c.Status,
        Npc n => n.NpcStatus ?? new StatusData(), // status_calc_npc (npcskill)
        _ => new StatusData(),
    };

    public static int Hp(Unit u) => u switch { Player p => p.Character.Hp, Mob m => m.Hp, Companion c => c.Hp, _ => 0 };
    public static int MaxHp(Unit u) => u switch { Player p => p.Character.MaxHp, Mob m => m.MaxHp, Companion c => c.MaxHp, _ => 0 };

    public static BattleUnit Side(Unit u) => u switch
    {
        Player p => BattleUnits.Of(p, p.TargetCount),
        Mob m => BattleUnit.Of(m),
        Companion c => BattleUnit.Of(c),
        Npc n => ScriptUnits.BattleUnitOf(n), // npcskill: the NPC casts
        Skills.SkillUnitBl su => Skills.SkillUnitBlocks.Side(su), // dummy_status
        _ => throw new ArgumentException($"{u.GetType().Name} cannot fight", nameof(u)),
    };

    internal static int BlTypeBits(Unit u) => u switch { Player => (int)BlType.Pc, Mob => (int)BlType.Mob, Companion c => (int)c.BlType, _ => 0 };

    // ---- unit_data helpers ----

    // Ported from rathena src/map/unit.cpp:2782-2800 (commit 1c33058), GPL-3.0
    /// <summary>unit_set_target; target_count is not kept but asked for (Unit.TargetCount).</summary>
    public static void SetTarget(MapInstance map, Unit unit, int targetId)
    {
        unit.Target = targetId;
        map.TargetChanged(unit);
    }

    // Ported from rathena src/map/unit.cpp:2826-2842 (commit 1c33058), GPL-3.0
    /// <summary>unit_stop_attack: clear the target and the attack timer.</summary>
    public static void StopAttack(MapInstance map, Unit unit)
    {
        SetTarget(map, unit, 0);
        unit.AttackTimer?.Cancel();
        unit.AttackTimer = null;
    }

    // Ported from rathena src/map/clif.cpp:12580-12584 (commit 1c33058), GPL-3.0
    /// <summary>CZ_CANCEL_LOCKON (clif_parse_StopAttack): stop the attack and the continuous attack.</summary>
    public static void StopAttackRequest(MapInstance map, Player sd)
    {
        StopAttack(map, sd);
        sd.AttackContinue = false;
    }

    // Ported from rathena src/map/unit.cpp:2874-2890 (commit 1c33058), GPL-3.0
    /// <summary>unit_unattackable.</summary>
    public static void Unattackable(MapInstance map, Unit unit)
    {
        unit.AttackContinue = false;
        unit.StepAttack = false;
        unit.TargetTo = 0;
        SetTarget(map, unit, 0);
        if (unit is Mob md) MobAi.UnlockTarget(map, md, map.Now);
    }

    /// <summary>unit_stop_walking with e_unit_stop_walking flags.</summary>
    public static void StopWalking(MapInstance map, Unit unit, StopFlag flag)
    {
        if ((flag & StopFlag.ReleaseTarget) != 0) unit.TargetTo = 0;
        if ((flag & StopFlag.ForceStop) == 0 && !unit.IsWalking) return;
        map.StopWalking(unit, sendStop: (flag & StopFlag.FixPos) != 0, moveFullCell: (flag & StopFlag.MoveFullCell) != 0);
        // unit.cpp:1749-1752: a running unit stops running (damage while running also ends here, unit.cpp:2026-2030)
        if (Skills.RangerSkills.RunningLevel(unit) > 0)
        {
            StatusChange.End(map, unit, Skills.TaekwonSc.Run);
            StatusChange.End(map, unit, Skills.RangerSc.WugDash);
        }
    }

    /// <summary>clif_fixpos: ZC_STOPMOVE to the area, the unit included, then a disguised player's copy (clif.cpp:2204-2218).</summary>
    public static void FixPos(MapInstance map, Unit unit)
    {
        var p = new ZcStopmove { Aid = (uint)unit.Id, X = (ushort)unit.X, Y = (ushort)unit.Y };
        map.SendArea(unit.X, unit.Y, p);
        Disguise.SendCopy(unit, p, c => c.Aid = Disguise.SelfId(unit));
    }

    // Ported from rathena src/map/unit.cpp:1869-1980 (commit 1c33058), GPL-3.0
    /// <summary>unit_set_attackdelay(DELAY_EVENT_ATTACK) and mob_set_delay (mob.cpp:4544-4553).</summary>
    /// <summary>e_delay_event (unit.hpp): what unit_set_attackdelay is called for.</summary>
    public enum DelayEvent { Attack, CastBegin, CastEnd, CastCancel }

    public static void SetAttackDelay(MapInstance map, Unit unit, long tick, DelayEvent ev = DelayEvent.Attack)
    {
        var s = StatusOf(unit);
        long attackDelay = 0, actDelay = 0;
        // unit.cpp:1880-1950: a player gets no delay at cast end; a monster none at cast begin, and the attack
        // delay at cast end; a homunculus or mercenary gets only the attack's delay (its cast-begin act delay is not ported)
        if (ev is DelayEvent.CastEnd or DelayEvent.CastCancel && unit is not Mob) return;
        if (ev == DelayEvent.CastBegin && unit is Mob) return;
        if (ev != DelayEvent.Attack && unit is Companion) return;
        switch (unit)
        {
            case Player:
                attackDelay = s.Adelay;
                // unit.cpp:1896: act_delay = amotion + pc_maxaspd / AMOTION_DIVIDER_PC, with the job's own limit (review M7)
                actDelay = s.Amotion + (map.Data is { } md0 && unit is Player pl
                    ? StatusCalcPort.PcMaxAspd(md0.Jobs.Get(pl.Character.Class), md0.Jobs, Conf(map))
                    : Conf(map).Get("max_aspd", (2000 - 193 * 10) * 2)) / AmotionDividerPc;
                break;
            case Mob md:
                attackDelay = s.Adelay;
                // mob_set_delay (mob.cpp:4544-4553): the AI is inactive for its attack motion after attacking or
                // finishing a cast (unless monster_ai&0x2000); cast end and cast cancel set the skill delays
                if ((Conf(map).Get("monster_ai", 0) & 0x2000) == 0 && ev != DelayEvent.CastCancel)
                    md.NextThinkTime = Math.Max(tick + s.Amotion, md.NextThinkTime);
                if (ev is DelayEvent.CastEnd or DelayEvent.CastCancel) MobSkills.Delay(map, md, tick);
                break;
            case Companion: // unit.cpp:1916-1950 BL_HOM / BL_MER, DELAY_EVENT_ATTACK
                attackDelay = s.Adelay;
                break;
        }
        if (attackDelay > 0) unit.AttackableTime = Math.Max(tick + attackDelay, unit.AttackableTime);
        if (actDelay > 0) unit.CanActTick = Math.Max(tick + actDelay, unit.CanActTick);
    }

    // Ported from rathena src/map/unit.cpp:2003-2060 (commit 1c33058), GPL-3.0
    /// <summary>unit_set_walkdelay. type 0: damage, 1: skill.</summary>
    public static bool SetWalkDelay(MapInstance map, Unit unit, long tick, long delay, int type)
    {
        if (delay <= 0) return false;
        if (type != 0)
        {
            if (unit is Mob m && (m.Mode & MobMode.StatusImmune) != 0) return false;
            if (unit.CanMoveTick - (tick + delay) > 0) return false;
        }
        else
        {
            if (unit is Mob { CanEscape: true }) return false; // a monster that needs to escape is not stopped (unit.cpp:2019-2024)
            // Trapped or legacy walk delay system disabled: stop on the closest cell center
            if (!CanMove(unit, tick) || (BlTypeBits(unit) & Conf(map).Get("damage_walk_delay", 0)) == 0)
            {
                StopWalking(map, unit, StopFlag.MoveFullCell);
                return false;
            }
            if (unit.CanMoveTick - (tick - delay) > 0) return false;
        }
        unit.CanMoveTick = tick + delay;
        if (unit.IsWalking)
        {
            if (delay == 1) StopWalking(map, unit, StopFlag.None);
            else if (Skills.RangerSkills.RunningLevel(unit) is var runLv and > 0)
            {
                // ud->state.running: resume running after it can move again (unit.cpp:2052-2054, unit_resume_running)
                map.Actor.AddTimer(unit.CanMoveTick, _ => Skills.RangerSkills.ResumeRunning(map, unit, runLv));
            }
            else
            {
                StopWalking(map, unit, StopFlag.MoveFullCell);
                if (unit.TargetTo != 0 && map.Find(unit.TargetTo) is { } t)
                {
                    var id = t.Id;
                    map.Actor.AddTimer(unit.CanMoveTick + 1, _ =>
                    {
                        if (!unit.IsWalking && unit.TargetTo == id && map.Find(id) is { } tbl && CanMove(unit, map.Now))
                            map.WalkToBl(unit, tbl, unit.ChaseRange, (unit.WalkEasy ? 1 : 0) | (unit.AttackContinue ? 2 : 0));
                    });
                }
            }
        }
        return true;
    }

    // Ported from rathena src/map/unit.cpp:113-174 (commit 1c33058), GPL-3.0
    /// <summary>
    /// unit_update_chase: attack when the chase target is in range, drop it when out of sight, else
    /// re-plan the chase path (fullcheck). True when the current walk was replaced or stopped.
    /// </summary>
    public static bool UpdateChase(MapInstance map, Unit unit, bool fullcheck)
    {
        var tbl = unit.TargetTo != 0 ? Skills.SkillUnitBlocks.FindTarget(map, unit.TargetTo) : null; // map_id2bl: skill units too
        var tbm = tbl is null ? null : map;
        // map_id2bl also finds a target on another map or between maps (it left by a warp; Units/MobWarp.cs)
        if (tbl is null && unit.TargetTo != 0 && Units.MobWarp.FindTarget(map, unit.TargetTo) is ({ } far, var farMap)) (tbl, tbm) = (far, farMap);
        var tick = map.Now;
        // reached destination, start attacking; not a floor item (tbl->type != BL_ITEM, unit.cpp:124): a looter is not
        // stopped in place, it loots on the cell (mob.cpp:2077-2079)
        if (tbl is not null && tbl is not Items.FloorItem && tbm == map && unit.PathPos > 0 && CheckDistance(unit, tbl, unit.ChaseRange))
        {
            var stop = StopFlag.FixPos | StopFlag.ReleaseTarget;
            if (unit.AttackContinue) stop = UnitAttack(map, unit, tbl.Id, 1);
            if (stop != StopFlag.None)
            {
                StopWalking(map, unit, stop | StopFlag.ForceStop);
                return true;
            }
        }
        else if (tbl is null || (fullcheck && !CheckVisibility(unit, tbl)))
        {
            if (unit.TargetTo != 0 && unit is Mob md)
            {
                if (tbl is not null)
                {
                    var warp = Units.MobWarp.WarpChase(map, md, tbl, tbm);
                    if (warp == 1) return true; // Do warp chase
                    if (warp == 2) return false; // Continue moving to warp
                }
                // Make sure monsters properly unlock their target, but still continue movement
                MobAi.UnlockTarget(map, md, tick);
                return false;
            }
            StopWalking(map, unit, StopFlag.FixPos | StopFlag.ForceStop | StopFlag.ReleaseTarget);
            return true;
        }
        else if (fullcheck && tbm == map && unit.PathPos > 0 && unit.CanMoveTick <= tick)
        {
            if (map.WalkToBl(unit, tbl, unit.ChaseRange, (unit.WalkEasy ? 1 : 0) | (unit.AttackContinue ? 2 : 0)))
                return true;
        }
        return false;
    }

    // Ported from rathena src/map/unit.cpp:2902-2993 (commit 1c33058), GPL-3.0
    /// <summary>
    /// unit_attack: start attacking targetId. continuous&amp;1 keeps attacking, &amp;2 comes from a step action.
    /// Returns how the caller should stop walking.
    /// </summary>
    public static StopFlag UnitAttack(MapInstance map, Unit src, int targetId, int continuous)
    {
        var md = src as Mob;
        var stop = StopFlag.FixPos | StopFlag.ReleaseTarget;
        var target = Skills.SkillUnitBlocks.FindTarget(map, targetId); // map_id2bl: Ice Wall and traps are BL_SKILL blocks
        if (target is null || target.IsDead)
        {
            Unattackable(map, src);
            return stop;
        }
        if (target is not (Player or Mob or Companion or Skills.SkillUnitBl)) return stop; // NPC clicks through attacks are not ported
        if (!IsEnemy(src, target) || !CanTarget(src, target))
        {
            Unattackable(map, src);
            return stop;
        }
        src.AttackContinue = (continuous & 1) != 0;
        src.StepAttack = (continuous & 2) != 0;
        SetTarget(map, src, targetId);
        var range = StatusOf(src).Rhw.Range;
        if (continuous != 0) src.ChaseRange = range;
        if (src.AttackTimer is not null) return stop; // just change the target
        if (src.StepAction || src.StepTimer is not null) Skills.UnitSkill.StopStepAction(src); // unit.cpp:2955-2957
        // Remember the attack request from the client while walking to the next cell
        if (src is Player && src.IsWalking && !BattleCheckRange(src, target, range - 1))
        {
            src.StepAction = true;
            src.TargetTo = src.Target;
            return StopFlag.None;
        }
        var now = map.Now;
        if (src.AttackableTime > now)
            src.AttackTimer = map.Actor.AddTimer(src.AttackableTime, _ => AttackTimer(map, src));
        else
        {
            FixPos(map, src); // before the attack so the attack animation is not cancelled
            AttackTimerSub(map, src, fromTimer: false);
            stop &= ~StopFlag.FixPos;
        }
        md?.SetState(MobSkillState.Berserk);
        return stop;
    }

    // Ported from rathena src/map/unit.cpp:3354-3367 (commit 1c33058), GPL-3.0
    private static void AttackTimer(MapInstance map, Unit src)
    {
        src.AttackTimer = null;
        if (src.Map != map) return;
        if (!AttackTimerSub(map, src, fromTimer: true)) Unattackable(map, src);
    }

    // Ported from rathena src/map/unit.cpp:3187-3350 (commit 1c33058), GPL-3.0
    /// <summary>unit_attack_timer_sub: one swing if in range, else chase (monsters) or ZC_ATTACK_FAILURE_FOR_DISTANCE (players).</summary>
    private static bool AttackTimerSub(MapInstance map, Unit src, bool fromTimer)
    {
        var tick = map.Now;
        var md = src as Mob;
        // Monsters go through their AI at the end of the attack delay (mob_ai_sub_hard_attacktimer)
        if (md is not null && fromTimer) return MobAi.AttackTimer(map, md, tick);
        var target = Skills.SkillUnitBlocks.FindTarget(map, src.Target);
        if (src.Map != map || target is null || target.Map != map) return false;
        if (src.IsDead || target.IsDead || !IsEnemy(src, target) || !CanTarget(src, target)
            || !PathSearchLong(map.Cells, src.X, src.Y, target.X, target.Y)) // OFFICIAL_WALKPATH
            return false;
        if (Skills.BardSkills.Charmed(src, target)) return false; // SC_WINKCHARM (unit.cpp:3394-3395)
        if (src.Sc.CantAttack > 0 || Skills.SageSkills.CastBlocksMove(src)) return false; // unit_can_attack; casting blocks it unless SA_FREECAST (unit.cpp:3230)
        var bc = Conf(map);
        if (bc.Get("skill_delay_attack_enable", 0) == 0 && src.CanActTick > tick)
        {
            if (!fromTimer) return false; // requested attack during cast delay (clif_skill_fail is not sent)
            if (src.AttackContinue)
            {
                if (src.CanActTick > src.AttackableTime) src.AttackableTime = src.CanActTick;
                src.AttackTimer = map.Actor.AddTimer(src.AttackableTime, _ => AttackTimer(map, src));
            }
            return true;
        }
        var sstatus = StatusOf(src);
        var range = sstatus.Rhw.Range;
        if (target.IsWalking || src.StepAttack) range++; // extra range when chasing
        if (src is Player sd && !CheckDistanceClient(src, target, range))
        {
            // clif_movetoattack: the target is too far, the client walks closer
            sd.Send(new ZcAttackFailureForDistance
            {
                TargetAid = (uint)target.Id, TargetX = (short)target.X, TargetY = (short)target.Y,
                X = (short)sd.X, Y = (short)sd.Y, CurrentAttRange = (short)sd.Status.Rhw.Range,
            });
            return true;
        }
        if ((md is not null || src is Companion) && !CheckDistance(src, target, range)) // !sd: everything but players chases
        {
            map.WalkToBl(src, target, src.ChaseRange, (src.WalkEasy ? 1 : 0) | 2);
            return true;
        }
        if (!BattleCheckRange(src, target, range))
        {
            if (src.AttackContinue && src.ChaseRange > 1)
            {
                src.ChaseRange = Math.Max(1, src.ChaseRange - 2);
                return map.WalkToBl(src, target, src.ChaseRange, (src.WalkEasy ? 1 : 0) | 2);
            }
            return false;
        }
        if (!fromTimer && src is Player) FixPos(map, src);
        if (src.AttackableTime <= tick)
        {
            if (src.IsWalking) StopWalking(map, src, StopFlag.FixPos);
            if (md is not null && (md.Mode & MobMode.Assist) != 0 && tick - md.LastLinkTime >= MinMobLinkTime)
            {
                md.LastLinkTime = tick;
                LinkSearch(map, md, target.Id, tick, bc.Get("assist_range", 11));
            }
            var lv = BattleWeaponAttack(map, src, target, tick);
            if (lv == DamageLevel.None) return true;
            SetAttackDelay(map, src, tick);
            if ((BlTypeBits(src) & bc.Get("attack_walk_delay", 0)) != 0) SetWalkDelay(map, src, tick, sstatus.Amotion, 1);
        }
        if (src.AttackContinue && !src.IsDead && src.Map == map)
        {
            if (src is Player apd) PlayerIdle.Touch(apd, PlayerIdle.Attack, bc, companions: false); // unit.cpp:3334-3335: sd->idletime only
            src.AttackTimer = map.Actor.AddTimer(src.AttackableTime, _ => AttackTimer(map, src));
        }
        PreventLogout.Touch(src, PreventLogout.Trigger.Attack, map.Data?.Battle, map.Now); // unit.cpp:3340-3341
        return true;
    }

    // Ported from rathena src/map/mob.cpp:1013-1037 (commit 1c33058), GPL-3.0
    /// <summary>mob_linksearch over map_foreachinshootrange: idle monsters of the same kind join in.</summary>
    private static void LinkSearch(MapInstance map, Mob src, int targetId, long tick, int range)
    {
        foreach (var u in map.ForRange(src.X, src.Y, range, others: false)) // BL_MOB: the monster blocks only
        {
            if (u is not Mob md || md == src || !CheckDistance(src, md, range) || !BattleCheckRange(src, md, range)) continue;
            if (md.Data.Id == src.Data.Id && (md.Mode & MobMode.Assist) != 0 && tick - md.LastLinkTime >= MinMobLinkTime && md.TargetId == 0)
            {
                md.LastLinkTime = tick;
                md.TargetId = targetId;
            }
        }
    }

    // Ported from rathena src/map/battle.cpp:7133-7440 (commit 1c33058), GPL-3.0
    /// <summary>battle_weapon_attack: roll the damage, show it, apply it after the attack motion.</summary>
    public static DamageLevel BattleWeaponAttack(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src.Map is null || target.Map is null || map.Data is null) return DamageLevel.None;
        if (src is Player asd && !Skills.Ammo.CheckAttack(map, asd)) return DamageLevel.None; // battle.cpp:7161-7205 (Skills/Ammo.cs)
        // battle.cpp:7207-7209: attacking ends Cloaking unless it was started to keep it (val4&2)
        if (src.Sc.Get(Sc.Cloaking) is { } cloak && (cloak.Val4 & 2) == 0) StatusChange.End(map, src, Sc.Cloaking);
        else if (src.Sc.Get(Skills.GuillotineCrossSc.CloakingExceed) is { } cle && (cle.Val4 & 2) == 0) StatusChange.End(map, src, Skills.GuillotineCrossSc.CloakingExceed); // battle.cpp:7210-7211
        else if (src.Sc.Get(Skills.StarEmperorSc.NewMoon) is { } moon && --moon.Val2 <= 0) StatusChange.End(map, src, Skills.StarEmperorSc.NewMoon); // 7212-7213
        // Auto Counter: an attack from the front within the weapon range is blocked and answered (battle.cpp:7215-7228)
        if (target.Sc.Get(Sc.AutoCounter) is { } counter && !target.IsDead)
        {
            var dir = Skills.SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            var dist = Distance(src.X - target.X, src.Y - target.Y);
            if (dist <= 0 || ((dir - (int)target.Dir + 8) % 8 is 0 or 1 or 7 && dist <= Side(target).Status.Rhw.Range + 1))
            {
                var skillLv = counter.Val1;
                map.SendArea(target.X, target.Y, new ZcDispel { Gid = (uint)target.Id }); // clif_skillcastcancel: remove the casting bar
                ClifDamage(map, src, target, tick, StatusOf(src).Amotion, 1, 0, 1, DamageType.Normal, 0, false); // display MISS
                StatusChange.End(map, target, Sc.AutoCounter);
                Skills.SkillAttack.Attack(map, Skills.BattleFlagType.Weapon, target, target, src, Skills.SkillIds.KN_AUTOCOUNTER, skillLv, tick, 0);
                return DamageLevel.Block;
            }
        }
        // Poison React counter activates on attacks from poison-element enemies as well as normal poison attacks (battle.cpp:7230-7241)
        if ((src is not Player && StatusOf(src).DefEle == 5) || Side(src).Status.Rhw.Ele == 5) // ELE_POISON
        {
            if (target.Sc.Get(Sc.PoisonReact) is { Val4: 0 } react)
            {
                react.Val4 = 1; // the next normal attack gets a damage boost
                UnitAttack(map, target, src.Id, 0); // the target attacks back instead
                return DamageLevel.Block;
            }
        }
        // Blade Stop catches the attack, Triple Attack replaces it (battle.cpp:7244-7285, Skills/MonkSkills.cs)
        if (Skills.MonkSkills.CatchBlade(map, src, target, tick)) return DamageLevel.Block;
        if (Skills.MonkSkills.TripleAttack(map, src, target, tick) is { } triple) return triple;
        if (Skills.PaladinSkills.Sacrifice(map, src, target, tick) is { } sacrifice) return sacrifice; // SC_SACRIFICE (battle.cpp:7287-7305)
        if (Skills.NpcAttackSkills.MagicalAttackHit(map, src, target, tick) is { } magical) return magical; // SC_MAGICALATTACK (battle.cpp:7306-7310)
        Skills.TaekwonHooks.BeforeWeaponHit(map, target); // SC_KAAHI (battle.cpp:7332-7338)
        var wd = WeaponAttack.Calc(Side(src), Side(target), map.Data, new MapBattleRandom(map.Random));
        ItemVanish.AfterCalc(map, src, target, wd.Total, wd.Flag); // battle_vanish_damage in battle_calc_attack (battle.cpp:6789-6794)
        var vellumDamage = false;
        var isSpDamage = false; // wd.isspdamage
        if (src is Player vellumSd && wd.Total > 0 && ItemVanish.Vellum(map, vellumSd, target, out isSpDamage) is { } vellum)
        {
            wd = wd with { Damage1 = vellum, Damage2 = 0 }; // battle_vellum_damage (battle.cpp:7342)
            vellumDamage = true;
        }
        wd = Skills.StalkerSkills.RejectSword(map, src, target, wd, tick); // SC_REJECTSWORD (battle.cpp:5176-5194)
        RoServer.Core.Battle.StatusDamage.ItemReturn(map, wd.Total, wd.Flag, wd.Amotion, src, target, tick); // battle_calc_attack_gvg_bg (in the calc)
        RoServer.Core.Battle.StatusDamage.Reflect(map, Skills.BattleFlagType.Weapon, wd.Total, wd.Flag, wd.Amotion, src, target, 0, tick); // battle_do_reflect (in the calc)
        wd = Skills.ThirdJobHooks2.NormalAttackCalc(map, src, target, wd); // SC_SPELLFIST (battle.cpp:7348-7361)
        Skills.ThirdJobExtras.WeaponCalcCost(map, src, target); // SC_FUSION, SC_VIGOR (battle.cpp:5224-5237)
        wd = Skills.ThirdJobExtras.AfterNormalAttackCalc(Side(src), Side(target), wd, new MapBattleRandom(map.Random)); // SC_GIANTGROWTH, SC_VIGOR (battle.cpp:7362-7372)
        Skills.ThirdJobExtras.AfterNormalAttack(map, src, target); // SC_GT_ENERGYGAIN (battle.cpp:7311-7330)
        if (wd.Total > 0 && Skills.ThirdJobExtras.ReturnDamage(map, src, target, wd.Total, wd.Flag, 0, tick) is { } kept) wd = wd with { Damage1 = kept, Damage2 = 0 }; // SC_DEATHBOUND (battle.cpp:6850-6859)
        // battle.cpp:4436-4445: the boosted attack of Poison React may poison, then the status ends
        if (src.Sc.Get(Sc.PoisonReact) is { Val4: 1 } boosted)
        {
            StatusChange.Start(map, src, target, Sc.Poison, boosted.Val3 * 100, boosted.Val1, src.Id, 0, 0,
                Skills.UnitSkill.Time2(map, Skills.SkillIds.AS_POISONREACT, boosted.Val1));
            StatusChange.End(map, src, Sc.PoisonReact);
        }
        var damage = wd.Total;
        ClifDamage(map, src, target, tick, wd.Amotion, wd.Dmotion, wd.Damage1, wd.Div, wd.Type, wd.Damage2, isSpDamage);
        if (src is Player fsd) Skills.RangerSkills.ConsumeFearBreezeArrows(map, fsd); // battle.cpp:7374-7380
        if (src is Player splashSd && StatusCalcPort.BonusOf(splashSd).SplashRange is var splash and > 0 && damage > 0)
        {
            // skill_castend_damage_id(src, target, 0, 1, tick, 0): every other enemy around the target takes a weapon hit (battle.cpp:7401-7402,
            // skill.cpp:4221-4234)
            const int splashFlag = Skills.SkillFlag.BctEnemy | 1;
            Skills.SkillAttack.ForEachInRange(map, target, splash, src, splashFlag, bl =>
            {
                if (bl != target) Skills.SkillAttack.Attack(map, Skills.BattleFlagType.Weapon, src, src, bl, 0, 1, tick, Skills.SkillFlag.Level | splashFlag);
            });
        }
        Skills.ThirdJobHooks2.AfterNormalAttack(map, src, target, damage, tick); // SC_EXEEDBREAK ends (battle.cpp:7346-7347), the spirits' bolts (skill.cpp:1468-1495)
        if (src is Player csd && csd.SkillState.ArrowAtk) Skills.Ammo.Consume(map, csd, 0, 0); // consume arrow (battle.cpp:7382)
        Skills.ArchBishopSkills.DupleLight(map, src, target, damage, wd.Flag, tick); // SC_DUPLELIGHT (battle.cpp:7385-7396)
        var isNormAttacked = false;
        if (target is Mob md && md.SkillState == MobSkillState.Berserk && md.TargetId != src.Id)
            isNormAttacked = (Conf(map).Get("monster_ai", 0) & 0x4) != 0 || CheckDistance(src, target, md.Status.Rhw.Range + 1);
        if (!vellumDamage && Skills.ThirdJobExtras.ShadowForm(map, target, damage, wd.Div)) // SC__SHADOWFORM takes the hit (battle.cpp:7431-7435)
        {
            if (!target.IsDead) Skills.SkillAttack.AdditionalEffect(map, src, target, 0, 0, wd.Flag, wd.Level, tick);
            if (wd.Level > DamageLevel.Block) Skills.SkillAttack.CounterAdditionalEffect(map, src, target, 0, 0, wd.Flag, tick);
        }
        else DelayDamage(map, tick, wd.Amotion, src, target, damage, wd.Level, wd.Div, isNormAttacked, wd.Flag, isSpDamage);
        Skills.Devotion.Redirect(map, src, target, damage, wd.Amotion, wd.Dmotion, weapon: true); // battle.cpp:7438-7471
        Skills.ElementalSkills.AfterWeaponHit(map, src, target, damage, wd.Div, wd.Flag, tick); // Circle of Fire, Water Screen (battle.cpp:7472-7487)
        Skills.SageSkills.AutoSpellOnAttack(map, src, target, tick); // battle.cpp:7489-7525
        Skills.ThirdJobExtras.AfterWeaponHit(map, src, target, wd.Flag, tick); // SC__AUTOSHADOWSPELL (battle.cpp:7528-7588)
        Skills.AbyssChaserSkills.AfterWeaponHit(map, src, target, tick); // SC_ABYSSFORCEWEAPON (battle.cpp:7615-7638)
        Skills.ExpandedJobHooks.AfterWeaponHit(map, src, target, tick); // SC_AUTO_FIRING_LAUNCHER (battle.cpp:7638-7740)
        Skills.TaekwonHooks.AfterWeaponHit(map, src, target, tick); // SC_FALLINGSTAR (battle.cpp:7583-7588)
        Skills.ElementalMasterSpirits.AfterWeaponHit(map, src, target, tick); // the EM spirits' technic options (battle.cpp:7745-7755)
        if (src is Player drainSd && (wd.Flag & (int)Skills.BattleFlagType.Weapon) != 0 && src != target && damage > 0)
            ItemDrain.Apply(map, drainSd, target, wd.Damage1, wd.Damage2); // battle_drain (battle.cpp:7757-7762)
        // Poison React Envenom level 5 autocast (battle.cpp:5196-5205)
        if (wd.Total > 0 && target.Sc.Get(Sc.PoisonReact) is { } pr && map.Random.Next(100) < pr.Val3)
        {
            if (!target.IsDead) Skills.SkillAttack.Attack(map, Skills.BattleFlagType.Weapon, target, target, src, Skills.SkillIds.TF_POISON, 5, tick, 0);
            if (--pr.Val2 <= 0) StatusChange.End(map, target, Sc.PoisonReact); // reduced even if the autocast fails
        }
        return wd.Level;
    }

    // Ported from rathena src/map/clif.cpp:5235-5320 and clif_calc_delay 5143-5172 (commit 1c33058), GPL-3.0
    /// <summary>clif_damage: ZC_NOTIFY_ACT (0x08c8) to everyone who sees the target.</summary>
    public static void ClifDamage(MapInstance map, Unit src, Unit dst, long tick, int sdelay, int ddelay, long sdamage, int div,
        DamageType type, long sdamage2, bool spDamage)
    {
        var damage = (int)Math.Clamp(sdamage, int.MinValue, int.MaxValue);
        var damage2 = (int)Math.Clamp(sdamage2, int.MinValue, int.MaxValue);
        type = CalcDelay(map, dst, type, div, (long)damage + damage2, tick);
        ZcNotifyAct Act(int srcId, int dstId, int d1, int d2) => new()
        {
            SrcId = srcId, TargetId = dstId, ServerTick = (int)tick, SrcSpeed = sdelay, DmgSpeed = ddelay,
            Damage = d1, IsSpDamage = (sbyte)(spDamage ? 1 : 0), Div = (ushort)div, Type = (byte)type, Damage2 = d2,
        };
        var targetId = dst.Id;
        if (dst is Player { Disguise: not 0 } ddp)
        {
            // clif.cpp:5291-5294: AREA_WOS, then the target's copy (-id) to it
            map.SendArea(dst.X, dst.Y, Act(src.Id, dst.Id, damage, damage2), dst);
            targetId = (int)Disguise.SelfId(dst);
            ddp.Send(Act(src.Id, targetId, damage, damage2));
        }
        else map.SendArea(dst.X, dst.Y, Act(src.Id, dst.Id, damage, damage2));
        if (src is Player { Disguise: not 0 } dsp) // clif.cpp:5298-5305: the attacker's copy, damage shown as -1
            dsp.Send(Act((int)Disguise.SelfId(src), targetId, damage > 0 ? -1 : damage, damage2 > 0 ? -1 : damage2));
        if (src == dst) // clif.cpp:5307-5308: unit_setdir(&src, unit_getdir(&src)) (unit.cpp:1247-1269)
        {
            if (src is Player sp)
            {
                sp.HeadDir = 0; // DIR_NORTH
                sp.Character.BodyDirection = (short)sp.Dir;
            }
            map.SendArea(src.X, src.Y, new ZcChangeDirection { SrcId = (uint)src.Id, HeadDir = (ushort)src.HeadDir, Dir = (byte)src.Dir });
            if (src is Player { Disguise: not 0 } cdp) // clif_changed_dir: the copy with head 0 (clif.cpp:11595-11600)
                cdp.Send(new ZcChangeDirection { SrcId = Disguise.SelfId(src), HeadDir = 0, Dir = (byte)src.Dir });
        }
    }

    private static DamageType CalcDelay(MapInstance map, Unit bl, DamageType type, int div, long damage, long tick)
    {
        if (damage < 1 || !IsEndure(map, bl, tick, visible: true)) return type;
        if (div > 1 && type == DamageType.Single) type = DamageType.MultiHit;
        else if (div < 2 && type == DamageType.MultiHit) type = DamageType.Single;
        return type switch
        {
            DamageType.Endure or DamageType.MultiHitEndure or DamageType.SplashEndure => type,
            DamageType.Normal or DamageType.Critical or DamageType.Single or DamageType.MultiHitCritical => DamageType.Endure,
            DamageType.MultiHit => DamageType.MultiHitEndure,
            DamageType.Splash => DamageType.SplashEndure,
            _ => type,
        };
    }

    // Ported from rathena src/map/status.cpp:9311-9346 (commit 1c33058), GPL-3.0
    /// <summary>status_isendure: infinite_endure units, and (not visible) Renewal boss monsters.</summary>
    public static bool IsEndure(MapInstance map, Unit bl, long tick, bool visible)
    {
        if ((Conf(map).Get("infinite_endure", 0) & BlTypeBits(bl)) != 0) return true;
        // bNoWalkDelay, unless the map does not allow SC_ENDURE (status.cpp:9317-9323)
        if (bl is Player ep && StatusCalcPort.BonusOf(ep).NoWalkDelay && Status.StatusDisabled.EndureAllowed(ep)) return true;
        if (bl.EndureTick > tick) return true; // status.cpp:9325-9326
        if (bl.Sc.Has(Sc.Endure)) return true; // status.cpp:9331 SC_ENDURE
        // status.cpp:9334-9336: a runner is not stopped by damage, and no Endure is shown
        if (!visible && (bl.Sc.Has(Skills.TaekwonSc.Run) || bl.Sc.Has(Skills.RangerSc.WugDash))) return true;
        if (!visible && bl is Mob m && m.Data.Class == MobClass.Boss) return true;
        return false;
    }

    // Ported from rathena src/map/battle.cpp:274-301 (commit 1c33058), GPL-3.0
    /// <summary>battle_calc_walkdelay: the flinch time (dmotion, rated) of a hit.</summary>
    public static long CalcWalkDelay(MapInstance map, Unit bl, long damage, int div)
    {
        if (damage < 1 || div == 0) return 0;
        long delay = StatusOf(bl).Dmotion;
        if (div > 1)
        {
            if (div > 10) div = 2;
            delay += Conf(map).Get("multihit_delay", 80) * (div - 1);
        }
        var rate = bl is Player ? Conf(map).Get("pc_damage_walk_delay_rate", 20) : Conf(map).Get("damage_walk_delay_rate", 100);
        delay = delay * rate / 100;
        return delay > 0 ? delay : 1;
    }

    // Ported from rathena src/map/battle.cpp:414-490 and battle_delay_damage_sub 384-412 (commit 1c33058), GPL-3.0
    /// <summary>battle_delay_damage: the damage lands after the attack motion (at most 1 s for non-players).</summary>
    public static void DelayDamage(MapInstance map, long tick, int amotion, Unit src, Unit target, long damage, DamageLevel dmgLv,
        int div, bool isNormAttacked, int attackType = 0x11, bool isSpDamage = false)
    {
        Skills.Devotion.Absorb(map, target, 0, ref damage, ref dmgLv); // battle.cpp:433-452
        var bc = Conf(map);
        if (bc.Get("delay_battle_damage", 1) == 0) amotion = 1;
        else if (src is not Player && amotion > 1000) amotion = 1000;
        if (amotion <= 1)
        {
            if (isSpDamage) { ItemVanish.SpDamage(target, damage); return; } // battle_damage: SP damage only zaps SP (battle.cpp:323-325)
            // battle.cpp:470-473 calls battle_damage without is_norm_attacked (review M10)
            if (dmgLv > DamageLevel.Block && !target.IsDead) LogTanked(src, target, damage);
            BattleDamage(map, src, target, damage, div, dmgLv, tick, attackType: attackType);
            if (!target.IsDead) Skills.SkillAttack.AdditionalEffect(map, src, target, 0, 0, attackType, dmgLv, tick);
            if (dmgLv > DamageLevel.Block) Skills.SkillAttack.CounterAdditionalEffect(map, src, target, 0, 0, attackType, tick); // battle.cpp:341-342
            return;
        }
        var distance = Distance(src, target) + (bc.Get("snap_dodge", 0) != 0 ? 10 : AreaSize);
        map.Actor.AddTimer(tick + amotion, now =>
        {
            if (target.Map != map || target.IsDead) return;
            // battle.cpp:389-395: the attacker only has to exist (map_id2bl) on the target's map. A monster with
            // spawn data that died meanwhile is still in id_db with its last map and cell (mob_dead ->
            // unit_remove_map, unit.cpp:3580), so its swing still lands (review I12). Here a dead monster has no
            // Map until it respawns on the same map; summoned monsters (no spawn) are freed and miss, as in rathena.
            var srcHere = src.Map == map || src is Mob { Spawn: not null, Map: null };
            if (srcHere && !WarpInvincibility.Active(target) && CheckDistance(src, target, distance)) // you have not teleported away (battle.cpp:392-394)
            {
                if (isSpDamage) { ItemVanish.SpDamage(target, damage); return; } // battle.cpp:323-325
                if (dmgLv > DamageLevel.Block) LogTanked(src, target, damage);
                BattleDamage(map, src, target, damage, div, dmgLv, now, isNormAttacked, attackType);
                // battle_delay_damage_sub: skill_additional_effect of the normal attack
                if (!target.IsDead) Skills.SkillAttack.AdditionalEffect(map, src, target, 0, 0, attackType, dmgLv, now);
                if (dmgLv > DamageLevel.Block) Skills.SkillAttack.CounterAdditionalEffect(map, src, target, 0, 0, attackType, now); // battle.cpp:341-342
            }
        });
    }

    // Ported from rathena src/map/status.cpp:1669-1672 and mob.cpp:2684-2733 (commit 1c33058), GPL-3.0
    /// <summary>
    /// status_damage: a monster's normal attack (skill_id 0) is logged in the monster's own dmglog as tanked
    /// damage of the player (or the owner of the homunculus / mercenary) it hit; it counts as an exp tap and
    /// for the MVP (mob.cpp:2915-2923). Review M8. Called only from DelayDamage (normal attacks).
    /// </summary>
    private static void LogTanked(Unit? src, Unit target, long damage)
    {
        if (src is not Mob sm) return;
        var dhp = Math.Clamp(damage, int.MinValue, int.MaxValue);
        switch (target)
        {
            case Player p: sm.LogDamage(p.CharId, 0, 0, dhp); break;
            case Homunculus h: sm.LogDamage(h.Owner.CharId, 0, MobDamageLogEntry.FlagHomun, dhp); break;
            case Companion c: sm.LogDamage(c.Owner.CharId, 0, 0, dhp); break;
        }
    }

    // Ported from rathena src/map/battle.cpp:320-365 (commit 1c33058), GPL-3.0
    /// <summary>battle_damage: apply the HP loss and schedule the monster's "attacked" reaction after the flinch.</summary>
    public static void BattleDamage(MapInstance map, Unit? src, Unit target, long damage, int div, DamageLevel dmgLv, long tick,
        bool isNormAttacked = false, int attackType = 0, int skillId = 0)
    {
        var delay = CalcWalkDelay(map, target, damage, div);
        // Coma attack (battle.cpp:335-336); attackType 0 is battle_fix_damage (reflections, Pressure), which never checks it
        if (attackType != 0 && src is Player csd && CheckComa(map, csd, target, attackType)) ComaDamage(map, src, target, damage, delay);
        else if (dmgLv > DamageLevel.Block) StatusDamage(map, src, target, damage, delay);
        if (src is not null && target is Mob md && dmgLv > DamageLevel.Block)
        {
            // battle.cpp:345-354: the monster skill conditions the hit triggers (Units/MobSkills.cs)
            if (src != target && !md.IsDead && md.Hp > 0) MobSkills.OnDamaged(map, md, src, tick, attackType, skillId, damage);
            var srcId = src.Id;
            map.Actor.AddTimer(tick + delay, now => MobAi.SetAttackedId(map, md, srcId, now, isNormAttacked));
        }
    }

    /// <summary>
    /// battle_check_coma: the bComa* / bWeaponComa* bonuses of the attacker give a chance per 10000 to drop the target to
    /// 1 HP and 1 SP; never against a GvG (RC2_GVG) or battleground monster, the race and element parts not against
    /// status-immune targets.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:6920-6942 (commit 1c33058), GPL-3.0
    public static bool CheckComa(MapInstance map, Player sd, Unit target, int attackType)
    {
        var b = sd.Status.Bonus;
        if (!b.BonusComa) return false;
        if (target is Mob dmd && (dmd.Data.Race2.Contains(Rc2Gvg) || dmd.Data.Class == MobClass.Battlefield)) return false;
        var t = Side(target);
        var cls = target is Mob cm ? (int)cm.Data.Class : 0;
        var immune = (t.Mode & (uint)MobMode.StatusImmune) != 0;
        var rate = At(b.ComaClass, cls) + At(b.ComaClass, BonusDims.ClassAll);
        if (!immune) rate += At(b.ComaRace, t.Race) + At(b.ComaRace, BonusDims.RcAll);
        if ((attackType & (int)Skills.BattleFlagType.Weapon) != 0)
        {
            rate += At(b.WeaponComaClass, cls) + At(b.WeaponComaClass, BonusDims.ClassAll);
            if (!immune)
            {
                rate += At(b.WeaponComaEle, t.DefElement) + At(b.WeaponComaEle, BonusDims.EleAll);
                rate += At(b.WeaponComaRace, t.Race) + At(b.WeaponComaRace, BonusDims.RcAll);
            }
        }
        return rate > 0 && map.Random.Next(10000) < rate; // rnd_chance(rate, 10000)
    }

    private const int Rc2Gvg = 7; // e_race2 RC2_GVG (map.hpp:350)

    private static int At(int[] a, int i) => i >= 0 && i < a.Length ? a[i] : 0;

    /// <summary>status_damage flag 16 (status.cpp:1625-1638): logged as the hit, but HP and SP are set to 1.</summary>
    private static void ComaDamage(MapInstance map, Unit? src, Unit target, long damage, long delay)
    {
        var hp = Hp(target);
        StatusDamage(map, src, target, Math.Min(damage, Math.Max(0, hp - 1)), delay);
        if (target.IsDead) return;
        switch (target)
        {
            case Player p:
                p.Character.Hp = 1;
                p.Character.Sp = 1;
                EnterSequence.Par(p, Sp.Hp, 1);
                EnterSequence.Par(p, Sp.Sp_, 1);
                break;
            case Mob m:
                m.Hp = 1;
                break;
        }
    }

    // Ported from rathena src/map/status.cpp:1492-1790 (commit 1c33058), GPL-3.0
    /// <summary>
    /// status_damage for HP: lower HP, notify, flinch, and handle death. mobDeadType is mob_dead's type
    /// (3 = no drops and no exp, what status_kill passes through flag&amp;4).
    /// </summary>
    public static int StatusDamage(MapInstance map, Unit? src, Unit target, long dhp, long walkdelay, int mobDeadType = 0)
    {
        if (target is Skills.SkillUnitBl su) return Skills.SkillUnitBlocks.Damage(map, src, su, dhp); // status.cpp:1522-1526
        var hp = (int)Math.Clamp(dhp, int.MinValue, int.MaxValue);
        if (hp < 0) hp = 0; // absorbed damage heals; not used by normal attacks
        var cur = Hp(target);
        var wasDead = cur == 0;
        if (hp >= cur) hp = cur;
        // invincible.nodamage (conf/battle/skill.conf, default no): SC_INVINCIBLE takes 1 HP a hit; the log keeps dhp (status.cpp:1556-1557)
        if (hp != 0 && src is not null && Skills.NpcStatusSkills.Invincible(target) && Conf(map).Get("invincible.nodamage", 0) != 0) hp = 1;
        var tick = map.Now;
        if (src is not null) target.DmgTick = tick;
        dhp = Math.Clamp(dhp, int.MinValue, int.MaxValue); // exp_calc_type 0: the full damage is logged
        switch (target)
        {
            case Player p:
                if (hp > 0 && src is not null) ScriptUnits.AbortProgress(p); // pc_damage: clif_progressbar_abort, not for poison and the like (pc.cpp:9689-9698)
                p.Character.Hp -= hp;
                if (hp != 0) EnterSequence.Par(p, Sp.Hp, p.Character.Hp); // pc_damage: clif_updatestatus(SP_HP)
                if (hp != 0 && src is not null) Sitting.Hit(map, p); // pc_damage (pc.cpp:9692-9695)
                if (hp != 0 && src is not null) PreventLogout.Touch(p, PreventLogout.Trigger.Damage, map.Data?.Battle, tick); // pc_damage (pc.cpp:9686-9707: only with HP lost and a src)
                break;
            case Mob m:
                m.Hp -= hp;
                MobDamage(map, m, src, (int)dhp);
                break;
            case Homunculus hd: // status.cpp:1658 hom_heal
                hd.Hp -= hp;
                HomunculusPort.Heal(hd, hp != 0, false);
                break;
            case Mercenary mer: // status.cpp:1661 mercenary_heal
                mer.Hp -= hp;
                MercenaryPort.Heal(mer, hp != 0, false, tick);
                break;
            case Elemental ele: // status.cpp:1664 elemental_heal
                ele.Hp -= hp;
                ElementalPort.Heal(ele, hp != 0, false);
                break;
        }
        if (src is not null) StatusChange.OnDamaged(map, src, target); // status.cpp:1559-1612 (src null: passive damage, flag&1)
        if (hp > 0 && Hp(target) > 0) Skills.ThirdJobExtras.AfterDamage(map, target); // SC_RAISINGDRAGON (status.cpp:1643-1644)
        if (hp > 0 && Hp(target) > 0) Skills.MinstrelSkills.AfterDamage(map, target); // SC_SATURDAYNIGHTFEVER (status.cpp:1645-1646)
        if (hp > 0 && Hp(target) > 0) Skills.LordKnightSkills.AfterDamage(map, target); // SC_BERSERK (status.cpp:1641-1642)
        // Stop walking when attacked in disguise to prevent walk-delay bug (status.cpp:1674-1676)
        if (src is not null && target is Player { Disguise: not 0 }) StopWalking(map, target, StopFlag.FixPos);
        if (Hp(target) > 0 || wasDead)
        {
            if (walkdelay > 0 && !IsEndure(map, target, tick, visible: false))
                SetWalkDelay(map, target, tick, walkdelay, 0);
            return hp;
        }
        if (target is Player angelSd && DeathRevive.GuardianAngel(map, angelSd)) return hp; // pc_dead returned 0: death cancelled
        var revive = DeathRevive.Pending(map, target); // SC_KAIZEL / SC_ULTIMATE_S, read before the statuses are cleared
        // mob_dead's dead skill (mob.cpp:2961-2965) runs before status_change_clear (status.cpp:1694, 1729); not when
        // killed by a script or command
        if (target is Mob dsm && src is not null) MobSkills.DeadSkill(map, dsm, tick);
        StatusChange.OnDead(map, target); // status.cpp:1705-1768: units, status_change_clear(target, 0), cast cancel
        switch (target)
        {
            case Player p:
                PcDead(map, p, src);
                if (revive is { } r) { DeathRevive.Apply(map, p, src, r); break; } // status.cpp:1722-1750 (Battle/DeathRevive.cs)
                StopAttack(map, p);
                StopWalking(map, p, StopFlag.FixPos | StopFlag.ReleaseTarget);
                // clif_clearunit_area(CLR_DEAD): AREA, so the dead player sees it too
                map.SendArea(p.X, p.Y, new ZcNotifyVanish { Gid = (uint)p.Id, Type = (byte)VanishType.Dead });
                map.World?.Battlegrounds.Died(p); // status.cpp:1779-1784: the battleground team's death event
                // status.cpp:1775-1786: npc_script_event(NPCE_DIE) runs last
                map.RaiseEvent(new GameApi.PlayerDied(p.CharId, map.Name, p.X, p.Y, src?.Id ?? 0));
                break;
            case Mob m:
                MobDead(map, m, src, mobDeadType, revive);
                if (revive is { } mr) DeathRevive.MonsterRevived(map, m, src, mr); // status.cpp:1720-1757 (Battle/DeathRevive.cs)
                break;
            case Homunculus hd: // status.cpp:1695 hom_dead, then unit_remove_map(CLR_DEAD)
                HomunculusPort.Dead(map, hd);
                break;
            case Mercenary mer: // status.cpp:1696 mercenary_dead
                MercenaryPort.Dead(map, mer, map.Data);
                break;
            case Elemental ele: // status.cpp:1697 elemental_dead
                ElementalPort.Dead(map, ele);
                break;
        }
        return hp;
    }

    // Ported from rathena src/map/mob.cpp:2774-2808 (commit 1c33058), GPL-3.0
    /// <summary>mob_damage: log the damage and show the HP bar to everyone in the log who is close.</summary>
    public static void MobDamage(MapInstance map, Mob md, Unit? src, int damage)
    {
        if (src is Player sp) md.LogDamage(sp.CharId, damage);
        else if (MobSummons.LogOwner(map, src) is { } summoner) md.LogDamage(summoner.CharId, damage); // mob.cpp:2712-2721
        else if (src is Companion cs) md.LogDamage(cs.Owner.CharId, damage, cs is Homunculus ? MobDamageLogEntry.FlagHomun : 0); // mob.cpp:2692-2706
        if (Conf(map).Get("monster_hp_bars_info", 1) == 0) return;
        MobSummons.SummonHpBar(map, md); // AI_ABR / AI_BIONIC: clif_summon_hp_bar to the master (mob.cpp:2786-2788)
        var bar = new ZcHpInfo { Gid = (uint)md.Id, Hp = md.Hp, MaxHp = md.MaxHp };
        foreach (var e in md.DamageLog)
            if (PlayerByChar(map, e.CharId) is { } p && CheckDistance(md, p, AreaSize)) p.Send(bar);
    }

    private static Player? PlayerByChar(MapInstance map, int charId) => map.PlayerByChar(charId);

    // Ported from rathena src/map/mob.cpp:2934-3653 (commit 1c33058), GPL-3.0
    /// <summary>
    /// mob_dead plus the BL_MOB part of unit_remove_map: rewards (Items/MobRewards.cs), the dead vanish
    /// 250 ms later (clif_clearunit_delayed), the respawn timer, and off the map at once.
    /// </summary>
    /// <remarks>type is mob_dead's: 1 no drops, 2 no exp; only 0 and 3 (status_kill) are used, 3 skips the rewards.</remarks>
    /// <remarks>revive: Kaizel, Ultimate Sacrifice or SC_REBIRTH bring it back (mob_dead's rebirth, mob.cpp:3544): the
    /// rewards still go out, the final-kill part, the vanish, the respawn and the removal do not.</remarks>
    public static void MobDead(MapInstance map, Mob md, Unit? src, int type = 0, DeathRevive.Revive? revive = null)
    {
        var rebirth = revive is not null;
        var tick = map.Now;
        md.Hp = 0;
        md.IsDead = true;
        md.SetState(MobSkillState.Dead);
        map.World?.Guilds.GuardianDead(map, md); // mob.cpp:2958-2959 (Social/GuildService.Guardians.cs)
        // Damage log entries of players on this map (offline players and other maps are skipped).
        var log = new List<(Player Player, long Damage)>();
        var tanked = new List<long>(); // dmg_tanked of each log entry, for the MVP (review M8)
        var flags = new List<int>(); // s_dmglog::flag (MDLF_NORMAL / MDLF_HOMUN), for homkillonly (mob.cpp:3066)
        foreach (var e in md.DamageLog)
            if (PlayerByChar(map, e.CharId) is { } p && (e.Flag != MobDamageLogEntry.FlagHomun || p.Homun is { IsActive: true })) // mob.cpp:3012-3019
            {
                log.Add((p, e.Damage));
                tanked.Add(e.DamageTanked);
                flags.Add(e.Flag);
            }
        var (summonNoExp, summonDrops) = MobSummons.RewardRule(map, md); // mob.cpp:3081, 3250-3255: player summons give no exp
        if (map.Data is { } data && (type & 3) != 3 && (summonDrops || !summonNoExp))
            MobRewards.Distribute(map, md.Data, md.Level, md.X, md.Y, summonNoExp ? [] : log, data, src as Player,
                new MapBattleRandom(map.Random), summonNoExp ? [] : tanked, DeathRevive.SelfDamage(md), DeathRevive.Reborn(md),
                MobSkills.Looted(md), md.SpecialSize, summonNoExp ? [] : flags); // mob.cpp:3233-3249: the looted items drop with the rest
        else if (map.Data is { } ldata) // the looted items with loot priority and autoloot, then "Loot MUST drop!" (mob.cpp:3233-3249, 3431-3435)
            MobRewards.DropLooted(map, ldata, md.Data, md.X, md.Y, log, src as Player, DeathRevive.SelfDamage(md), MobSkills.Looted(md), flags,
                new MapBattleRandom(map.Random));
        if (md.CanSummon) MobSkills.DeleteSlaves(map, md); // mob.cpp:3616-3620, also for a monster that revives
        if (rebirth) return; // mob.cpp:3545-3651: only the final kill runs the events, the vanish and the respawn
        DeathRevive.Forget(md);
        // mob.cpp:3546-3589: the master of a killing homunculus or mercenary; mercenary_kills for the master's or mercenary's kills
        if ((src as Player ?? (src as Companion)?.Owner) is { Merc: { } killMerc } killOwner && src is Player or Mercenary
            && md.Data.Level >= killOwner.Character.BaseLevel / 2)
            MercenaryPort.Kills(killMerc, tick);
        // mob.cpp:3592-3609: the monster's event label (npc_event / npc_event_do), else NPCE_KILLNPC for first_sd
        // (the player with loot priority). The script host runs the label (Monster.Died).
        // mob.cpp:3575-3578: the killer, or the master of a killing pet / homunculus / mercenary, and its party around
        if ((src as Player ?? (src as Companion)?.Owner ?? (src as Pet)?.Master) is { } missionSd) Skills.TaekwonSkills.MissionKill(map, missionSd, md); // TK_MISSION (mob.cpp:3557-3573)
        if ((src as Player ?? (src as Companion)?.Owner ?? (src as Pet)?.Master) is { } questSd) Quests.QuestPort.UpdateObjectiveForKill(map, questSd, md);
        // mob.cpp:3546-3585: AG_BATTLE for the killer or the master of a killing pet / homunculus / mercenary (Achievements/)
        if ((src as Player ?? (src as Companion)?.Owner ?? (src as Pet)?.Master) is { } achSd)
            map.World?.Achievements.MobKilled(map, achSd, md.Data.Id, md.X, md.Y);
        var firstSd = LootPriority(map, log, src as Player);
        if (md.NpcEvent.Length > 0 && !md.NpcKillMonster)
        {
            var sd = src as Player;
            var target = sd is not null && Conf(map).Get("mob_npc_event_type", 1) != 0 ? sd : firstSd;
            if (target is null) map.MonsterEventsWithoutPlayer++; // npc_event_do: runs on the NPC event actor
            map.RaiseEvent(new GameApi.MonsterEventDied(md.NpcEvent, target?.CharId ?? 0, sd?.Id ?? 0, md.Data.Id, md.Id, map.Name));
        }
        else if (firstSd is not null && !md.NpcKillMonster)
            map.RaiseEvent(new GameApi.PlayerKilledMonster(firstSd.CharId, md.Data.Id, md.Id, map.Name));
        int x = md.X, y = md.Y, id = md.Id;
        if (md.View.PcSprite)
        {
            // Player mobs are not removed automatically by the client: dead now, out of sight 3 s later (mob.cpp:3627-3630)
            map.SendArea(x, y, new ZcNotifyVanish { Gid = (uint)id, Type = (byte)VanishType.Dead });
            map.Actor.AddTimer(tick + 3000, _ => map.SendArea(x, y, new ZcNotifyVanish { Gid = (uint)id, Type = (byte)VanishType.OutOfSight }));
        }
        else map.Actor.AddTimer(tick + 250, _ => map.SendArea(x, y, new ZcNotifyVanish { Gid = (uint)id, Type = (byte)VanishType.Dead }));
        if (md.Spawn is not null)
        {
            // MvP tomb [GreenBox] (mob.cpp:3647-3649): mvp_sd's name, else first_sd's; mvp_sd is mob_data::get_mvp_player(first_sd) (mob.cpp:3071)
            MvpTomb.OnDead(map, md, map.Data is { } tdata ? MobRewards.MvpPlayer(map, md.Data, log, tanked, firstSd, tdata.Battle) : null, firstSd);
            Spawner.SetDelaySpawn(map, md);
        }
        // unit_remove_map(CLR_DEAD) for a dead monster: stop everything, no vanish packet here
        StopWalking(map, md, StopFlag.ReleaseTarget);
        StopAttack(map, md);
        md.AttackableTime = md.CanMoveTick = tick;
        md.TargetId = 0;
        md.AttackedId = 0;
        md.Spotted.Clear();
        md.SetState(MobSkillState.Idle);
        map.Remove(md, VanishType.Dead, notify: false);
        if (md.Data.IsClone) MobClones.Delete(map, md); // unit_free: mob_clone_delete (unit.cpp:4127-4128)
    }

    // Ported from rathena src/map/mob.cpp:2952-2956 and 3049-3062 (commit 1c33058), GPL-3.0
    /// <summary>
    /// mob_dead's first_sd: the killer, replaced by the top of the loot damage list (players on the map and
    /// alive; the first attacker gets first_attack_loot_bonus % of the total damage).
    /// </summary>
    public static Player? LootPriority(MapInstance map, IReadOnlyList<(Player Player, long Damage)> log, Player? killer)
    {
        var first = killer is not null && killer.Map == map ? killer : null;
        long total = 0;
        var loot = new List<(Player Player, long Damage)>();
        foreach (var (p, d) in log)
        {
            total = d > 0 && total > long.MaxValue - d ? long.MaxValue : total + d;
            if (p.Map != map || !p.OnMap || p.Character.Hp <= 0) continue;
            var i = loot.FindIndex(l => l.Player == p);
            if (i >= 0) loot[i] = (p, loot[i].Damage + d); else loot.Add((p, d));
        }
        if (loot.Count == 0) return first;
        loot[0] = (loot[0].Player, loot[0].Damage + total * Conf(map).Get("first_attack_loot_bonus", 30) / 100);
        return loot.OrderByDescending(l => l.Damage).First().Player; // std::sort: ties keep no particular order
    }

    // Ported from rathena src/map/pc.cpp:9771-9990 (commit 1c33058), GPL-3.0
    /// <summary>pc_dead basics: dead state, the killing monster drops its target, OnPCKillEvent for a killing player.</summary>
    public static void PcDead(MapInstance map, Player p, Unit? src)
    {
        p.Character.Hp = 0;
        Sitting.Died(map, p); // pc.cpp:9874-9876
        Skills.Devotion.Died(map, p); // pc.cpp:9795-9802
        p.IsDead = true; // pc_setdead
        map.World?.CloseNpc(p.CharId, Api.CancelReason.Died, false); // pc_close_npc(sd, 2) (pc.cpp:9871): nothing is sent
        if (map.Data is { } data) Experience.DeathPenalty(p, data, src is Player); // death_penalty_type exp loss
        DieCounter.Died(map, p); // pc.cpp:9882 (Status/DieCounter.cs)
        if (map.Data is { } petData) PetPort.OwnerDied(map, p, petData); // pc.cpp:9839-9847 (Units/PetPort.cs)
        if (src is Mob md && md.TargetId == p.Id) MobAi.UnlockTarget(map, md, map.Now);
        if (src is Player killer) map.RaiseEvent(new GameApi.PlayerKilledPlayer(killer.CharId, p.CharId)); // pc.cpp:9946-9949 NPCE_KILLPC
        HomunculusPort.OwnerDied(map, p, map.Data); // pc.cpp:9849-9853: auto vapor, the mercenary runs away
        MercenaryPort.OwnerDied(map, p, map.Data);
        ElementalPort.OwnerGone(map, p); // pc_dead (pc.cpp:9855-9856)
        Status.BonusScripts.Clear(map, p, map.Data, Status.BonusScripts.BsfRemOnDead); // pc.cpp:9995-9996 (Status/BonusScripts.cs)
        PreventLogout.Died(p, map.Data?.Battle, map.Now); // pc.cpp:10143-10145
        Pvp.Dead(map, p, src); // pc.cpp:10058-10140: nightmare drop, duel autoleave, PvP points, PvP / GvG / battleground respawn (Battle/Pvp.cs)
    }

    // Ported from rathena src/map/pc.cpp:1139-1156, pc_respawn 9653-9665, status.cpp:4380-4398 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The HP/SP part of pc_respawn (pc_setstand + pc_setrestartvalue(sd, 3)). Returns false when the
    /// player is not dead. The caller then warps the player to the save point.
    /// </summary>
    public static bool PrepareRespawn(MapInstance map, Player p)
    {
        if (!p.IsDead) return false;
        var c = p.Character;
        var bc = Conf(map);
        int maxHp = Math.Max(1, c.MaxHp), maxSp = Math.Max(1, c.MaxSp);
        var hpRate = bc.Get("restart_hp_rate", 0);
        // (sd->class_&MAPID_FIRSTMASK) == MAPID_NOVICE && !(sd->class_&JOBL_2): Novice, High Novice, Baby Novice
        var novice = c.Class is 0 or 4001 or 4023;
        int baseHp = novice && hpRate < 50 ? maxHp / 2 : (int)((long)maxHp * hpRate / 100);
        if (baseHp == 0) baseHp = 1;
        var baseSp = (int)((long)maxSp * bc.Get("restart_sp_rate", 0) / 100);
        if (baseSp == 0) baseSp = 1;
        Units.Sitting.SetStand(map, p, true); // pc_respawn's pc_setstand(sd, true) (pc.cpp:9660): EFST_SIT off and ZC_NOTIFY_ACT standing
        p.IsDead = false;
        c.Hp = Math.Min(maxHp, 1 + baseHp); // status->hp = 1; status_heal(sd, b_status->hp)
        World.EnterSequence.Par(p, Sp.Hp, c.Hp); // pc_heal: clif_updatestatus(SP_HP), the party HP too
        if (c.Sp < baseSp)
        {
            c.Sp = baseSp;
            World.EnterSequence.Par(p, Sp.Sp_, c.Sp); // status_set_sp
        }
        StopAttack(map, p);
        p.TargetTo = 0;
        return true;
    }

    // Ported from rathena src/map/clif.cpp:11155-11161 (commit 1c33058), GPL-3.0
    /// <summary>clif_parse_LoadEndAck: a player with 0 HP is dead, and is shown dead (CLR_DEAD) after entering.</summary>
    public static void LoadEndDeath(MapInstance map, Player p)
    {
        if (Sitting.IsSitting(p)) Sitting.NotifySit(map, p); // clif.cpp:9891-9892 (FIXME there: just send to self, not area)
        if (p.Character.Hp == 0) p.IsDead = true;
        if (p.IsDead) map.SendArea(p.X, p.Y, new ZcNotifyVanish { Gid = (uint)p.Id, Type = (byte)VanishType.Dead });
    }

    /// <summary>
    /// clif_resurrection: ZC_RESURRECTION to the area; a disguised player is spawned again (clif_spawn, clif.cpp:6854-6866).
    /// </summary>
    public static void Resurrection(MapInstance map, Player p)
    {
        map.SendArea(p.X, p.Y, new ZcResurrection { Gid = (uint)p.Id, Type = 0 });
        if (p.Disguise != 0) Disguise.Spawn(map, p);
    }

    // Ported from rathena src/map/clif.cpp:11696-11760 (commit 1c33058), GPL-3.0
    /// <summary>clif_parse_ActionRequest_sub: attacks (0 once, 7 continuous), sit (2) and stand (3) (Units/Sitting.cs).</summary>
    public static void ActionRequest(MapInstance map, Player p, byte action, int targetId)
    {
        if (p.IsDead)
        {
            map.SendArea(p.X, p.Y, new ZcNotifyVanish { Gid = (uint)p.Id, Type = (byte)VanishType.Dead });
            return;
        }
        var isAttack = action is (byte)DamageType.Normal or (byte)DamageType.Repeat;
        if (!isAttack)
        {
            // Statuses that don't let the player sit / stand / talk with NPCs (targeted)
            if (Sitting.CantInteract(map, p)) return;
            StopWalking(map, p, StopFlag.FixPos);
        }
        StopAttack(map, p);
        targetId = Disguise.RequestTarget(p, targetId); // clif.cpp:11712-11713: for disguises [Valaris]
        if (!isAttack)
        {
            if (action == (byte)DamageType.SitDown) Sitting.SitDown(map, p);
            else if (action == (byte)DamageType.StandUp) Sitting.StandUp(map, p);
            return;
        }
        if (NpcClick.CantAct(map, p)) return; // pc_cant_act (clif.cpp:11720-11721)
        if (Conf(map).Get("skill_delay_attack_enable", 0) == 0 && map.Now < p.CanActTick) return;
        WarpInvincibility.Del(p); // pc_delinvincibletimer (clif.cpp:11730)
        PlayerIdle.Touch(p, PlayerIdle.Attack, Conf(map)); // clif.cpp:11731-11732
        UnitAttack(map, p, targetId, action != 0 ? 1 : 0);
    }
}
