// Elemental spirit rules. Ported from rathena (commit 1c33058), GPL-3.0:
//  - elemental.cpp: elemental_create 42-139 (HP / SP / ATK / MATK / HIT / FLEE / DEF / MDEF from the master, the per-class
//    bonuses and SO_EL_SYMPATHY), elemental_get_lifetime 141-147, elemental_summon_end / elemental_summon_stop 167-194,
//    elemental_delete 196-212, elemental_summon_init 214-220, elemental_data_received 227-291 (spawn next to the master
//    with unit_calc_pos, then clif_spawn, clif_elemental_info, SP_HP, clif_hpmeter_single, SP_SP),
//    elemental_clean_effect 293-300 (SCF_REMOVEELEMENTALOPTION on the elemental and its master), elemental_action
//    302-372 (the aggressive skill on a target, walking into range first; the elemental pays the skill's HP / SP unless
//    the master's last skill was SO_EL_ACTION), elemental_change_mode_ack 378-410, elemental_change_mode 416-438,
//    elemental_heal 440-447, elemental_dead 449-452, elemental_unlocktarget 454-462, elemental_skillnotok 464-477,
//    elemental_ai_sub_timer_activesearch 511-539 and elemental_ai_sub_timer 541-649 (SP drain every 10 s, warp to the
//    master beyond AREA_SIZE, chase beyond MAX_ELEDISTANCE 5, aggressive mode attacks the closest enemy, 2 % chance a
//    think to cast the aggressive skill), elemental.hpp:13-20 (MIN_ELETHINKTIME 100, MIN/MAX_ELEDISTANCE, EL_MODE_*)
//  - status.cpp status_calc_elemental_ 5172-5213 and status_calc_misc (BL_ELEM) for the base status
//  - clif.cpp clif_elemental_updatestatus 19091-19119 (ZC_EL_PAR_CHANGE), clif_elemental_info 19121-19142 (ZC_EL_INIT),
//    clif_parse_LoadEndAck 10892-10900 (the elemental comes back after a map change and copies its master's speed)
//  - pc.cpp pc_dead 9855-9856 and pc_jobchange 11010-11011 (the elemental is deleted), unit.cpp:3881-3882 (it leaves
//    the map with its master)
//  - elemental.cpp elemental_save 149-165 (what goes into the elemental table: mode, HP / SP, max HP / SP, ATK, MATK,
//    DEF, MDEF, FLEE, HIT from battle_status and the life time left), elemental_data_received 227-291 for a loaded
//    row (the saved values instead of a new roll; the spawn waits for the master's load end), unit.cpp unit_free
//    BL_ELEM 4188-4204 (saved while time is left, deleted otherwise), chrif.cpp:336-337 (saved with the character).
//    As in rathena the saved MATK, DEF and MDEF are battle_status values and status_calc_elemental_ adds them to the
//    database block again on a load (status.cpp:5197-5199), so they grow a little with every relog.
//  - status.cpp status_calc_regen 5404-5465 for BL_ELEM (HP / SP regen from VIT / INT and the level) and
//    status_natural_heal 15389-15392 / 15463-15523 for an elemental (it regenerates while not walking; no sitting,
//    no skill regen), elemental.cpp elemental_ai_sub_timer 541-649 (the regen runs with the elemental's think).
// EM_ELEMENTAL_SPIRIT_M (elemental.cpp:122-131) is in Skills/ElementalMasterSkills.cs.
// Not ported: status changes on the elemental changing its own status block.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class ElementalPort
{
    public const int SO_EL_ACTION = 2461, SO_EL_SYMPATHY = 2463;
    private const int MinThinkTime = 100, MinEleDistance = 2, MaxEleDistance = 5, SpDrainMs = 10000;
    private const int BlElem = 0x200;

    /// <summary>The rolled values of elemental_create for this master and class; null for an unknown class.</summary>
    public static Elemental? Roll(Player sd, ElementalData db, int unitId, long lifetime)
    {
        var ms = sd.Status;
        var i = db.Size + 1; // summon level
        var ed = new Elemental(unitId, sd, db) { LifeTime = lifetime, Mode = Elemental.ModePassive };
        var baseLv = sd.Character.BaseLevel;
        var maxHp = (ms.MaxHp / 3 + ms.Int * 10 + sd.Character.JobLevel * 20) * ((i + 2) / 3);
        var maxSp = ms.MaxSp / 4;
        var atk = ms.MaxSp / (18 / i) * 1 - 100;
        var atk2 = ms.MaxSp / (18 / i);
        var hit = ms.Hit + baseLv;
        var matk = i * (ms.Int / 2 + ms.Dex / 4);
        var amotion = 150 + ms.Dex / 10 + i * 3;
        var def = ms.Def + baseLv / (5 - i);
        var mdef = ms.Mdef + ms.Int / (5 - i);
        var flee = ms.Flee + baseLv / (5 - i);
        switch (db.Id)
        {
            case ElementalDb.AgniS or ElementalDb.AgniM or ElementalDb.AgniL or ElementalDb.Ardor:
                atk += i * 20; atk2 += i * 20; hit += i * 10; break;
            case ElementalDb.AquaS or ElementalDb.AquaM or ElementalDb.AquaL or ElementalDb.Diluvio:
                mdef += i * 10; matk += i * 20; break;
            case ElementalDb.VentusS or ElementalDb.VentusM or ElementalDb.VentusL or ElementalDb.Procella:
                flee += i * 20; matk += i * 10; break;
            case ElementalDb.TeraS or ElementalDb.TeraM or ElementalDb.TeraL or ElementalDb.Terremotus or ElementalDb.Serpens:
                def += i * 25; atk += i * 5; atk2 += i * 5; break;
        }
        if (Skills.SkillTree.Check(sd, SO_EL_SYMPATHY) is var sym and > 0)
        {
            maxHp += maxHp * 5 * sym / 100;
            maxSp += maxSp * 5 * sym / 100;
            atk += 25 * sym; atk2 += 25 * sym; matk += 25 * sym;
        }
        Skills.ElementalMasterSkills.SpiritMastery(sd, db.Id, ref maxHp, ref maxSp, ref atk, ref atk2, ref matk, ref def, ref mdef, ref flee); // elemental.cpp:122-131
        ed.BaseMaxHp = maxHp; ed.BaseMaxSp = maxSp; ed.Atk = atk; ed.Atk2 = atk2; ed.Hit = hit; ed.MatkBonus = matk;
        ed.AmotionBase = amotion; ed.DefBonus = def; ed.MdefBonus = mdef; ed.Flee = flee;
        ed.Hp = maxHp;
        ed.Sp = maxSp;
        return ed;
    }

    /// <summary>status_calc_elemental_(SCO_FIRST): the database block, status_calc_misc, then the rolled values.</summary>
    public static void Calc(Elemental ed, BattleConfig bc)
    {
        var db = ed.Db;
        var s = new StatusData
        {
            Str = db.Str, Agi = db.Agi, Vit = db.Vit, Int = db.Int, Dex = db.Dex, Luk = db.Luk, Def = db.Def, Mdef = db.Mdef,
            Size = db.Size, Race = db.Race, DefEle = db.Element, EleLv = db.ElementLevel, Adelay = db.Adelay, Amotion = db.Amotion,
            Dmotion = db.Dmotion,
        };
        s.Rhw.Range = db.Range;
        s.Rhw.Matk = db.Matk;
        var level = db.Level;
        // status_calc_misc for a non-player (as in MercenaryPort.Calc; BL_ELEM gets no luk part in FLEE either)
        s.Def2 = Math.Clamp((int)(s.Vit + (float)level / 10 + (float)s.Vit / 5), 0, short.MaxValue);
        s.Mdef2 = Math.Clamp((int)((float)level / 10 + (float)s.Int / 5), 0, short.MaxValue);
        s.MatkMin = s.Int + level + s.Rhw.Matk * 70 / 100;
        s.MatkMax = s.Int + level + s.Rhw.Matk * 130 / 100;
        if ((BlElem & bc.Get("enable_critical", 0x1)) != 0) s.Cri = Math.Clamp(level / 10 + 10 + s.Luk * 3, 1, short.MaxValue);
        if ((BlElem & bc.Get("enable_perfect_flee", 0x1 | 0x4)) != 0) s.Flee2 = Math.Clamp(s.Luk + 10, 0, short.MaxValue);
        if ((BlElem & bc.Get("enable_baseatk_renewal", 0xFFFF)) != 0) s.Batk = Math.Clamp(s.Str + level, 0, ushort.MaxValue);
        // the rolled values (status.cpp:5191-5201)
        s.MaxHp = ed.BaseMaxHp;
        s.MaxSp = ed.BaseMaxSp;
        s.Rhw.Atk = ed.Atk;
        s.Rhw.Atk2 = ed.Atk2;
        s.MatkMin += ed.MatkBonus;
        s.Def += ed.DefBonus;
        s.Mdef += ed.MdefBonus;
        s.Flee = ed.Flee;
        s.Hit = ed.Hit;
        s.Speed = ed.Owner.Speed; // status_get_speed(master)
        ed.Status = s;
        ed.Speed = s.Speed;
        if (ed.Hp > s.MaxHp) ed.Hp = s.MaxHp;
        if (ed.Sp > s.MaxSp) ed.Sp = s.MaxSp;
    }

    // ---- life cycle ----

    /// <summary>elemental_create + elemental_data_received: the old one goes first; false for an unknown class.</summary>
    public static bool Create(MapInstance map, Player sd, int cls, long lifetime)
    {
        var data = map.Data!;
        if (data.Elementals.Get(cls) is not { } db) return false;
        if (sd.Elem is { } old) Delete(map, old);
        var ed = Roll(sd, db, map.World?.NewUnitId() ?? NextLocalId(), lifetime)!;
        ed.Dir = sd.Dir;
        Calc(ed, data.Battle);
        sd.Elem = ed;
        ed.LastSpDrain = ed.LastThink = map.Now;
        ed.RegenHpTick = ed.RegenSpTick = map.Now; // elemental_data_received 260-262
        if (sd.Map == map)
        {
            (ed.X, ed.Y) = HomunculusPort.CalcPos(map, sd.X, sd.Y, (int)sd.Dir);
            Spawn(map, sd, ed);
        }
        return true;
    }

    private static int _localId = 0x6800_0000;
    private static int NextLocalId() => Interlocked.Increment(ref _localId); // maps without a world (tests)

    private static void Spawn(MapInstance map, Player sd, Elemental ed)
    {
        if (!map.Cells.InBounds(ed.X, ed.Y)) (ed.X, ed.Y) = (sd.X, sd.Y);
        ed.IsDead = false;
        map.Add(ed, spawned: true);
        // elemental_summon_init: the summon timer runs while it is on a map
        ed.SummonDue ??= map.Now + ed.LifeTime;
        ed.SummonTimer?.Cancel();
        ed.SummonTimer = map.Actor.AddTimer(ed.SummonDue.Value, _ =>
        {
            ed.SummonTimer = null;
            if (sd.Elem == ed) Delete(map, ed); // elemental_summon_end
        });
        ed.AiTimer?.Cancel();
        ed.AiTimer = map.Actor.AddTimer(map.Now + MinThinkTime, t => AiTick(map, ed, t), MinThinkTime);
        SendInfo(sd, ed);
        UpdateStatus(sd, Sp.Hp);
        sd.Send(new ZcNotifyHpToGroupm { Aid = (uint)ed.Id, Hp = ed.Hp, Maxhp = ed.MaxHp }); // clif_hpmeter_single
        UpdateStatus(sd, Sp.Sp_);
    }

    /// <summary>elemental_delete: the options end, the summon timer stops and the elemental leaves for good.</summary>
    public static void Delete(MapInstance? map, Elemental ed)
    {
        var sd = ed.Owner;
        ed.LifeTime = 0;
        if (map is not null) CleanEffect(map, ed);
        ed.SummonTimer?.Cancel();
        ed.SummonTimer = null;
        ed.SummonDue = null;
        ed.AiTimer?.Cancel();
        ed.AiTimer = null;
        if (sd.Elem == ed) sd.Elem = null;
        HomunculusPort.RemoveFromMap(ed, VanishType.OutOfSight);
    }

    /// <summary>elemental_clean_effect: the statuses flagged RemoveElementalOption end on the elemental and on its master.</summary>
    public static void CleanEffect(MapInstance map, Elemental ed)
    {
        if (map.Data is not { } data) return;
        foreach (var u in new Unit[] { ed, ed.Owner })
        {
            if (u.Sc.Empty || (u.Map != map && u.Map is not null)) continue;
            foreach (var e in u.Sc.All.ToList())
                if (data.StatusChanges.Get(e.Type)?.Flags.Contains("RemoveElementalOption") == true)
                    StatusChange.End(map, u, e.Type);
        }
    }

    /// <summary>elemental_dead.</summary>
    public static void Dead(MapInstance map, Elemental ed)
    {
        ed.Hp = 0;
        ed.IsDead = true;
        Delete(map, ed);
    }

    /// <summary>elemental_heal: tell the master about new HP / SP.</summary>
    public static void Heal(Elemental ed, bool hp, bool sp)
    {
        if (hp) UpdateStatus(ed.Owner, Sp.Hp);
        if (sp) UpdateStatus(ed.Owner, Sp.Sp_);
    }

    /// <summary>status_heal on the elemental (SO_EL_CURE).</summary>
    public static void HealBy(Elemental ed, int hp, int sp)
    {
        ed.Hp = Math.Min(ed.MaxHp, ed.Hp + Math.Max(0, hp));
        ed.Sp = Math.Min(ed.MaxSp, ed.Sp + Math.Max(0, sp));
        Heal(ed, hp > 0, sp > 0);
    }

    // ---- modes and actions ----

    /// <summary>elemental_change_mode: drop the target, clean the old mode's effects and use the new mode's skill (not for aggressive).</summary>
    public static bool ChangeMode(MapInstance map, Elemental ed, int mode)
    {
        UnlockTarget(map, ed);
        if (ed.Mode != mode) CleanEffect(map, ed);
        ed.Mode = mode;
        var skillMode = mode switch
        {
            Elemental.ModeAggressive => ElementalDb.SkillModeAggressive,
            Elemental.ModeAssist => ElementalDb.SkillModeAssist,
            _ => ElementalDb.SkillModePassive,
        };
        if (skillMode != ElementalDb.SkillModeAggressive) return ChangeModeAck(map, ed, skillMode);
        return true;
    }

    /// <summary>elemental_change_mode_ack: cast the mode's skill on the master.</summary>
    public static bool ChangeModeAck(MapInstance map, Elemental ed, int skillMode)
    {
        var sd = ed.Owner;
        if (!ed.Db.Skills.TryGetValue(skillMode, out var sk)) return false;
        if (SkillNotOk(map, ed, sk.Id)) return false;
        if (ed.Cast.Casting || ed.CanActTick > map.Now) return false;
        ed.TargetId = sd.Id;
        ed.LastThink = map.Now;
        Use(map, ed, sd, sk.Id, sk.Lv);
        ed.TargetId = 0;
        return true;
    }

    /// <summary>elemental_action: the aggressive skill on bl (walking into range first). False when nothing was done.</summary>
    public static bool Action(MapInstance map, Elemental ed, Unit bl, long tick)
    {
        var sd = ed.Owner;
        if (ed.TargetId != 0) UnlockTarget(map, ed);
        if (!ed.Db.Skills.TryGetValue(ElementalDb.SkillModeAggressive, out var sk)) return false;
        if (SkillNotOk(map, ed, sk.Id)) return false;
        if (ed.Cast.Casting || ed.CanActTick > tick) return false;
        ed.TargetId = bl.Id;
        ed.LastThink = tick;
        var data = map.Data!;
        var s = data.Skills.Get(sk.Id);
        var range = s?.GetRange(sk.Lv) ?? 1;
        if (!Combat.BattleCheckRange(ed, bl, range))
        {
            // rathena starts a castend timer for when the walk should end; here the AI casts once it is in range
            if (!map.WalkToBl(ed, bl, range, 2)) UnlockTarget(map, ed);
            return true;
        }
        if (s is not null)
        {
            var li = Math.Clamp(sk.Lv, 1, SkillData.MaxSkillLevel) - 1;
            int hp = s.Require.Hp[li], sp = s.Require.Sp[li];
            if (hp != 0 || sp != 0)
            {
                if (sd.SkillState.SkillIdOld != SO_EL_ACTION && (ed.Hp < hp || ed.Sp < sp)) return true;
                ed.Hp = Math.Max(0, ed.Hp - hp);
                ed.Sp = Math.Max(0, ed.Sp - sp);
                Heal(ed, hp != 0, sp != 0);
            }
        }
        Use(map, ed, bl, sk.Id, sk.Lv);
        ed.TargetId = 0;
        return true;
    }

    private static void Use(MapInstance map, Elemental ed, Unit target, int skillId, int lv)
    {
        var s = map.Data!.Skills.Get(skillId);
        if (s is not null && (s.Inf & 0x02) != 0) Skills.UnitSkill.UsePos(map, ed, target.X, target.Y, skillId, lv); // INF_GROUND_SKILL
        else Skills.UnitSkill.UseId(map, ed, target.Id, skillId, lv);
    }

    /// <summary>elemental_skillnotok: the master's skill_isNotOk.</summary>
    private static bool SkillNotOk(MapInstance map, Elemental ed, int skillId) =>
        ed.Owner.Map == map && Skills.UnitSkill.IsNotOk(map, ed.Owner, skillId);

    /// <summary>elemental_unlocktarget.</summary>
    public static void UnlockTarget(MapInstance map, Elemental ed)
    {
        ed.TargetId = 0;
        if (ed.Map != map) return;
        Combat.StopAttack(map, ed);
        Combat.StopWalking(map, ed, StopFlag.FixPos);
    }

    // ---- the AI (elemental_ai_sub_timer) ----

    internal static void AiTick(MapInstance map, Elemental ed, long tick)
    {
        var sd = ed.Owner;
        if (ed.Map != map || sd.Map != map || sd.Elem != ed) return;
        // SP drain every 10 s
        if (tick - ed.LastSpDrain >= SpDrainMs)
        {
            var sp = ed.Db.Id switch
            {
                ElementalDb.AgniM or ElementalDb.AquaM or ElementalDb.VentusM or ElementalDb.TeraM => 8,
                ElementalDb.AgniL or ElementalDb.AquaL or ElementalDb.VentusL or ElementalDb.TeraL => 11,
                _ => 5,
            };
            if (sd.Character.Sp < sp)
            {
                Delete(map, ed);
                return;
            }
            sd.Character.Sp -= sp; // status_zap(sd, 0, sp)
            EnterSequence.Par(sd, Sp.Sp_, sd.Character.Sp);
            ed.LastSpDrain = tick;
        }
        if (tick - ed.LastThink < MinThinkTime) return;
        ed.LastThink = tick;
        if (ed.Cast.Casting || ed.IsDead) return;
        if (ed.IsWalking && ed.TargetTo == sd.Id) return; // no thinking until near the master
        var viewRange = ed.Sc.Has(Sc.Blind) ? 3 : ed.Db.ViewRange;
        var masterDist = Combat.Distance(sd, ed);
        if (masterDist > MapInstance.AreaSize)
        {
            UnlockTarget(map, ed);
            HomunculusPort.WarpToMaster(map, ed);
            UpdateStatus(sd, Sp.Hp);
            UpdateStatus(sd, Sp.Sp_);
            return;
        }
        if (masterDist > MaxEleDistance)
        {
            if (ed.TargetId != 0) UnlockTarget(map, ed);
            if (ed.CanMoveTick > tick) return;
            var (x, y) = (sd.X, sd.Y);
            if (Spawner.SearchFreeCell(map, ref x, ref y, MinEleDistance, MinEleDistance, 1, 50, map.Data!.Battle) && map.WalkTo(ed, x, y)) return;
        }
        if (ed.Mode != Elemental.ModeAggressive) return;
        var target = ed.Target != 0 ? map.Find(ed.Target) : null;
        if (target is null || target.IsDead)
        {
            target = null;
            var bestDist = int.MaxValue;
            foreach (var bl in map.InSight(ed.X, ed.Y, ed))
            {
                if (bl is not (Player or Mob or Companion) || bl.IsDead || !Combat.CanTarget(ed, bl) || !Combat.IsEnemy(ed, bl)) continue;
                if (bl is Player && !(map.World is { } w && WoeBattle.FlagVs(w, map.Name))) continue; // map_flag_vs
                var d = Combat.Distance(ed, bl);
                if (d < bestDist && Combat.BattleCheckRange(ed, bl, ed.Db.ViewRange))
                {
                    (target, bestDist) = (bl, d);
                    ed.TargetId = bl.Id;
                    ed.MinChase = Math.Min(d + ed.Db.ChaseRange, MapInstance.AreaSize);
                }
            }
        }
        if (target is null)
        {
            UnlockTarget(map, ed);
            return;
        }
        if (Combat.BattleCheckRange(ed, target, viewRange) && map.Random.Next(100) < 2 && Action(map, ed, target, tick)) return;
        if (ed.Target == target.Id && ed.IsAttacking) return;
        if (Combat.BattleCheckRange(ed, target, ed.Status.Rhw.Range))
        {
            Combat.UnitAttack(map, ed, target.Id, 1);
            return;
        }
        if (!map.WalkToBl(ed, target, ed.Status.Rhw.Range, 2)) UnlockTarget(map, ed);
    }

    // ---- moving with the master ----

    /// <summary>unit_remove_map_pc: the elemental leaves the map with its master; the summon clock stops until it is back.</summary>
    public static void OwnerLeftMap(MapInstance map, Player sd)
    {
        if (sd.Elem is not { } ed || ed.Map != map) return;
        ed.LifeTime = ed.Lifetime(map.Now);
        ed.SummonTimer?.Cancel();
        ed.SummonTimer = null;
        ed.SummonDue = null;
        ed.AiTimer?.Cancel();
        ed.AiTimer = null;
        HomunculusPort.RemoveFromMap(ed, VanishType.Teleport);
    }

    /// <summary>clif_parse_LoadEndAck: the elemental appears on the master's cell with the master's speed.</summary>
    public static void OwnerEntered(MapInstance map, Player sd)
    {
        if (sd.Elem is not { } ed || ed.Map is not null) return;
        if (ed.LifeTime <= 0)
        {
            Delete(map, ed);
            return;
        }
        (ed.X, ed.Y, ed.Dir) = (sd.X, sd.Y, sd.Dir);
        Spawn(map, sd, ed);
        ed.Status.Speed = ed.Speed = sd.Speed;
    }

    /// <summary>pc_dead / pc_jobchange / logout: the elemental is deleted.</summary>
    public static void OwnerGone(MapInstance? map, Player sd)
    {
        if (sd.Elem is { } ed) Delete(map, ed);
    }

    // ---- natural regen (status_calc_regen / status_calc_regen_rate / status_natural_heal for BL_ELEM) ----

    /// <summary>status_calc_regen for BL_ELEM (status.cpp:5362-5368): HP and SP a tick.</summary>
    public static (int Hp, int Sp) RegenValues(Elemental ed)
    {
        var st = ed.Status;
        var hp = (int)((st.MaxHp * st.Vit / 10000.0 + 1.0) * 6.0);
        var sp = (int)(st.MaxSp * (st.Int + 10.0) / 750.0 + 1.0);
        return (Math.Clamp(hp, 1, short.MaxValue), Math.Clamp(sp, 1, short.MaxValue));
    }

    /// <summary>status_calc_regen_rate for an elemental (status.cpp:5377-5490): the no-regen statuses and the matching
    /// insignia (level 1) doubling the HP regen.</summary>
    private static (bool Hp, bool Sp, int RateHp, int RateSp) RegenRates(Elemental ed, StatusDb db)
    {
        bool hp = true, sp = true;
        int rateHp = 100, rateSp = 100;
        var sc = ed.Sc;
        if (sc.Empty) return (hp, sp, rateHp, rateSp);
        bool Has(string name) => db.IdOf(name) is >= 0 and var id && sc.Has(id);
        if ((sc.Has(Sc.Poison) && !sc.Has(Sc.SlowPoison)) || (sc.Has(Sc.DPoison) && !sc.Has(Sc.SlowPoison)) || Has("BERSERK")
            || sc.Has(Sc.TrickDead) || sc.Has(Sc.Bleeding) || (db.IdOf("MAGICMUSHROOM") is >= 0 and var mm && sc.Get(mm) is { Val3: 1 })
            || Has("SATURDAYNIGHTFEVER") || Has("REBOUND") || Has("NORECOVER_STATE"))
            hp = sp = false;
        if (Has("DANCING") || sc.Has(Sc.MaximizePower) || (db.IdOf("OBLIVIONCURSE") is >= 0 and var oc && sc.Get(oc) is { Val3: 1 }))
            sp = false;
        if (Has("TENSIONRELAX")) rateHp += 200;
        if (sc.Has(Sc.Magnificat)) rateSp += 100;
        if (OnItsInsignia(ed)) rateHp += 100;
        return (hp, sp, rateHp, rateSp);
    }

    /// <summary>The elemental stands on a level 1 insignia of its own kind (status.cpp:5454-5494; battle.cpp:2582-2619: ATK + 20 %).</summary>
    public static bool OnItsInsignia(Elemental ed) => ed.Db.Id switch
    {
        ElementalDb.AgniS or ElementalDb.AgniM or ElementalDb.AgniL or ElementalDb.Ardor => Skills.SorcererSc.FireInsignia,
        ElementalDb.AquaS or ElementalDb.AquaM or ElementalDb.AquaL or ElementalDb.Diluvio => Skills.SorcererSc.WaterInsignia,
        ElementalDb.VentusS or ElementalDb.VentusM or ElementalDb.VentusL or ElementalDb.Procella => Skills.SorcererSc.WindInsignia,
        ElementalDb.TeraS or ElementalDb.TeraM or ElementalDb.TeraL or ElementalDb.Terremotus or ElementalDb.Serpens => Skills.SorcererSc.EarthInsignia,
        _ => -1,
    } is >= 0 and var insignia && ed.Sc.Get(insignia) is { Val1: 1 };

    /// <summary>status_natural_heal for an elemental (status.cpp:15444-15600): no regen while walking (only mercenaries
    /// keep the HP regen then), none while dead or hidden; the intervals are natural_healhp_interval /
    /// natural_healsp_interval over the rate, less half a heal tick. prev = natural_heal_prev_tick.</summary>
    public static void NaturalHeal(MapInstance map, Elemental ed, long prev)
    {
        if (ed.Map != map || map.Data is not { } data) return;
        var (flagHp, flagSp, rateHp, rateSp) = RegenRates(ed, data.StatusChanges);
        if (ed.IsDead || StatusChange.IsHiding(ed)) flagHp = flagSp = false;
        if (ed.IsWalking) flagHp = false; // BL_ELEM does not recover HP while walking (regen.state.walk is never set for it)
        var (hp, sp) = RegenValues(ed);
        var bc = data.Battle;
        if (flagHp)
        {
            var rate = (int)(bc.Get("natural_healhp_interval", 6000) / (rateHp / 100.0)) - Status.NaturalHeal.Interval / 2;
            if (ed.RegenHpTick + rate <= prev)
            {
                ed.RegenHpTick = prev;
                if (ed.Hp < ed.MaxHp) HealBy(ed, hp, 0);
            }
        }
        else ed.RegenHpTick = prev;
        if (flagSp)
        {
            var rate = (int)(bc.Get("natural_healsp_interval", 8000) / (rateSp / 100.0)) - Status.NaturalHeal.Interval / 2;
            if (ed.RegenSpTick + rate <= prev)
            {
                ed.RegenSpTick = prev;
                if (ed.Sp < ed.MaxSp) HealBy(ed, 0, sp);
            }
        }
        else ed.RegenSpTick = prev;
    }

    // ---- saving (elemental_save / elemental_data_received) ----

    /// <summary>s_elemental as elemental_save fills it (elemental.cpp:149-165).</summary>
    public sealed record SaveData(int EleId, int Class, int Mode, int Hp, int Sp, int MaxHp, int MaxSp, int Atk1, int Atk2, int Matk,
        int Aspd, int Def, int Mdef, int Flee, int Hit, long LifeTime);

    /// <summary>elemental_save: call on the master's map queue. Null when there is nothing to keep (no elemental or no
    /// time left: unit_free deletes the row then, unit.cpp:4191-4199).</summary>
    public static SaveData? Save(Player sd, long now)
    {
        if (sd.Elem is not { } ed || ed.Lifetime(now) <= 0) return null;
        var s = ed.Status;
        return new SaveData(ed.EleId, ed.Db.Id, ed.Mode, ed.Hp, ed.Sp, s.MaxHp, s.MaxSp, s.Rhw.Atk, s.Rhw.Atk2, s.MatkMin,
            ed.AmotionBase, s.Def, s.Mdef, s.Flee, s.Hit, ed.Lifetime(now));
    }

    /// <summary>elemental_data_received for a loaded row: the master gets the elemental back off the map; it spawns at the
    /// master's load end (OwnerEntered). False for an unknown class or a row without time left.</summary>
    public static bool Load(Player sd, GameData data, int unitId, SaveData row)
    {
        if (row.LifeTime <= 0 || data.Elementals.Get(row.Class) is not { } db) return false; // !flag || db == nullptr
        var ed = new Elemental(unitId, sd, db)
        {
            EleId = row.EleId, Mode = row.Mode != 0 ? row.Mode : Elemental.ModePassive, BaseMaxHp = row.MaxHp, BaseMaxSp = row.MaxSp,
            Atk = row.Atk1, Atk2 = row.Atk2, MatkBonus = row.Matk, AmotionBase = row.Aspd, DefBonus = row.Def, MdefBonus = row.Mdef,
            Flee = row.Flee, Hit = row.Hit, LifeTime = row.LifeTime, Dir = sd.Dir,
        };
        ed.Hp = row.Hp;
        ed.Sp = row.Sp;
        Calc(ed, data.Battle); // status_calc_elemental(ed, SCO_FIRST)
        ed.Hp = Math.Min(row.Hp, ed.Status.MaxHp);
        ed.Sp = Math.Min(row.Sp, ed.Status.MaxSp);
        sd.Elem = ed;
        return true;
    }

    // ---- packets ----

    /// <summary>clif_elemental_info: ZC_EL_INIT.</summary>
    public static void SendInfo(Player sd, Elemental ed) =>
        sd.Send(new ZcElInit { Id = (uint)ed.Id, Hp = ed.Hp, MaxHp = ed.MaxHp, Sp = ed.Sp, MaxSp = ed.MaxSp });

    /// <summary>clif_elemental_updatestatus: ZC_EL_PAR_CHANGE for SP_HP, SP_MAXHP, SP_SP, SP_MAXSP.</summary>
    public static void UpdateStatus(Player sd, ushort type)
    {
        if (sd.Elem is not { } ed) return;
        var value = type switch { Sp.Hp => ed.Hp, Sp.MaxHp => ed.MaxHp, Sp.Sp_ => ed.Sp, Sp.MaxSp => ed.MaxSp, _ => 0 };
        sd.Send(new ZcElParChange { Type = type, Value = value });
    }
}
