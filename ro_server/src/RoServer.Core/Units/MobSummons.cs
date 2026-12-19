// Summoned monsters: master, special AI, lifetime and the slave AI. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/map.hpp e_mob_ai 436-449;
//   src/map/mob.cpp mob_once_spawn_sub 636-674 (a free cell next to the caster when the cell is bad), mob_timer_delete
//     2618-2634 (unit_free with CLR_TELEPORT), mob_ai_sub_hard_slavemob 1526-1620 (MOB_SLAVEDISTANCE 2, mob.hpp:45),
//     the slave branch of mob_ai_sub_hard 1997-2003 and of mob_ai_sub_lazy 2417-2428, mob_log_damage 2712-2721 (damage of a
//     summon counts for its master), mob_dead 3081 (player summons give no exp) and 3250-3255 (alchemist_summon_reward);
//   src/map/status.cpp status_calc_mob_ 2800-2812 (flags 8, 16, 32), 2828-2837 (slaves_inherit_speed, not for spheres),
//     2915-2940 (the HP of Marine Sphere and the plants, plants turn aggressive), status_calc_slave_mode 8893-8914;
//   src/map/battle.cpp battle_get_master 7795-7830 and the BL_MOB target case 7924-7939 (alchemist_summon_setting&1/&2),
//     the normal monster rule 8100-8113 (normal monsters treat a player's summons as friends);
//   src/map/skill.cpp skill_check_condition_mob_master_sub 8070-8133, skill_check_condition_castend 9384-9399
//     (maxcount with land_skill_limit, alchemist_summon_setting&4: one plant type at a time).
// Differences: the master is looked up on the summon's own map only (map actors never wait on other maps), so a
// summon whose master left the map dies at its next think, as rathena does when the master logs out; SC_MODECHANGE is
// written straight into Mob.ModeOverride; monster skills (the Marine Sphere's self destruct) are not ported.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.World;

namespace RoServer.Core.Units;

/// <summary>map.hpp e_mob_ai.</summary>
public enum MobAiType { None = 0, Attack, Sphere, Flora, Zanzou, Legion, Faw, Guild, WaveMode, Abr, Bionic }

public static class MobSummons
{
    public const int MobSlaveDistance = 2; // mob.hpp:45
    private const int MinMobLinkTime = 1000; // mob.hpp MIN_MOBLINKTIME
    public const int MobIdMarineSphere = 1142, MobIdGParasite = 1555, MobIdGFlora = 1575, MobIdGHydra = 1579,
        MobIdGMandragora = 1589, MobIdGGeographer = 1590;

    /// <summary>A summon of a player (or another unit): master_id set and a special AI (the AI_ATTACK+ summons of status_calc_mob).</summary>
    public static bool IsSummon(Mob md) => md.MasterId != 0 && md.SpecialAi != MobAiType.None;

    /// <summary>
    /// mob_once_spawn_sub + the summon setup of SkillSummonFlora / SkillSummonMarineSphere: master_id, special AI, the
    /// lifetime timer, then mob_spawn and status_calc_mob with the master (flags 8, 16, 32).
    /// </summary>
    // Ported from rathena src/map/skills/merchant/summonflora.cpp, summonmarinesphere.cpp, mob.cpp:636-674 (commit 1c33058), GPL-3.0
    public static Mob? Summon(MapInstance map, Unit master, int x, int y, int mobId, MobAiType ai, long lifetime, int skillId, int skillLv)
    {
        var data = map.Data!;
        if (data.Mobs.Get(mobId) is not { } mob) return null;
        if (!map.Cells.InBounds(x, y) || !map.Cells.Walkable(x, y))
        {
            // map_search_freecell(bl, m, &x, &y, 1, 1, 0), else anywhere on the map
            x = master.X;
            y = master.Y;
            if (!Spawner.SearchFreeCell(map, ref x, ref y, 1, 1, 0, 8, data.Battle)
                && !Spawner.SearchFreeCell(map, ref x, ref y, -1, -1, 1, 50, data.Battle)) return null;
        }
        var id = map.World?.NewUnitId() ?? NextLocalId();
        var md = new Mob(id, mob, null, master.DisplayName, 0, x, y)
        {
            HpBars = data.Battle.Get("monster_hp_bars_info", 1) != 0,
            MasterId = master.Id,
            SpecialAi = ai,
            // rathena's mob_spawn has the summon's HP (status_calc_mob flag 16) before clif_spawn; here ApplyMasterStatus runs after
            // the spawn, so the HP bar waits for it
            SummonHpPending = ai is MobAiType.Abr or MobAiType.Bionic,
        };
        if (Spawner.Spawn(map, md) != 0) return null;
        ApplyMasterStatus(map, md, master, skillId, skillLv);
        if (md.SummonHpPending)
        {
            md.SummonHpPending = false;
            SummonHpInit(md); // clif_spawn BL_MOB (clif.cpp:1735-1736)
        }
        if (lifetime > 0)
            md.DeleteTimer = map.Actor.AddTimer(map.Now + lifetime, _ => TimerDelete(map, md));
        return md;
    }

    /// <summary>An AI_ABR or AI_BIONIC summon, whose HP bar its master sees (clif_spawn, mob_damage, mob_heal).</summary>
    public static bool HasHpBar(Mob md) => md.SpecialAi is MobAiType.Abr or MobAiType.Bionic;

    /// <summary>clif_summon_init: ZC_SUMMON_HP_INIT (current and max HP) to the summon's master (clif.cpp:23520-23537).</summary>
    public static void SummonHpInit(Mob md)
    {
        if (!HasHpBar(md) || md.SummonHpPending || WoeBattle.Master(md) is not Player master || master == (Unit)md) return;
        master.Send(new Protocol.ZcSummonHpInit { SummonAid = (uint)md.Id, CurrentHp = (uint)Math.Max(md.Hp, 0), MaxHp = (uint)Math.Max(md.MaxHp, 0) });
    }

    /// <summary>clif_summon_hp_bar: ZC_SUMMON_HP_UPDATE with SP_HP to the summon's master (clif.cpp:23539-23556), from mob_damage
    /// and mob_heal when monster_hp_bars_info is on (mob.cpp:2785-2788, 3878-3881).</summary>
    public static void SummonHpBar(MapInstance map, Mob md)
    {
        if (!HasHpBar(md) || map.Data?.Battle.Get("monster_hp_bars_info", 1) == 0) return;
        if (WoeBattle.Master(md) is not Player master || master == (Unit)md) return;
        master.Send(new Protocol.ZcSummonHpUpdate { SummonAid = (uint)md.Id, VarId = 5 /* SP_HP */, Value = (uint)Math.Max(md.Hp, 0) });
    }

    private static int _localId = 0x6000_0000;
    private static int NextLocalId() => Interlocked.Increment(ref _localId); // maps without a world (tests)

    /// <summary>status_calc_mob_ flags 8 (speed), 16 (summon HP and mode) and 32 (slaves_inherit_mode).</summary>
    // Ported from rathena src/map/status.cpp:2800-2837, 2915-2940, 8893-8914 (commit 1c33058), GPL-3.0
    public static void ApplyMasterStatus(MapInstance map, Mob md, Unit master, int skillId, int skillLv)
    {
        var bc = map.Data!.Battle;
        var st = md.Status;
        InheritSpeed(bc, md, MasterOf(master));
        var mode = md.Data.Mode;
        if (md.SpecialAi > MobAiType.Attack)
        {
            // Remove special AI when this is used by regular mobs.
            if (master is Mob { SpecialAi: MobAiType.None }) md.SpecialAi = MobAiType.None;
            switch (skillId)
            {
                case SkillIds.AM_SPHEREMINE:
                    st.MaxHp = 2000 + 400 * skillLv;
                    break;
                case SkillIds.AM_CANNIBALIZE:
                    st.MaxHp = 1500 + 200 * skillLv + 10 * LevelOf(master);
                    mode |= MobMode.CanAttack | MobMode.Aggressive;
                    break;
                case MechanicSkills.NC_SILVERSNIPER or MechanicSkills.NC_MAGICDECOY: // status.cpp:2952-2973
                    MechanicSkills.FawStatus(md, master, skillId, skillLv);
                    break;
                case >= MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR and <= MeisterSkills.MT_SUMMON_ABR_INFINITY: // status.cpp:2976-3009
                    MeisterSkills.AbrStatus(md, master, skillId);
                    break;
                case BioloSkills.BO_WOODENWARRIOR or BioloSkills.BO_WOODEN_FAIRY or BioloSkills.BO_CREEPER or BioloSkills.BO_HELLTREE: // status.cpp:3012-3050
                    BioloSkills.BionicStatus(md, master, skillId);
                    break;
            }
            md.Hp = st.MaxHp;
        }
        // flag 32 (status.cpp:2840-2841) runs status_calc_slave_mode inside the first status_calc_mob of mob_spawn
        // (mob.cpp:1172), before md->status is filled in (status.cpp:3054-3055): md->status.hp is still 0, so
        // status_change_start refuses SC_MODECHANGE as on a dead unit (status.cpp:10173) and a new slave or summon keeps
        // its mob_db mode. The Silver Sniper (Ai 10, MD_AGGRESSIVE|MD_CANATTACK) attacks monsters near it on rAthena
        // (round 1 sweep: damage numbers); slaves_inherit_mode 4 would leave it passive.
        md.ModeOverride = mode;
        md.SetState(MobSkillState.Idle); // md->state.aggressive follows the mode
    }

    /// <summary>What a slave reads from its master, wherever the master is (map_id2bl): base speed and mode.</summary>
    public readonly record struct MasterStatus(int Speed, bool CanMove, bool Aggressive);

    /// <summary>The master's status as status_get_base_status / status_get_status_data give it. On the master's actor.</summary>
    public static MasterStatus MasterOf(Unit master)
    {
        // a player's mode is MD_MASK without MD_ANGRY and MD_TARGETWEAK (status.cpp:3827): it moves and is aggressive
        var mode = master is Mob mm ? mm.Mode : master is Player ? (MobMode)0xB7FF : MobMode.CanMove;
        return new(Combat.StatusOf(master).Speed, (mode & MobMode.CanMove) != 0, (mode & MobMode.Aggressive) != 0);
    }

    // Ported from rathena src/map/status.cpp:2826-2834 (commit 1c33058), GPL-3.0
    /// <summary>status_calc_mob flag 8: slaves_inherit_speed (1: a moving master, 2: a still one).</summary>
    internal static void InheritSpeed(BattleConfig bc, Mob md, MasterStatus? master)
    {
        var inheritSpeed = bc.Get("slaves_inherit_speed", 3);
        if (inheritSpeed == 0 || md.MasterId == 0) return;
        if (master is not { } m) return; // mbl not found
        var st = md.Status;
        if (md.SpecialAi != MobAiType.Sphere && (inheritSpeed & (m.CanMove ? 1 : 2)) != 0) st.Speed = m.Speed;
        if (st.Speed < 20) st.Speed = 20; // MIN_WALK_SPEED
        md.Speed = st.Speed;
    }

    // Ported from rathena src/map/status.cpp:8893-8914 (commit 1c33058), GPL-3.0
    /// <summary>status_calc_slave_mode (SC_MODECHANGE): slaves_inherit_mode 1 aggressive, 2 passive, 4 slave mode, other: the master's.</summary>
    internal static void InheritMode(BattleConfig bc, Mob md, MobMode mode, MasterStatus? master)
    {
        switch (bc.Get("slaves_inherit_mode", 4))
        {
            case 0: break; // flag 32 not set: the mode stays
            case 1: mode |= MobMode.Aggressive; break;
            case 2: mode &= ~MobMode.Aggressive; break;
            case 4: mode = MobMode.CanMove | MobMode.NoRandomWalk | MobMode.CanAttack; break;
            default:
                if (master is { Aggressive: true }) mode |= MobMode.Aggressive;
                else mode &= ~MobMode.Aggressive;
                break;
        }
        md.ModeOverride = mode;
        md.SetState(MobSkillState.Idle); // md->state.aggressive follows the new mode
    }

    private static int LevelOf(Unit u) => u switch
    {
        Player p => p.Character.BaseLevel,
        Mob m => m.Level,
        Companion c => c.Level,
        _ => 1,
    };

    /// <summary>mob_timer_delete: unit_free(bl, CLR_TELEPORT).</summary>
    // Ported from rathena src/map/mob.cpp:2618-2634 (commit 1c33058), GPL-3.0
    internal static void TimerDelete(MapInstance map, Mob md)
    {
        md.DeleteTimer = null;
        if (md.Map != map) return;
        Combat.StopAttack(map, md);
        map.Remove(md, VanishType.Teleport);
        if (md.Data.IsClone) MobClones.Delete(map, md); // unit_free: mob_clone_delete (unit.cpp:4127-4128)
    }

    /// <summary>skill_check_condition_mob_master_sub over the map: (summons of src with the skill's AI, those of mobId).</summary>
    // Ported from rathena src/map/skill.cpp:8070-8133 (commit 1c33058), GPL-3.0
    public static (int All, int OfClass) Count(MapInstance map, int srcId, int mobId, int skillId)
    {
        var ai = skillId switch
        {
            SkillIds.AM_SPHEREMINE => MobAiType.Sphere,
            _ => MobAiType.Flora,
        };
        int all = 0, of = 0;
        foreach (var u in map.ForMap(others: false)) // the monster blocks only, no copy (perf48)
            if (u is Mob md && md.MasterId == srcId && md.SpecialAi == ai)
            {
                all++;
                if (md.Data.Id == mobId) of++;
            }
        return (all, of);
    }

    /// <summary>
    /// battle_check_target where a player's summon is involved; null when neither side is one. A summon fights as its
    /// master (battle_get_master); a normal monster treats a player's summon as a friend; players hit the plants and
    /// spheres of others only with alchemist_summon_setting&amp;1 / &amp;2.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:7795-7830, 7924-7939, 8100-8113 (commit 1c33058), GPL-3.0
    public static bool? EnemyRule(Unit src, Unit target)
    {
        var map = src.Map ?? target.Map;
        if (map is null) return null;
        if (target is Mob tm && tm.MasterId != 0 && tm.SpecialAi != MobAiType.None)
        {
            var setting = map.Data?.Battle.Get("alchemist_summon_setting", 12) ?? 12;
            var tmaster = map.Find(tm.MasterId);
            var smaster = src is Mob sm0 && IsSummon(sm0) ? map.Find(sm0.MasterId) : src;
            if (((tm.SpecialAi == MobAiType.Sphere && (setting & 2) != 0) || (tm.SpecialAi == MobAiType.Flora && (setting & 1) != 0))
                && smaster is Player && src is not Mob)
                return true;
            // AI_FAW (battle.cpp:7933): anyone but the master's own units can hit a Silver Sniper / Magic Decoy, the master
            // too when it attacks it itself
            // AI_ZANZOU (battle.cpp:7932): anyone but the master's side can hit the shadow, monsters included
            if (tm.SpecialAi == MobAiType.Zanzou && smaster is not null && smaster != tmaster) return true;
            if (tm.SpecialAi == MobAiType.Faw && smaster is not null && (smaster != tmaster || (smaster is Player && src is not Mob)))
                return true;
            // normal monsters: BCT_PARTY, except for the battle_get_exception_ai summons (battle.cpp:7837-7848, 8104)
            if (src is Mob { MasterId: 0 } && tmaster is Player && tm.SpecialAi is not (MobAiType.Abr or MobAiType.Attack or MobAiType.Bionic or MobAiType.Zanzou)) return false;
            if (tmaster is null || smaster is null) return false;
            if (smaster == tmaster) return false;
            return Combat.IsEnemy(smaster, tmaster);
        }
        if (src is Mob sm && IsSummon(sm))
        {
            if (map.Find(sm.MasterId) is not { } master || master == target) return false;
            if (target is Mob { MasterId: 0, SpecialAi: MobAiType.None }) return true; // natural enemy: normal monsters
            return Combat.IsEnemy(master, target);
        }
        // A friendly monster without a master (@clone / clone with flag 1: AI_ATTACK, master_id 0) is its own s_bl: it
        // fights only normal monsters, and normal monsters fight it (battle.cpp:8101-8114)
        if (src is Mob { MasterId: 0, SpecialAi: MobAiType.Attack })
            return target is Mob tm2 && (tm2.MasterId == 0 ? tm2.SpecialAi == MobAiType.None : map.Find(tm2.MasterId) is Mob { SpecialAi: MobAiType.None });
        if (target is Mob { MasterId: 0, SpecialAi: MobAiType.Attack } && src is Mob { SpecialAi: MobAiType.None or MobAiType.WaveMode })
            return true;
        return null;
    }

    /// <summary>mob_log_damage for a summon: the damage is logged for its player master.</summary>
    public static Player? LogOwner(MapInstance map, Unit? src) =>
        src is Mob md && IsSummon(md) ? map.Find(md.MasterId) as Player : null;

    /// <summary>mob_dead 3081 and 3250-3255: (no exp, drops allowed) for a dead summon.</summary>
    public static (bool NoExp, bool Drops) RewardRule(MapInstance map, Mob md)
    {
        if (md.SpecialAi == MobAiType.None) return (false, true);
        var reward = map.Data?.Battle.Get("alchemist_summon_reward", 1) ?? 1;
        var drops = reward == 2 || (md.SpecialAi == MobAiType.Sphere && reward == 1);
        return (md.MasterId != 0, drops);
    }

    /// <summary>
    /// mob_ai_sub_hard_slavemob (mob.cpp:1539-1582) for a master on another map's actor. distance_bl and the walk use the
    /// master's coordinates as they are, from the other map: rAthena does not check bl->m there. The master's position
    /// may be one step behind (GameWorld.UnitAt).
    /// </summary>
    private static bool SlaveOfFarMaster(MapInstance map, Mob md, Unit bl, MapInstance blMap, long tick)
    {
        var bc = map.Data!.Battle;
        if ((md.Mode & MobMode.CanMove) != 0)
        {
            var dist = Combat.Distance(md.X - bl.X, md.Y - bl.Y); // md->master_dist = distance_bl(md, bl)
            if (bc.Get("slave_stick_with_master", 0) != 0 || md.SpecialAi is MobAiType.Abr or MobAiType.Bionic)
            {
                // Teleport to master: bl->m != md->m (mob.cpp:1544-1549)
                MobWarp.Warp(map, md, blMap, bl.X, bl.Y, VanishType.Teleport);
                return true;
            }
            if (md.TargetId != 0)
            {
                // Player's slave should come back when master's too far, even if it is doing with a target.
                if (bl is Player && dist > 5)
                {
                    MobAi.UnlockTarget(map, md, tick);
                    // unit_walktobl fails: unit_can_reach_bl is false on another map (unit.cpp:963-968, 3052-3053)
                    md.ToX = md.X;
                    md.ToY = md.Y;
                    md.TargetTo = 0;
                    return true;
                }
                return false;
            }
            // Approach master if within view range, chase back to Master's area also if standing on top of the master.
            if ((dist > MobSlaveDistance || dist == 0) && Combat.CanMove(md, tick))
            {
                int x = bl.X, y = bl.Y;
                // map_search_freecell(md, bl->m, ...) on the master's map, then unit_walktoxy on this one (mob.cpp:1569-1577)
                if (Spawner.SearchFreeCell(blMap, map.Random, ref x, ref y, MobSlaveDistance, MobSlaveDistance, 1, 50, bc))
                {
                    if (!map.WalkTo(md, x, y))
                    {
                        // Slave is too far from master (outside of battle_config.max_walk_path range), stay put
                        Combat.StopWalking(map, md, StopFlag.FixPos);
                        return false;
                    }
                    Combat.StopAttack(map, md); // Slave will walk back to master if in range
                    return true;
                }
            }
        }
        else if (map.World is { } w && WoeBattle.FlagGvg2(w, map.Name))
        {
            // Delete the summoned mob if it's in a gvg ground and the master is elsewhere. [Skotlex]
            Combat.StatusDamage(map, null, md, md.Hp, 0, 3); // status_kill
            return true;
        }
        // Avoid attempting to lock the master's target too often (mob.cpp:1585-1615)
        if (tick - md.LastLinkTime >= MinMobLinkTime && md.TargetId == 0) LinkFarMasterTarget(map, md, bl, blMap, tick);
        return false;
    }

    /// <summary>
    /// The master's-target part of mob_ai_sub_hard_slavemob (mob.cpp:1585-1615) for a master on another map. The
    /// master's unit_data belongs to its own actor, so the lookup is posted there and the answer back here:
    ///  1. here: the slave's boss class and detector mode (what status_check_skilluse reads from the source);
    ///  2. on the master's actor: tbl from ud-&gt;target / target_to with attack_continue, ud-&gt;skilltarget if it is an
    ///     enemy, or a monster master's target_id; then status_check_skilluse(md, tbl, 0, 0)'s target part;
    ///  3. here again: last_linktime = tick when there was a tbl, and target_id = tbl-&gt;id when the check passed and the
    ///     slave still has no target.
    /// The target is on the master's map, so the next AI step drops it (mob.cpp:1911) unless the warp chase takes the
    /// slave after it (MobWarp.WarpChase), as in rAthena. The slave keeps its AI step meanwhile (rAthena returns 1 when it
    /// takes the target; here the target arrives a job later). Only one lookup is out at a time (FarLinkPostedAt).
    /// 推論: rAthena's battle_check_target(md, tbl, BCT_ENEMY) for the skill target is taken from the master's side
    /// (Combat.IsEnemy(master, tbl)): a slave fights for its master (battle_get_master), and md is not on that actor.
    /// </summary>
    private static void LinkFarMasterTarget(MapInstance map, Mob md, Unit bl, MapInstance blMap, long tick)
    {
        if (md.FarLinkPostedAt is { } at && tick - at < MinMobLinkTime) return;
        md.FarLinkPostedAt = tick;
        var senses = Combat.SensesOf(md);
        var (slaveId, masterId) = (md.Id, md.MasterId);
        blMap.Actor.Post(() =>
        {
            if (blMap.Find(masterId) is not { } m || m.IsDead) { Back(0, false); return; }
            Unit? tbl = null;
            if (m.Target != 0 && m.AttackContinue) tbl = SkillUnitBlocks.FindTarget(blMap, m.Target);
            else if (m.TargetTo != 0 && m.AttackContinue) tbl = SkillUnitBlocks.FindTarget(blMap, m.TargetTo);
            else if (m.Cast.TargetId != 0)
            {
                tbl = blMap.Find(m.Cast.TargetId);
                //Required check as skilltarget is not always an enemy. [Skotlex]
                if (tbl is not null && !Combat.IsEnemy(m, tbl)) tbl = null;
            }
            else if (m is Mob mmd && mmd.TargetId > 0) tbl = blMap.Find(mmd.TargetId); // a monster master's target after a skill
            if (tbl is null) { Back(0, false); return; }
            Back(tbl.Id, Combat.CanTargetFrom(senses, tbl));
        });

        void Back(int tblId, bool ok) => map.Actor.Post(() =>
        {
            if (map.Find(slaveId) != md) return; // the slave left this map meanwhile
            md.FarLinkPostedAt = null;
            if (tblId == 0 || md.IsDead || md.MasterId != masterId) return;
            md.LastLinkTime = tick;
            if (ok && md.TargetId == 0) md.TargetId = tblId;
        });
    }

    /// <summary>mob_ai_sub_hard_slavemob: die with the master, follow it, take its target. True: the AI step is done.</summary>
    // Ported from rathena src/map/mob.cpp:1526-1620 (commit 1c33058), GPL-3.0
    public static bool SlaveAi(MapInstance map, Mob md, long tick)
    {
        var bl = map.Find(md.MasterId);
        if (bl is null && map.World is { } world)
        {
            // map_id2bl finds a master on another map, or one between maps (bl->prev == nullptr: "Could be warping, do
            // not process", mob.cpp:1536-1537). Units/MobWarp.cs.
            if (world.InTransit(md.MasterId)) return true;
            if (world.UnitAt(md.MasterId) is ({ IsDead: false } far, var farMap) && farMap != map)
                return SlaveOfFarMaster(map, md, far, farMap, tick);
        }
        if (bl is null || bl.IsDead)
        {
            Combat.StatusDamage(map, null, md, md.Hp, 0, 3); // status_kill
            return true;
        }
        if ((md.Mode & MobMode.CanMove) != 0)
        {
            var dist = Combat.Distance(md, bl);
            var stick = map.Data!.Battle.Get("slave_stick_with_master", 0) != 0 || md.SpecialAi is MobAiType.Abr or MobAiType.Bionic;
            if (stick && dist > MapInstance.AreaSize + 1)
            {
                Knockback.MovePos(map, md, bl.X, bl.Y, true, false); // unit_warp on the same map
                return true;
            }
            if (md.TargetId != 0)
            {
                // Player's slave should come back when master's too far, even if it is doing with a target.
                if (bl is Player && dist > 5)
                {
                    MobAi.UnlockTarget(map, md, tick);
                    map.WalkToBl(md, bl, MobSlaveDistance, 1);
                    return true;
                }
                return false;
            }
            if ((dist > MobSlaveDistance || dist == 0) && Combat.CanMove(md, tick))
            {
                int x = bl.X, y = bl.Y;
                if (Spawner.SearchFreeCell(map, ref x, ref y, MobSlaveDistance, MobSlaveDistance, 1, 50, map.Data.Battle))
                {
                    if (!map.WalkTo(md, x, y)) { Combat.StopWalking(map, md, StopFlag.FixPos); return false; }
                    Combat.StopAttack(map, md);
                    return true;
                }
            }
        }
        // Lock the master's target now and then
        if (tick - md.LastLinkTime >= MinMobLinkTime && md.TargetId == 0)
        {
            Unit? tbl = null;
            if (bl.Target != 0 && bl.AttackContinue) tbl = SkillUnitBlocks.FindTarget(map, bl.Target);
            else if (bl.TargetTo != 0 && bl.AttackContinue) tbl = SkillUnitBlocks.FindTarget(map, bl.TargetTo);
            else if (bl.Cast.TargetId != 0)
            {
                tbl = map.Find(bl.Cast.TargetId);
                if (tbl is not null && !Combat.IsEnemy(md, tbl)) tbl = null;
            }
            else if (bl is Mob mmd && mmd.TargetId > 0) tbl = map.Find(mmd.TargetId);
            if (tbl is not null)
            {
                md.LastLinkTime = tick;
                if (Combat.CanTarget(md, tbl))
                {
                    md.TargetId = tbl.Id;
                    return true;
                }
            }
        }
        return false;
    }
}
