// Player clones: a monster with a player's name, look, status and skills (@clone / @slaveclone / @evilclone, the clone
// script command). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/mob.cpp mob_is_clone 4556-4563, mob_clone_disabled_skills 4571-4578, mob_clone_spawn 4585-4792 (the entry
//     from the player, the skills, then mob_once_spawn_sub 636-674 and the master / AI / lifetime), mob_clone_delete
//     4794-4806 (called from unit_free, unit.cpp:4127-4128);
//   src/map/pc.cpp jobchange_killclone 10825-10835 (called from pc_jobchange 11017);
//   src/map/status.cpp:3827 (a player's base mode: MD_MASK without MD_ANGRY and MD_TARGETWEAK).
// Differences: the status copied is status_calc_pc run again with the player's status changes set aside (ro_server keeps
// no separate base_status), with no item bonus state; the clone's look is the one Player sends (Character.Class, not the riding
// class); skill_check_condition_castbegin runs with the player's packets held and dropped (rathena sets sd->fd to 0);
// a master on another map is read on its own actor before the spawn (Game API Monster.Clone).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.World;

namespace RoServer.Core.Units;

public static class MobClones
{
    private const int PrTurnUndead = 77, PrMagnus = 79, AlHeal = 28, AllResurrection = 54; // skill_db ids
    private const int MoTripleAttack = 263, TfDouble = 48, GsChainAction = 511;
    private const int InfAttack = 0x01, InfGround = 0x02, InfSelf = 0x04, InfSupport = 0x10; // skill.hpp e_skill_inf
    private const int MdMask = 0x000FFFF; // mmo.hpp:274

    /// <summary>mob_is_clone.</summary>
    public static bool IsClone(Mob md) => md.Data.IsClone;

    /// <summary>mob_clone_disabled_skills.</summary>
    private static bool DisabledSkill(int skillId) => skillId is PrTurnUndead or PrMagnus;

    // Ported from rathena src/map/mob.cpp:4585-4767 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The first half of mob_clone_spawn, on the player's map actor: a mob_db entry made from <paramref name="sd"/> under the
    /// first free clone id. Null when the player is dead and the clone would be a friendly slave, or no id is free.
    /// flag&amp;1: a friendly clone (AI_ATTACK, no looting); mode above 0 replaces the mode.
    /// </summary>
    public static MobData? Build(MapInstance sdMap, Player sd, GameData data, int masterId, int mode, int flag)
    {
        if (sd.IsDead && masterId != 0 && (flag & 1) != 0) return null; // pc_isdead: dead_sit 1
        var bc = data.Battle;
        var c = sd.Character;
        var name = c.Name;

        // sd->base_status: status_calc_pc without the status changes
        var status = sd.WithoutStatusChanges(() => data.Status.Calc(sd));
        status.Bonus = new();
        status.Rhw.Atk2 = status.Dex + status.Rhw.Atk + status.Rhw.Atk2; // Max ATK
        status.Rhw.Atk = status.Dex; // Min ATK
        if (status.Lhw.Atk != 0)
        {
            status.Lhw.Atk2 = status.Dex + status.Lhw.Atk + status.Lhw.Atk2;
            status.Lhw.Atk = status.Dex;
        }
        // base_status->mode of a player (status.cpp:3827)
        var m = (MobMode)(MdMask & ~(int)(MobMode.Angry | MobMode.TargetWeak));
        if (mode > 0) m = (MobMode)mode; // User provided mode.
        else if ((flag & 1) != 0) m &= ~MobMode.Looter; // Friendly Character, remove looting.

        // sd->vd as clif_set_unit_idle sends it for a player (Units/Player.cs Idle)
        var vd = new MobView { PcSprite = true, Sex = c.Sex == "F" ? 0 : 1 };
        vd.Look[MobView.LookBase] = c.Class;
        vd.Look[MobView.LookHair] = c.Hair;
        vd.Look[MobView.LookWeapon] = sd.WeaponLook;
        vd.Look[MobView.LookShield] = sd.ShieldLook;
        vd.Look[MobView.LookHeadTop] = c.HeadTop;
        vd.Look[MobView.LookHeadMid] = c.HeadMid;
        vd.Look[MobView.LookHeadBottom] = c.HeadBottom;
        vd.Look[MobView.LookHairColor] = c.HairColor;
        vd.Look[MobView.LookClothesColor] = c.ClothesColor != 0 && PlayerLook.IgnoresPalette(data, c.Option) ? 0 : c.ClothesColor;
        vd.Look[MobView.LookRobe] = c.Robe;
        vd.Look[MobView.LookBody2] = c.Body;

        var skills = Skills(sdMap, sd, data, flag);
        var area = bc.Get("area_size", MapInstance.AreaSize);
        var id = data.Mobs.AddClone(cloneId => new MobData
        {
            Id = cloneId,
            IsClone = true,
            AegisName = name, // db->sprite
            Name = name,
            JapaneseName = name,
            Level = c.BaseLevel, // status_get_lv
            Status = status,
            Mode = m,
            Race = status.Race,
            Element = status.DefEle,
            ElementLevel = status.EleLv,
            ClientAttackMotion = status.Amotion,
            BaseExp = 1,
            JobExp = 1,
            ViewRange = area, // Let them have the same view-range as players.
            ChaseRange = area, // Min chase of a screen.
            Option = c.Option, // sd->sc.option
            View = vd,
            Skills = skills,
        });
        return id == 0 ? null : data.Mobs.Get(id);
    }

    // Ported from rathena src/map/mob.cpp:4633-4765 (commit 1c33058), GPL-3.0
    /// <summary>The clone's skills: the player's skill tree from the highest id down, MAX_MOBSKILL at most.</summary>
    private static List<MobSkillEntry> Skills(MapInstance sdMap, Player sd, GameData data, int flag)
    {
        var bc = data.Battle;
        var list = new List<MobSkillEntry>();
        var tree = data.SkillTree.Of(sd.Character.Class);
        if (tree.Count == 0) return list;
        var rate = bc.Get("mob_skill_rate", 100);
        var delayRate = bc.Get("mob_skill_delay", 100);
        // We temporarily disable sd's fd so it doesn't receive the messages from skill_check_condition_castbegin
        var held = sd.HeldPackets;
        sd.HeldPackets = [];
        try
        {
            foreach (var skillId in tree.Keys.OrderByDescending(k => k)) // Go Backwards to give better priority to advanced skills.
            {
                if (list.Count >= MobSkillDb.MaxMobSkill) break;
                if (skillId == 0 || data.Skills.Get(skillId) is not { } s || !sd.Skills.TryGetValue(skillId, out var lv) || lv < 1
                    || s.Inf2.Contains("IsWedding") || s.Inf2.Contains("IsGuild") || DisabledSkill(skillId))
                    continue;
                // Normal aggressive mob, disable skills that cannot help them fight against players (those with flags
                // UF_NOMOB and UF_NOPC are specific to always aid players!) [Skotlex]
                if ((flag & 1) == 0 && s.UnitId != 0 && (s.UnitFlag.Contains("NoMob") || s.UnitFlag.Contains("NoPc"))) continue;
                // The clone should be able to cast the skill (e.g. have the required weapon) bugreport:5299)
                if (sdMap.Data is null || !UnitSkill.CheckCastBegin(sdMap, sd, s, lv)) continue;

                var state = MobSkillDb.MssAny;
                var permillage = 500 * rate / 100; // Default chance of all skills: 5%
                var casttime = UnitSkill.CastFix(data, s, lv);
                var delay = 5000 + UnitSkill.DelayFix(data, sd, s, lv);
                var cond1 = MobSkillCond.Always;
                long cond2 = 0;
                var target = MobSkillTarget.Target;
                var duplicateOnSelf = false;
                var inf = s.Inf;
                if ((inf & InfAttack) != 0)
                {
                    target = MobSkillTarget.Target;
                    cond1 = MobSkillCond.Always;
                    state = s.GetRange(lv) > 3 ? MobSkillDb.MssAnyTarget : MobSkillDb.MssBerserk;
                }
                else if ((inf & InfGround) != 0)
                {
                    if (s.Inf2.Contains("IsTrap")) // Traps!
                    {
                        state = MobSkillDb.MssIdle;
                        target = MobSkillTarget.Around2;
                        delay = 60000;
                    }
                    else if (string.Equals(s.UnitTarget, "Enemy", StringComparison.OrdinalIgnoreCase)) // Target Enemy
                    {
                        state = MobSkillDb.MssAnyTarget;
                        target = MobSkillTarget.Target;
                        cond1 = MobSkillCond.Always;
                    }
                    else // Target allies
                    {
                        target = MobSkillTarget.Friend;
                        cond1 = MobSkillCond.FriendHpLtMaxRate;
                        cond2 = 95;
                    }
                }
                else if ((inf & InfSelf) != 0)
                {
                    if (s.Inf2.Contains("NoTargetSelf")) // auto-select target skill.
                    {
                        target = MobSkillTarget.Target;
                        cond1 = MobSkillCond.Always;
                        state = s.GetRange(lv) > 3 ? MobSkillDb.MssAnyTarget : MobSkillDb.MssBerserk;
                    }
                    else // Self skill
                    {
                        target = MobSkillTarget.Self;
                        cond1 = MobSkillCond.MyHpLtMaxRate;
                        cond2 = 90;
                        permillage = 2000;
                        // Delay: Remove the stock 5 secs and add half of the support time.
                        delay += -5000 + (s.GetTime(lv) + s.GetTime2(lv)) / 2;
                        if (delay < 5000) delay = 5000; // With a minimum of 5 secs.
                    }
                }
                else if ((inf & InfSupport) != 0)
                {
                    target = MobSkillTarget.Friend;
                    cond1 = MobSkillCond.FriendHpLtMaxRate;
                    cond2 = 90;
                    if (skillId == AlHeal) permillage = 5000; // Higher skill rate usage for heal.
                    else if (skillId == AllResurrection) cond2 = 1;
                    // Delay: Remove the stock 5 secs and add half of the support time.
                    delay += -5000 + (s.GetTime(lv) + s.GetTime2(lv)) / 2;
                    if (delay < 2000) delay = 2000; // With a minimum of 2 secs.
                    // "duplicate this so it also triggers on self": rathena changes the shared entry to MST_SELF /
                    // MSC_MYHPLTMAXRATE and pushes it twice, so both rows are the self row (mob.cpp:4714-4719)
                    if (list.Count < MobSkillDb.MaxMobSkill)
                    {
                        target = MobSkillTarget.Self;
                        cond1 = MobSkillCond.MyHpLtMaxRate;
                        duplicateOnSelf = true;
                    }
                }
                else
                {
                    switch (skillId) // Certain Special skills that are passive, and thus, never triggered.
                    {
                        case MoTripleAttack:
                        case TfDouble:
                        case GsChainAction:
                            state = MobSkillDb.MssBerserk;
                            target = MobSkillTarget.Target;
                            cond1 = MobSkillCond.Always;
                            permillage = skillId == MoTripleAttack ? 3000 - lv * 100 : lv * 500;
                            delay -= 5000; // Remove the added delay as these could trigger on "all hits".
                            break;
                        default: // Untreated Skill
                            continue;
                    }
                }
                if (rate != 100) permillage = permillage * rate / 100;
                if (delayRate != 100) delay = delay * delayRate / 100;
                var ms = new MobSkillEntry
                {
                    State = state, SkillId = skillId, SkillLv = lv, Permillage = (short)permillage, CastTime = casttime, Delay = delay,
                    Cancel = false, Cond1 = cond1, Cond2 = cond2, Target = target, Emotion = -1, MsgId = 0,
                };
                if (duplicateOnSelf) list.Add(ms);
                list.Add(ms);
            }
        }
        finally
        {
            sd.HeldPackets = held; // We grant the session it's fd value back.
        }
        return list;
    }

    // Ported from rathena src/map/mob.cpp:4769-4791 and 636-674 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The second half of mob_clone_spawn, on the clone's map actor: mob_once_spawn_sub (x or y below 0: a free cell next
    /// to <paramref name="near"/>; outside the map: a random cell), then the special AI, the master and the lifetime.
    /// Null (and the entry deleted) when it cannot spawn.
    /// </summary>
    public static Mob? Spawn(MapInstance map, MobData db, int x, int y, Unit? near, string ev, int masterId, int flag, long durationMs, int unitId,
        MobSummons.MasterStatus? master = null)
    {
        var bc = map.Data!.Battle;
        if (near is not null && (x < 0 || y < 0))
        {
            (x, y) = (near.X, near.Y);
            Spawner.SearchFreeCell(map, ref x, ref y, 1, 1, 0, 50, bc); // map_search_freecell(bl, m, &x, &y, 1, 1, 0)
        }
        if (x <= 0 || x >= map.Cells.Width || y <= 0 || y >= map.Cells.Height)
            Spawner.SearchFreeCell(map, ref x, ref y, -1, -1, 1, 50, bc);
        var md = new Mob(unitId, db, null, Spawner.ParseName("--en--", db), 0, x, y)
        {
            HpBars = bc.Get("monster_hp_bars_info", 1) != 0,
            NpcEvent = ev,
        };
        if ((flag & 1) != 0) md.SpecialAi = MobAiType.Attack; // Friendly Character
        if (masterId != 0) md.MasterId = masterId; // Attach to Master
        if (Spawner.Spawn(map, md) != 0)
        {
            map.Data.Mobs.RemoveClone(db.Id);
            return null;
        }
        // status_calc_mob with a master (flags 8 and 32): its speed and slaves_inherit_mode. map_id2bl finds the master on
        // any map: master gives what was read on its own actor, else it is looked up here.
        if (masterId != 0)
        {
            master ??= map.Find(masterId) is { } mbl ? MobSummons.MasterOf(mbl) : null;
            MobSummons.InheritSpeed(bc, md, master);
            MobSummons.InheritMode(bc, md, md.Data.Mode, master);
        }
        if (durationMs > 0) // Auto Delete after a while.
        {
            md.DeleteTimer?.Cancel();
            md.DeleteTimer = map.Actor.AddTimer(map.Now + durationMs, _ => MobSummons.TimerDelete(map, md));
        }
        return md;
    }

    // Ported from rathena src/map/mob.cpp:4794-4806 (commit 1c33058), GPL-3.0
    /// <summary>mob_clone_delete: the clone's mob_db entry goes with its monster (unit_free).</summary>
    public static void Delete(MapInstance map, Mob md)
    {
        if (md.Data.IsClone) map.Data?.Mobs.RemoveClone(md.Data.Id);
    }

    // Ported from rathena src/map/pc.cpp:10825-10835 and 11017 (commit 1c33058), GPL-3.0
    /// <summary>jobchange_killclone over the player's map: status_kill every clone whose master is the player.</summary>
    public static void KillOnJobChange(MapInstance map, Player sd)
    {
        foreach (var md in map.Units.OfType<Mob>().Where(m => m.MasterId == sd.Id && m.Data.IsClone && !m.IsDead && m.Hp > 0).ToList())
            Combat.StatusDamage(map, null, md, md.Hp, 0, 3);
    }
}
