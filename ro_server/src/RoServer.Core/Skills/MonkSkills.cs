// Monk skills, spirit spheres and combos. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/acolyte/absorbspiritsphere.cpp, asurastrike.cpp, kiexplosion.cpp, kitranslation.cpp,
//     occultimpaction.cpp, ragingquadrupleblow.cpp, ragingthrust.cpp, ragingtrifectablow.cpp, snap.cpp,
//     summonspiritsphere.cpp, throwspiritsphere.cpp and skill_factory_acolyte.cpp:268-295 (MO_BLADESTOP,
//     MO_EXPLOSIONSPIRITS, MO_STEELBODY as StatusSkillImpl);
//   src/map/pc.cpp:863-990 (pc_spiritball_timer, pc_addspiritball, pc_delspiritball), 9904 (pc_dead drops the spheres);
//   src/map/clif.cpp:8518-8568 (clif_spiritball, clif_combo_delay, clif_bladestop), 5854-5884 (clif_skillinfo),
//     clif_snap, 1707 / 4999 / 9866 (the spheres shown on entry);
//   src/map/skill.cpp:2331-2352 (skill_is_combo), 2357-2395 (skill_combo_toggle_inf), 2398-2524 (skill_combo),
//     8406-8476 (castbegin per-skill), 9268-9310 (castbegin sphere check), 9612-9665 (sphere consumption),
//     9995-10019 (requirement changes);
//   src/map/unit.cpp:2111-2129 (combo auto target), 2366 (no stop attack on a combo), 2387-2392 (Asura in a combo);
//   src/map/battle.cpp:7244-7285 (Blade Stop catch, Triple Attack), 3600-3632 (sphere ATK);
//   src/map/status.cpp:2122-2140 (skills usable under Blade Stop), 11127 / 11531-11545 (SC_EXPLOSIONSPIRITS /
//     SC_COMBO values), 13618-13630 / 13697 (SC_BLADESTOP / SC_COMBO end).
//
// Coverage (Monk, job 15):
//   MO_IRONHAND          done (WeaponAttack.AddMastery)
//   MO_SPIRITSRECOVERY   done (Status/NaturalHeal.cs)
//   MO_CALLSPIRITS       done (SC_RAISINGDRAGON is a third-job status)
//   MO_ABSORBSPIRITS     done (players: spheres x7 SP; monsters 20%: 2 SP per level; mob_target not ported)
//   MO_TRIPLEATTACK      done (Renewal 30% on a normal attack, then the combo window)
//   MO_BODYRELOCATION    done (ZC_FASTMOVE, Asura blocked 2 s; free with SC_EXPLOSIONSPIRITS)
//   MO_DODGE             done (StatusCalcPort FLEE)
//   MO_INVESTIGATE       done (is_attack_piercing 2, +50% on a Blade Stopped target)
//   MO_FINGEROFFENSIVE   done (finger_offensive_type 0: one hit of all spheres used)
//   MO_STEELBODY         done (SC_STEELBODY: Renewal damage / 10, speed 200, ASPD -25)
//   MO_BLADESTOP         done (SC_BLADESTOP_WAIT, both units locked, ZC_BLADESTOP, the skills each level allows)
//   MO_EXPLOSIONSPIRITS  done (SC_EXPLOSIONSPIRITS: CRI +7.5+2.5*lv; the SP regen tick is in Status/NaturalHeal.cs)
//   MO_EXTREMITYFIST     done (SP to 0, 3-cell dash, +100% with more than 5 spheres; SC_EXTREMITYFIST blocks SP regen
//                        only where the regen loop checks it: not ported)
//   MO_CHAINCOMBO        done (combo after Triple Attack or under Blade Stop, knuckle doubles)
//   MO_COMBOFINISH       done (combo after Chain Combo; a splash under the Monk link)
//   MO_KITRANSLATION     done (quest skill)
//   MO_BALKYOUNG         done (quest skill: knockback and stun around)
// The Monk link (SC_SPIRIT SL_MONK): combo SP in SoulLinkerSkills.AdjustSp, the Raging Thrust splash, the regen in
// Status/NaturalHeal.cs; SG_FRIEND raises the Triple Attack rate (SC_SKILLRATE_UP).
// Left out: Champion combos (CH_*), spirit spheres of homunculi and charms.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>sc_type values the Monk code uses (status.hpp).</summary>
public static class MonkSc
{
    public const int ExtremityFist = 91, ExplosionSpirits = 92, Combo = 93, BladeStopWait = 94, BladeStop = 95, SteelBody = 136;
}

/// <summary>pc_addspiritball / pc_delspiritball: the spirit spheres of a player, each with its own expiry.</summary>
public static class SpiritBalls
{
    public const int Max = 15; // MAX_SPIRITBALL (map.hpp)

    public static int Count(Unit u) => u is Player p ? p.SkillState.SpiritBall : 0;

    // Ported from rathena src/map/pc.cpp:900-934 (commit 1c33058), GPL-3.0
    public static void Add(MapInstance map, Player sd, int interval, int max)
    {
        var st = sd.SkillState;
        var timers = st.SpiritTimers;
        if (max > Max) max = Max;
        if (st.SpiritBall < 0) st.SpiritBall = 0;
        if (st.SpiritBall != 0 && st.SpiritBall >= max)
        {
            if (timers.Count > 0) { timers[0].Cancel(); timers.RemoveAt(0); }
            st.SpiritBall--;
        }
        TimerHandle? handle = null;
        handle = map.Actor.AddTimer(map.Now + interval, _ => Expire(map, sd, handle!));
        // keep the soonest expiry first
        var i = timers.FindIndex(t => handle.Due < t.Due);
        if (i < 0) timers.Add(handle);
        else timers.Insert(i, handle);
        st.SpiritBall++;
        Send(map, sd);
    }

    // Ported from rathena src/map/pc.cpp:863-893 (commit 1c33058), GPL-3.0
    private static void Expire(MapInstance map, Player sd, TimerHandle handle)
    {
        var st = sd.SkillState;
        var i = st.SpiritTimers.IndexOf(handle);
        if (i < 0 || st.SpiritBall <= 0) return;
        st.SpiritTimers.RemoveAt(i);
        st.SpiritBall--;
        if (sd.Map == map) Send(map, sd);
    }

    /// <summary>pc_delspiritball: the oldest spheres go first. silent = type 1 (no packet).</summary>
    // Ported from rathena src/map/pc.cpp:940-982 (commit 1c33058), GPL-3.0
    public static void Del(MapInstance map, Player sd, int count, bool silent = false)
    {
        var st = sd.SkillState;
        if (st.SpiritBall <= 0) { st.SpiritBall = 0; return; }
        if (count == 0) return;
        if (count > st.SpiritBall) count = st.SpiritBall;
        st.SpiritBall -= count;
        for (var i = 0; i < count && st.SpiritTimers.Count > 0; i++)
        {
            st.SpiritTimers[0].Cancel();
            st.SpiritTimers.RemoveAt(0);
        }
        if (!silent) Send(map, sd);
    }

    /// <summary>clif_spiritball: ZC_SPIRITS to the area (or to one viewer).</summary>
    public static void Send(MapInstance map, Player sd, Player? to = null)
    {
        var packet = new ZcSpirits { Aid = (uint)sd.Id, Num = (short)sd.SkillState.SpiritBall };
        if (to is not null) to.Send(packet);
        else map.SendArea(sd.X, sd.Y, packet);
    }

    /// <summary>The timers belong to the map's actor: keep the time each sphere has left when the player leaves the map.</summary>
    public static void OnLeaveMap(MapInstance map, Player sd)
    {
        var st = sd.SkillState;
        foreach (var t in st.SpiritTimers)
        {
            t.Cancel();
            st.SpiritCarried.Add(Math.Max(1, t.Due - map.Now));
        }
        st.SpiritTimers.Clear();
    }

    /// <summary>On entering a map: restart the carried spheres, show them (clif.cpp:9866) and the others' (clif.cpp:4999).</summary>
    public static void OnEnterMap(MapInstance map, Player sd)
    {
        var st = sd.SkillState;
        if (st.SpiritCarried.Count > 0)
        {
            foreach (var left in st.SpiritCarried)
            {
                TimerHandle? h = null;
                h = map.Actor.AddTimer(map.Now + left, _ => Expire(map, sd, h!));
                st.SpiritTimers.Add(h);
            }
            st.SpiritCarried.Clear();
        }
        if (st.SpiritBall > 0) Send(map, sd);
        foreach (var other in map.Units.OfType<Player>())
            if (other != sd && other.SkillState.SpiritBall > 0 && Combat.CheckDistance(other, sd, 14)) Send(map, other, sd);
    }
}

/// <summary>skill_combo and the SC_COMBO window.</summary>
public static class Combo
{
    /// <summary>skill_is_combo for the skills this server knows (Taekwon and Sura combos are not ported).</summary>
    public static int IsCombo(int skillId) => skillId switch
    {
        SkillIds.MO_CHAINCOMBO or SkillIds.MO_COMBOFINISH or SkillIds.MO_EXTREMITYFIST or SkillIds.HT_POWER => 1,
        _ when ChampionSkills.IsCombo(skillId) => 1, // CH_TIGERFIST, CH_CHAINCRUSH (skill.cpp:2335-2336)
        _ => TaekwonHooks.IsCombo(skillId) is var tk and > 0 ? tk : SuraSkills.IsCombo(skillId), // skill.cpp:2331-2351

    };

    /// <summary>skill_combo_toggle_inf: Asura Strike shows as a self skill while the Combo Finish window is open.</summary>
    // Ported from rathena src/map/skill.cpp:2357-2395 (commit 1c33058), GPL-3.0
    public static void ToggleInf(MapInstance map, Unit bl, int skillId, int inf)
    {
        if (bl is Homunculus hd) { HomunSSkills.ToggleInf(hd, skillId, inf); return; } // skill.cpp:2360-2371
        if (bl is not Player sd) return;
        if (skillId is SkillIds.MO_COMBOFINISH or ChampionSkills.CH_CHAINCRUSH) SkillInfo(map, sd, SkillIds.MO_EXTREMITYFIST, inf); // skill.cpp:2373-2378
        else SuraSkills.ToggleInf(map, sd, skillId, inf); // skill.cpp:2384-2393
    }

    /// <summary>clif_skillinfo: ZC_SKILLINFO_UPDATE2 with the given inf (0 = the database inf).</summary>
    // Ported from rathena src/map/clif.cpp:5854-5884 (commit 1c33058), GPL-3.0
    public static void SkillInfo(MapInstance map, Player sd, int skillId, int inf)
    {
        var data = map.Data!;
        if (data.Skills.Get(skillId) is not { } s) return;
        var lv = sd.Skills.GetValueOrDefault(skillId);
        sd.Send(new ZcSkillinfoUpdate2
        {
            SkillId = (ushort)skillId, Inf = inf == 0 ? s.Inf : inf, Level = (ushort)lv,
            Sp = (ushort)(lv > 0 ? s.Require.Sp[lv - 1] : 0), Range2 = (ushort)SkillTree.Range2(sd, s, Math.Max(lv, 1), data),
            UpFlag = (byte)(lv < data.SkillTree.MaxLevel(skillId, sd.Character.Class, data.Skills) ? 1 : 0),
        });
    }

    /// <summary>skill_combo: end the running window, then open the next one for the skill just used.</summary>
    // Ported from rathena src/map/skill.cpp:2398-2524 (commit 1c33058), GPL-3.0
    public static void Run(MapInstance map, Unit src, Unit dsrc, Unit bl, int skillId, int lv, long tick)
    {
        long duration = 0;
        var nodelay = 0;
        var targetId = bl.Id;
        if (src.Sc.Has(MonkSc.Combo) && !TaekwonHooks.EndsCombo(map, src, skillId) && src == dsrc) StatusChange.End(map, src, MonkSc.Combo); // ground skills are exceptions; the kicks: skill.cpp:2414-2425
        if (src is Player sd)
        {
            var balls = sd.SkillState.SpiritBall;
            switch (skillId)
            {
                case SkillIds.MO_TRIPLEATTACK:
                    if (SkillTree.Check(sd, SkillIds.MO_CHAINCOMBO) > 0 || SkillTree.Check(sd, SuraSkills.SR_DRAGONCOMBO) > 0)
                    { duration = 1; targetId = 0; }
                    break;
                case SkillIds.MO_CHAINCOMBO:
                    if (SkillTree.Check(sd, SkillIds.MO_COMBOFINISH) > 0 && balls >= 1) { duration = 1; targetId = 0; }
                    break;
                case SkillIds.MO_COMBOFINISH or ChampionSkills.CH_TIGERFIST or ChampionSkills.CH_CHAINCRUSH: // skill.cpp:2447-2482
                    if (skillId == SkillIds.MO_COMBOFINISH) TaekwonSkills.FriendPartyCheck(map, sd, skillId, lv); // SG_FRIEND (skill.cpp:2447-2449)
                    if (ChampionSkills.OpensCombo(sd, skillId) == true) { duration = 1; targetId = 0; }
                    break;
                case SkillIds.AC_DOUBLE:
                    if (SkillTree.Check(sd, SkillIds.HT_POWER) > 0) { duration = 2000; nodelay = 1; targetId = 0; }
                    break;
                case StarEmperorSkills.SJ_PROMINENCEKICK: // skill.cpp:2494-2497
                    if (StarEmperorSkills.OpensCombo(sd, skillId)) duration = 1;
                    break;
                case SuraSkills.SR_DRAGONCOMBO or SuraSkills.SR_FALLENEMPIRE: // skill.cpp:2488-2495
                    if (SuraSkills.OpensCombo(sd, skillId)) duration = 1;
                    break;
            }
        }
        else if (src is Homunculus hd) HomunSSkills.ComboWindow(hd, skillId, ref duration, ref nodelay); // other (skill.cpp:2501-2513)
        if (duration == 0) return;
        if (src is Player && duration == 1) duration = src.CanActTick - tick; // auto calc duration
        duration = Math.Max(Combat.StatusOf(src).Amotion, duration); // never less than aMotion
        Start(map, src, skillId, targetId, nodelay, duration);
        map.SendArea(src.X, src.Y, new ZcCombodelay { Aid = (uint)src.Id, Delay = (uint)duration });
    }

    /// <summary>sc_start4(SC_COMBO) with the status.cpp:11531-11545 values: the window gets combo_delay_rate * 300 ms more.</summary>
    public static void Start(MapInstance map, Unit src, int skillId, int targetId, int nodelay, long duration)
    {
        var tick = duration;
        if (nodelay is 0 or 2)
        {
            tick += 300 * (map.Data?.Battle.Get("combo_delay_rate", 100) ?? 100) / 100; // status.cpp:11537-11538
            src.AttackableTime = map.Now + tick;
            if (nodelay == 0) Combat.SetWalkDelay(map, src, map.Now, tick, 1);
        }
        if (StatusChange.Start(map, src, src, MonkSc.Combo, 10000, skillId, targetId, 0, (int)tick, tick, ScStart.NoAvoid))
            ToggleInf(map, src, skillId, InfSelfSkill); // status.cpp:13302 (SC_COMBO start: only the Taekwon cases in rathena)
    }

    /// <summary>unit_skilluse_id2's combo branch: the target a combo skill goes to (null = not a combo use).</summary>
    // Ported from rathena src/map/unit.cpp:2111-2129 (commit 1c33058), GPL-3.0
    public static int? Target(MapInstance map, Unit src, int targetId, SkillData s, int lv)
    {
        if (src.Sc.Get(MonkSc.Combo) is not { } sce || IsCombo(s.Id) == 0
            || (sce.Val1 != s.Id && !(src is Player sd && MonkSkills.CheckCombo(sd, s.Id) && SkillImpls.Get(s.Id)?.CheckCastBegin(map, sd, lv) != false)))
        {
            // auto-select the target of a self skill that can't target the caster (Fallen Empire)
            if (targetId == src.Id && (s.Inf & InfSelfSkill) != 0 && s.Inf2.Contains("NoTargetSelf")) return src.Target;
            return null;
        }
        if (IsCombo(s.Id) == 2 && targetId == src.Id && src.Target > 0) targetId = src.Target;
        else if (sce.Val2 != 0) targetId = sce.Val2;
        else if (targetId == src.Id || src.Target > 0) targetId = src.Target != 0 ? src.Target : targetId;
        if ((s.Inf & InfSelfSkill) != 0 && s.Nk.Contains("NoDamage")) targetId = src.Id; // exploit fix
        return targetId;
    }
}

/// <summary>The Monk skill classes and the sphere checks they need in the generic cast code.</summary>
public static class MonkSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new AbsorbSpiritSphere());
        add(new KiExplosion());
        add(new StatusSkillImpl(SkillIds.MO_BLADESTOP));
        add(new Snap());
        add(new SummonSpiritSphere());
        add(new RagingQuadrupleBlow());
        add(new RagingThrust());
        add(new StatusSkillImpl(SkillIds.MO_EXPLOSIONSPIRITS));
        add(new AsuraStrike());
        add(new ThrowSpiritSphere());
        add(new OccultImpaction());
        add(new KiTranslation());
        add(new StatusSkillImpl(SkillIds.MO_STEELBODY));
        add(new RagingTrifectaBlow());
    }

    /// <summary>The combo part of skill_check_condition_castbegin (skill.cpp:8428-8470): is the skill usable now.</summary>
    public static bool CheckCombo(Player sd, int skillId)
    {
        var combo = sd.Sc.Get(MonkSc.Combo);
        return skillId switch
        {
            SkillIds.MO_CHAINCOMBO => sd.Sc.Has(MonkSc.BladeStop) || combo?.Val1 == SkillIds.MO_TRIPLEATTACK,
            SkillIds.MO_COMBOFINISH => combo?.Val1 == SkillIds.MO_CHAINCOMBO,
            SkillIds.MO_EXTREMITYFIST => sd.Sc.Has(MonkSc.BladeStop) || combo is null || combo.Val1 is SkillIds.MO_COMBOFINISH or ChampionSkills.CH_CHAINCRUSH,
            _ => ChampionSkills.CheckCombo(combo, skillId) ?? true, // skill.cpp:8435-8453
        };
    }

    /// <summary>skill_get_requirement's sphere count with the per-skill changes (skill.cpp:9839, 9995-10019).</summary>
    public static int SpheresRequired(Player sd, SkillData s, int lv)
    {
        var req = s.Require.SpiritBall[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1];
        switch (s.Id)
        {
            case SkillIds.MO_BODYRELOCATION:
                if (sd.Sc.Has(MonkSc.ExplosionSpirits)) req = 0;
                break;
            case SkillIds.MO_EXTREMITYFIST:
                if (sd.Sc.Has(MonkSc.BladeStop)) req--;
                else if (sd.Sc.Has(MonkSc.Combo)) req = sd.SkillState.SpiritBall != 0 ? sd.SkillState.SpiritBall : 1; // RENEWAL
                else if (sd.Sc.Has(SuraSc.RaisingDragon) && sd.SkillState.SpiritBall > 5) req = sd.SkillState.SpiritBall; // all of them (skill.cpp:10014-10015)
                break;
        }
        return InquisitorSkills.SuraSpheres(sd.Sc, s.Id, req); // the faith stages (skill.cpp:10021-10041)
    }

    /// <summary>
    /// The sphere parts of skill_check_condition_castbegin: the per-skill cases (skill.cpp:8406-8476, combos included)
    /// and the generic count check (9268-9310). False = the skill fails (the message is sent here).
    /// </summary>
    public static bool CheckCastBegin(Player sd, SkillData s, int lv)
    {
        if (DragonKnightSkills.IsServantSkill(s.Id)) return DragonKnightSkills.CheckServants(sd, s, lv); // servants, not spheres (skill.cpp:9291-9300)
        if (TaekwonHooks.ChecksSouls(s.Id)) return SoulReaperSkills.CheckSouls(sd, s, lv); // soul spheres (skill.cpp:9268-9288)
        var st = sd.SkillState;
        var req = SpheresRequired(sd, s, lv);
        switch (s.Id)
        {
            case SkillIds.MO_CALLSPIRITS:
                if (st.SpiritBall >= lv + (sd.Sc.Get(SuraSc.RaisingDragon)?.Val1 ?? 0)) { UnitSkill.Fail(sd, s.Id); return false; } // skill.cpp:8406-8409
                break;
            case SkillIds.MO_FINGEROFFENSIVE:
                if (st.SpiritBall > 0 && st.SpiritBall < req) st.SpiritBallOld = req = st.SpiritBall;
                else st.SpiritBallOld = req;
                break;
            case SkillIds.MO_CHAINCOMBO:
            case SkillIds.MO_COMBOFINISH:
            case ChampionSkills.CH_TIGERFIST or ChampionSkills.CH_CHAINCRUSH:
                if (!CheckCombo(sd, s.Id)) return false;
                break;
            case SkillIds.MO_EXTREMITYFIST:
                if (!CheckCombo(sd, s.Id)) return false;
                if (!sd.Sc.Has(MonkSc.BladeStop) && !sd.Sc.Has(MonkSc.Combo) && sd.Map is { } m && !Combat.CanMove(sd, m.Now))
                {
                    UnitSkill.Fail(sd, s.Id); // ST_MOVE_ENABLE does not apply when rooted or in a combo
                    return false;
                }
                st.SpiritBallOld = st.SpiritBall;
                break;
        }
        if (!SuraSkills.CheckSpheres(sd, s, lv, ref req)) return false; // skill.cpp:8416-8422, 8852-8873
        if (req > 0 && st.SpiritBall < req)
        {
            // coins for the Gunslinger line (Rebellion included) (skill.cpp:9302-9306)
            var coins = sd.Map?.Data?.Jobs.Get(sd.Character.Class) is { } job && (job.MapId & JobDb.FirstMask) == JobDb.MapIdGunslinger;
            UnitSkill.Fail(sd, s.Id, coins ? SkillFail.Coins : SkillFail.Spirits, req);
            return false;
        }
        return true;
    }

    /// <summary>skill_consume_requirement's sphere part (skill.cpp:9612-9665).</summary>
    public static void Consume(MapInstance map, Player sd, SkillData s, int lv)
    {
        if (s.Id == SkillIds.MO_KITRANSLATION) return; // only uses spheres when giving them to someone
        if (DragonKnightSkills.IsServantSkill(s.Id)) { DragonKnightSkills.ConsumeServants(map, sd, s, lv); return; } // skill.cpp:9651-9655
        if (TaekwonHooks.UsesSouls(s.Id)) { SoulReaperSkills.ConsumeSouls(map, sd, s, lv); return; } // skill.cpp:9630-9645
        var req = SpheresRequired(sd, s, lv);
        if (req > 0) SpiritBalls.Del(map, sd, req);
        else if (req == -1)
        {
            sd.SkillState.SpiritBallOld = sd.SkillState.SpiritBall;
            SpiritBalls.Del(map, sd, sd.SkillState.SpiritBall);
        }
    }

    /// <summary>status_check_skilluse under SC_BLADESTOP (status.cpp:2122-2140): only the skills its level allows.</summary>
    public static bool BladeStopAllows(Unit src, int skillId)
    {
        if (src.Sc.Get(MonkSc.BladeStop) is not { } bs) return true;
        var lv = bs.Val1;
        return (lv >= 5 && skillId == SkillIds.MO_EXTREMITYFIST) || (lv >= 4 && skillId == SkillIds.MO_CHAINCOMBO)
            || (lv >= 3 && skillId == SkillIds.MO_INVESTIGATE) || (lv >= 2 && skillId == SkillIds.MO_FINGEROFFENSIVE);
    }

    /// <summary>battle_weapon_attack: a normal attack on a unit waiting with Blade Stop locks both (battle.cpp:7244-7265).</summary>
    public static bool CatchBlade(MapInstance map, Unit src, Unit target, long tick)
    {
        if (target.Sc.Get(MonkSc.BladeStopWait) is not { } wait) return false;
        if (src is not Player && !Combat.CheckDistance(src, target, 2)) return false;
        var skillLv = wait.Val1;
        long duration = UnitSkill.Time2(map, SkillIds.MO_BLADESTOP, skillLv);
        if (src is Mob m && m.Data.Class == MobClass.Boss) duration = 2000; // RENEWAL: only 2 seconds for boss monsters (CLASS_BOSS)
        StatusChange.End(map, target, MonkSc.BladeStopWait);
        var srcLv = src is Player sp ? SkillTree.Check(sp, SkillIds.MO_BLADESTOP) : 5;
        if (!StatusChange.Start(map, src, src, MonkSc.BladeStop, 10000, srcLv, 0, 0, target.Id, duration)) return false;
        Combat.ClifDamage(map, src, target, tick, Combat.StatusOf(src).Amotion, 1, 0, 1, DamageType.Normal, 0, false); // display MISS
        map.SendArea(target.X, target.Y, new ZcBladestop { SrcId = (uint)target.Id, TargetId = (uint)src.Id, Flag = 1 });
        StatusChange.Start(map, src, target, MonkSc.BladeStop, 10000, skillLv, 0, 0, src.Id, duration);
        return true;
    }

    /// <summary>battle_weapon_attack: Triple Attack instead of the normal hit (battle.cpp:7267-7285). Null = not triggered.</summary>
    public static DamageLevel? TripleAttack(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src is not Player sd || SkillTree.Check(sd, SkillIds.MO_TRIPLEATTACK) is not (var lv and > 0)) return null;
        var tripleRate = 30; // RENEWAL base rate
        if (sd.Sc.Get(TaekwonSc.SkillRateUp) is { Val1: SkillIds.MO_TRIPLEATTACK } up) // SG_FRIEND (battle.cpp:7274-7277)
        {
            tripleRate += tripleRate * up.Val2 / 100;
            StatusChange.End(map, sd, TaekwonSc.SkillRateUp);
        }
        if (map.Random.Next(100) >= tripleRate) return null;
        // canact_tick here because it doesn't go through skill_castend_id
        if (map.Data!.Skills.Get(SkillIds.MO_TRIPLEATTACK) is { } s)
            sd.CanActTick = Math.Max(tick + UnitSkill.DelayFix(map.Data, sd, s, lv), sd.CanActTick);
        return SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillIds.MO_TRIPLEATTACK, lv, tick, 0) != 0
            ? DamageLevel.Def : DamageLevel.Miss;
    }

    /// <summary>status_change_end(SC_BLADESTOP): the partner is released too (status.cpp:13618-13630).</summary>
    public static void BladeStopEnded(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Val4 == 0) return;
        if (map.Find(e.Val4) is { } other && other.Sc.Get(MonkSc.BladeStop) is { } o)
        {
            o.Val4 = 0;
            StatusChange.End(map, other, MonkSc.BladeStop);
        }
        map.SendArea(bl.X, bl.Y, new ZcBladestop { SrcId = (uint)bl.Id, TargetId = (uint)e.Val4, Flag = 0 });
    }

    /// <summary>battle_get_spiritball_damage (battle.cpp:3600-3632): 3 ATK per sphere, counted per skill.</summary>
    public static int SphereDamage(Unit? src, int skillId, int div)
    {
        if (src is not Player sd) return 0;
        var st = sd.SkillState;
        return skillId switch
        {
            SkillIds.MO_INVESTIGATE => (div + st.SpiritBall) * 3,
            SkillIds.MO_FINGEROFFENSIVE => (st.SpiritBallOld + st.SpiritBall) * 3, // RENEWAL
            SkillIds.MO_EXTREMITYFIST => st.SpiritBallOld * 3,
            _ => st.SpiritBall * 3,
        };
    }

    public sealed class AbsorbSpiritSphere() : SkillImpl(SkillIds.MO_ABSORBSPIRITS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var i = 0;
            // only works on self and enemies; gunslinger coins cannot be removed
            if (target is Player dst && (src == target || Combat.IsEnemy(src, target))
                && !map.Data!.Jobs.IsJob(map.Data.Jobs.Get(dst.Character.Class)?.MapId ?? 0, JobDb.FirstMask, "GUNSLINGER"))
            {
                if (dst.SkillState.SpiritBall > 0)
                {
                    i = dst.SkillState.SpiritBall * 7;
                    SpiritBalls.Del(map, dst, dst.SkillState.SpiritBall);
                }
            }
            else if (target is Mob md && (md.Mode & MobMode.StatusImmune) == 0 && map.Random.Next(100) < 20)
                i = 2 * md.Level; // mob_target not ported
            else
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (i != 0) SkillHelpers.Heal(map, src, 0, i);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, i != 0);
        }
    }

    /// <summary>
    /// Asura Strike whose cast ended on nothing (the target died, left or hid): the spheres and all SP are gone and the monk
    /// moves all the same, except when a Blinding Mist on the monk was the reason.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:5189-5222 (commit 1c33058), GPL-3.0
    public static void AsuraFailed(MapInstance map, Player sd, SkillData s, int lv, Unit? target, long tick)
    {
        if (sd.IsDead || sd.Sc.Has(ProfessorSc.FogWall)) return;
        UnitSkill.Consume(map, sd, s, lv, 1);
        sd.Character.Sp = 0;
        EnterSequence.Par(sd, Sp.Sp_, 0);
        StatusChange.ScStart1(map, sd, sd, MonkSc.ExtremityFist, 100, lv, UnitSkill.Time(map, s.Id, lv));
        StatusChange.End(map, sd, MonkSc.ExplosionSpirits);
        StatusChange.End(map, sd, MonkSc.BladeStop);
        if (target is null || target.Map != map) return;
        AsuraDash(map, sd, SkillUnits.CalcDir(sd.X, sd.Y, target.X, target.Y)); //Move character to target anyway.
        UnitSkill.Damage(map, sd, target, tick, sd.Status.Amotion, 0, 0, 1, s.Id, lv, DamageType.Splash);
    }

    /// <summary>Move 3 cells (From Caster) in the direction of the target.</summary>
    private static void AsuraDash(MapInstance map, Unit src, int dir)
    {
        const int i = 3;
        var x = dir is > 0 and < 4 ? -i : dir > 4 ? i : 0;
        var y = dir is > 2 and < 6 ? -i : dir == 7 || dir < 2 ? i : 0;
        if (!Knockback.MovePos(map, src, src.X + x, src.Y + y, true, true)) return;
        Knockback.Blown(map, src);
        if (src is Player bp) SpiritBalls.Send(map, bp);
    }

    public sealed class AsuraStrike() : WeaponSkillImpl(SkillIds.MO_EXTREMITYFIST)
    {
        public override void BeforeCast(MapInstance map, Unit src, Unit target, int lv, ref int casttime)
        {
            if (src.Sc.Get(MonkSc.Combo)?.Val1 is SkillIds.MO_COMBOFINISH or ChampionSkills.CH_CHAINCRUSH) casttime = -1; // unit.cpp:2387-2392
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
            if (src is Player sd && sd.SkillState.SpiritBallOld > 5) flag |= 1; // RENEWAL: +100% damage
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            if (src is Player p)
            {
                p.Character.Sp = 0; // status_set_sp(src, 0, 0)
                EnterSequence.Par(p, Sp.Sp_, 0);
            }
            StatusChange.ScStart1(map, src, src, MonkSc.ExtremityFist, 100, lv, UnitSkill.Time(map, SkillId, lv));
            StatusChange.End(map, src, MonkSc.ExplosionSpirits);
            StatusChange.End(map, src, MonkSc.BladeStop);
            AsuraDash(map, src, dir);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 700 + (src.Player?.Character.Sp ?? 0) * 10; // sstatus->sp (monsters: 0 here)
            if ((mflag & 1) != 0) ratio *= 2; // more than 5 spirit balls active
            ratio = Math.Min(500000, ratio); // overflow protection
        }
    }

    public sealed class KiExplosion() : SkillImpl(SkillIds.MO_BALKYOUNG)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => d.Blewcount = 0;

        // Passive part of the attack: splash knock-back and stun
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SkillAttack.AreaTemp[1] == target.Id) return;
            Knockback.Blown(map, src, target, map.Data!.Skills.Get(SkillId)!.GetBlewCount(lv), -1, BlownFlag.None);
            SkillAttack.AdditionalEffect(map, src, target, SkillId, lv, (int)BattleFlagType.Misc, DamageLevel.Def, tick);
        }

        // Active part of the attack
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = target.Id; // used in castend_nodamage_id to avoid affecting the target
            if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag) == 0) return;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 700;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if ((attackType & (int)BattleFlagType.Misc) != 0) // 70% base stun chance on the splash
                StatusChange.ScStart1(map, src, target, Sc.Stun, 70, lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    public sealed class KiTranslation() : SkillImpl(SkillIds.MO_KITRANSLATION)
    {
        [ThreadStatic] private static bool _failed; // the impl is shared by every map thread

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _failed = false;
            var data = map.Data!;
            if (src is Player sd && target is Player dst && dst.SkillState.SpiritBall < 5
                && !data.Jobs.IsJob(data.Jobs.Get(dst.Character.Class)?.MapId ?? 0, JobDb.FirstMask, "GUNSLINGER")
                && !data.Jobs.IsJob(data.Jobs.Get(dst.Character.Class)?.MapId ?? 0, JobDb.SecondMask, "REBELLION"))
            {
                var n = SpheresRequired(sd, data.Skills.Get(SkillId)!, lv);
                SpiritBalls.Del(map, sd, n);
                for (var i = 0; i < n; i++) SpiritBalls.Add(map, dst, UnitSkill.Time(map, SkillId, lv), 5);
                return;
            }
            if (src is Player f) UnitSkill.Fail(f, SkillId);
            _failed = true; // SKILL_NOCONSUME_REQ
        }

        public override bool SkipConsume(Unit src) => _failed;
    }

    public sealed class OccultImpaction() : WeaponSkillImpl(SkillIds.MO_INVESTIGATE)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            StatusChange.End(map, src, MonkSc.BladeStop);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv;
            if (target.Unit?.Sc.Has(MonkSc.BladeStop) == true) ratio += ratio / 2;
        }
    }

    public sealed class RagingQuadrupleBlow() : WeaponSkillImpl(SkillIds.MO_CHAINCOMBO)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Player is not null && src.Status.Weapon == WKnuckle) d.Div = -6;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            StatusChange.End(map, src, MonkSc.BladeStop);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 150 + 50 * lv;
            if (src.Player is not null && src.Status.Weapon == WKnuckle) ratio *= 2;
        }
    }

    public sealed class RagingThrust() : WeaponSkillImpl(SkillIds.MO_COMBOFINISH)
    {
        // Soul linked (SL_MONK) it becomes a splash (ragingthrust.cpp:13-23).
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0 && SoulLinkerSkills.HasSpirit(src, SoulLinkerSkills.SL_MONK))
                SkillAttack.ForEachInShootRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, SkillFlag.BctEnemy,
                    t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, flag | SkillFlag.BctEnemy | 1));
            else base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 450 + 50 * lv + src.Status.Str;
            if (src.Unit is { } u) ChampionSkills.EnergyGain(u, ref ratio); // SC_GT_ENERGYGAIN
        }
    }

    public sealed class RagingTrifectaBlow() : WeaponSkillImpl(SkillIds.MO_TRIPLEATTACK)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            base.CastEndDamageId(map, src, target, lv, tick, flag | SkillFlag.Animation);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 20 * lv;
    }

    public sealed class Snap() : SkillImpl(SkillIds.MO_BODYRELOCATION)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (!Knockback.MovePos(map, src, x, y, false, true)) return; // unit_movepos(src, x, y, 2, 1)
            // clif_snap: a disguised caster gets AREA_WOS and its copy (clif.cpp:19947-19953)
            Units.Disguise.SendAreaWos(map, src, src.X, src.Y, new ZcFastmove { Aid = (uint)src.Id, X = (ushort)src.X, Y = (ushort)src.Y },
                c => c.Aid = Units.Disguise.SelfId(src));
            if (src is Player sd) UnitSkill.BlockStart(sd, SkillIds.MO_EXTREMITYFIST, 2000, tick);
        }
    }

    public sealed class SummonSpiritSphere() : SkillImpl(SkillIds.MO_CALLSPIRITS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SpiritBalls.Add(map, sd, UnitSkill.Time(map, SkillId, lv), lv + (sd.Sc.Get(SuraSc.RaisingDragon)?.Val1 ?? 0)); // SC_RAISINGDRAGON raises the limit
        }
    }

    public sealed class ThrowSpiritSphere() : WeaponSkillImpl(SkillIds.MO_FINGEROFFENSIVE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Player is not null && src.Unit?.Map?.Data?.Battle.Get("finger_offensive_type", 0) is > 0) d.Div = 1;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            if (map.Data!.Battle.Get("finger_offensive_type", 0) != 0 && src is Player sd)
                for (var i = 1; i < sd.SkillState.SpiritBallOld; i++)
                    SkillTimers.Add(map, src, tick + i * 200, target.Id, 0, 0, SkillId, lv, (int)BattleFlagType.Weapon, flag);
            StatusChange.End(map, src, MonkSc.BladeStop);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 500 + lv * 200;
            if (target.Unit?.Sc.Has(MonkSc.BladeStop) == true) ratio += ratio / 2;
        }
    }
}
