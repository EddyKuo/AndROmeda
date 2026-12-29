// Monster skills (mob_skill_db), slaves, class change and looting. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/mob.cpp: mob_count_sub 1100-1110, mob_spawn 1192-1205 (the resets), mob_ai_sub_hard_lootsearch 1414-1435 and
//     the loot branch of mob_ai_sub_hard 2008-2022, 2077-2140 (called from Units/MobAi.cs), mob_setlootitem 2511-2524,
//     mob_deleteslave_sub / mob_deleteslave 2639-2662, mob_dead 2961-2965 (the dead skill, run from Battle/Combat.cs
//     StatusDamage before status_change_clear as status.cpp:1694/1729 order it), 3233-3249 and 3424-3435 (the
//     looted items), mob_random_class 3725-3742, mob_class_change 3803-3866, mob_warpslave_sub / mob_warpslave 3899-3926,
//     mob_countslave 3931-3949, mob_summonslave 3982-4058, mob_getfriendhprate_sub / mob_getfriendhprate 4086-4124,
//     mob_getmasterhpltmaxrate 4128-4138, mob_getstatus_sub 4140-4164, mob_getfriendstatus_sub / mob_getfriendstatus
//     4169-4202, mob_chat_display_message 4205-4220, mobskill_delay 4228-4272, mobskill_use 4277-4500, mobskill_event
//     4505-4535, mob_set_delay 4544-4553 (Battle/Combat.cs SetAttackDelay);
//   src/map/battle.cpp: battle_getenemy_sub / battle_getenemy 156-209, the monster events of battle_damage 345-354,
//     SC_IMMUNE_PROPERTY_* of battle_status_block_damage 1305-1378, SC_MAXPAIN of battle_do_reflect 5350-5355 and
//     NPC_MAXPAIN_ATK's damage 5704-5716;
//   src/map/map.cpp: map_search_freecell 1798-1868 (flags 1 and 2);
//   src/map/unit.cpp: unit_walktoxy_nextcell 190-215 (World/MapInstance.cs Step), can_escape 643-646 and 2019-2024,
//     unit_escape 1137-1158, unit_warp
//     1427-1520 for a monster, unit_skilluse_id2 2328-2336 and 2488-2516, unit_skillcastcancel 3459-3464;
//   src/map/skill.cpp: skill_additional_effect 1578-1585 (bClassChange), skill_castend_nodamage_id 4605-4609,
//     skill_castend_id 4908-4913, 5181-5185, 5239, skill_castend_pos 5279-5284, 5368-5372, 5383, the SC_MAXPAIN answer
//     to magic 2883-2889, skill_unit_onplace_timer 7598-7599 (MSC_SKILLUSED, Skills/SkillUnits.cs);
//   src/map/skills/npc/: emotion.cpp, emotionon.cpp, followersummons.cpp, monstersummons.cpp, deathsummon.cpp,
//     metamorphosis.cpp, transformation.cpp, recallslaves.cpp, randommove.cpp, speedup.cpp, npcrun.cpp, talk.cpp,
//     fullheal.cpp, rebirth.cpp, propertyimmune.cpp (castendNoDamageId).
// Differences: the friend / enemy searches walk the map's unit list in its order; a clone's skills are MobData.Skills
// (built by Units/MobClones.cs), a player-look monster picks up with clif_takeitem (mob.cpp:2126-2131); NPC_SPEEDUP lowers Status.Speed (the base status of a monster here); a slave that changes class loses its master's
// speed (status_calc_mob runs without the master flags); md->lootitems exists for monsters whose current database entry is
// MD_LOOTER (rathena keeps the list once allocated); the looted items of a monster killed without rewards (status_kill)
// drop without loot priority; an NPC_MAXPAIN_ATK answer does not answer again (rathena would recurse between two holders).
// Left out: copy_master_mode, the pet egg data of a dropped looted egg, log_pick_mob.
using System.Buffers;
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Units;

public static class MobSkills
{
    public const int RudeAttackedCount = 1;  // mob.cpp:49
    public const int LootItemSize = 10;      // map.hpp:70
    /// <summary>status.hpp sc_type.</summary>
    public const int ScModeChange = 177, ScKeeping = 66, ScBarrier = 67;
    private const int ScCommonMin = 0, ScCommonMax = 11; // SC_STONE .. SC_STONEWAIT
    private const int EtMax = 88;           // clif.hpp emotion_type ET_MAX
    private const int Rc2Treasure = 9;      // map.hpp e_race2
    private const int MscSkillUsed = (int)MobSkillCond.SkillUsed;
    private const int AreaSize = MapInstance.AreaSize;
    /// <summary>skill_db ids of the NPC_* skills ported here.</summary>
    public const int NPC_METAMORPHOSIS = 193, NPC_SUMMONSLAVE = 196, NPC_EMOTION = 197, NPC_TRANSFORMATION = 198, NPC_REBIRTH = 208,
        NPC_SUMMONMONSTER = 209, NPC_RANDOMMOVE = 331, NPC_SPEEDUP = 332, NPC_CALLSLAVE = 352, NPC_RUN = 354, NPC_EMOTION_ON = 474,
        NPC_TALK = 682, NPC_ALLHEAL = 687, NPC_DEATHSUMMON = 718, NPC_IMMUNE_PROPERTY = 754;

    private static BattleConfig Conf(MapInstance map) => Combat.Conf(map);

    private static long Percentage(long a, long b) => b <= 0 ? 0 : a * 100 / b; // get_percentage

    /// <summary>md->db->skill: the rows of the monster's current class.</summary>
    public static IReadOnlyList<MobSkillEntry> Rows(MapInstance map, Mob md) =>
        md.Data.Skills ?? map.Data?.MobSkills.Of(md.Data.Id) ?? MobSkillDb.Empty.Of(0);

    /// <summary>md->db->skill[md->skill_idx], or null when the skill was not picked from the database.</summary>
    public static MobSkillEntry? Row(MapInstance map, Mob md)
    {
        var ms = Rows(map, md);
        return md.SkillIdx >= 0 && md.SkillIdx < ms.Count ? ms[md.SkillIdx] : null;
    }

    /// <summary>mob_spawn: trickcasting, skilldelay and the looted items start empty (mob.cpp:1194-1205).</summary>
    internal static void ResetOnSpawn(Mob md)
    {
        md.TrickCasting = 0;
        Array.Clear(md.SkillDelay);
        md.LootItems.Clear();
        md.SkillIdx = -1;
    }

    // Ported from rathena src/map/mob.cpp:4205-4220 and clif.cpp clif_messagecolor_target 9781-9802 (commit 1c33058), GPL-3.0
    /// <summary>mob_chat_display_message: "name : message" in the chat color to the area (AREA_CHAT_WOC).</summary>
    public static bool ChatDisplay(MapInstance map, Mob md, int msgId)
    {
        if (map.Data?.MobSkills.Chat(msgId) is not { } mc) return false;
        var name = md.Name;
        var unique = name.IndexOf('#');
        if (unique >= 0) name = name[..unique]; // discard extra name identifier if present
        var text = Encoding.Latin1.GetBytes(name + " : " + mc.Message + "\0");
        if (text.Length > 256 - 12) text = text[..(256 - 12)]; // CHAT_SIZE_MAX - 12, cut without a NUL as rathena does
        var color = (mc.Color & 0x0000FF) << 16 | (mc.Color & 0x00FF00) | (mc.Color & 0xFF0000) >> 16; // RGB to BGR
        var p = new ZcNpcChat { Gid = (uint)md.Id, Color = color, Message = text };
        foreach (var u in map.ForRange(md.X, md.Y, AreaSize)) // AREA_CHAT_WOC: players around who are not in a chat room
            if (u is Player sd && sd.OnMap && Social.SocialState.Of(sd).ChatId == 0 && MapInstance.InArea(sd.X, sd.Y, md.X, md.Y, AreaSize - 5))
                sd.Send(p);
        return true;
    }

    // Ported from rathena src/map/mob.cpp:4228-4272 (commit 1c33058), GPL-3.0
    /// <summary>mobskill_delay: on cast end and cast cancel the picked skill (every row of it) waits its delay.</summary>
    public static void Delay(MapInstance map, Mob md, long tick)
    {
        if (md.SkillIdx < 0) return; // used by a script: no delay
        var ms = Rows(map, md);
        if (ms.Count == 0 || md.SkillIdx >= ms.Count) return;
        var skillId = ms[md.SkillIdx].SkillId;
        if ((Conf(map).Get("monster_ai", 0) & 0x200) == 0)
        {
            // the delay of the first row of the skill that fits the current state; none when the state changed meanwhile
            var delay = 0;
            var state = (int)md.SkillState;
            foreach (var e in ms)
            {
                if (e.SkillId != skillId) continue;
                if (e.State == state || e.State == MobSkillDb.MssAny
                    || (e.State == MobSkillDb.MssAnyTarget && md.TargetId != 0 && state != MobSkillDb.MssLoot))
                {
                    delay = e.Delay;
                    break;
                }
            }
            for (var i = 0; i < ms.Count; i++)
                if (ms[i].SkillId == skillId) md.SkillDelay[i] = tick + delay;
        }
        else md.SkillDelay[md.SkillIdx] = tick + ms[md.SkillIdx].Delay;
    }

    // Ported from rathena src/map/mob.cpp:4277-4500 (commit 1c33058), GPL-3.0
    /// <summary>
    /// mobskill_use: try the monster's skills from the database for an event (-1: the periodic check, -2: any damage,
    /// else an MSC_* condition, MSC_SKILLUSED with the skill id in the high 16 bits). True when one was used.
    /// </summary>
    public static bool Use(MapInstance map, Mob md, long tick, int ev, long damage = 0)
    {
        if (map.Data is not { } data || md.Map != map) return false;
        var bc = data.Battle;
        var ms = md.Data.Skills ?? data.MobSkills.Of(md.Data.Id);
        if (bc.Get("mob_skill_rate", 100) == 0 || md.Cast.Timer is not null || ms.Count == 0 || (md.Mode & MobMode.NoCast) != 0)
            return false;
        // Monsters check their non-attack-state skills once per second, but we ignore this for events for now
        if (ev == -1) md.LastSkillCheck = tick;
        var ai = bc.Get("monster_ai", 0);
        Unit? fbl = null; // the friend: a player or a monster
        Mob? fmd = null;
        var i = (ai & 0x100) != 0 ? map.Random.Next(ms.Count) : 0; // pick a starting position and loop from that
        for (var n = 0; n < ms.Count; i++, n++)
        {
            if (i == ms.Count) i = 0;
            var e = ms[i];
            if (tick - md.SkillDelay[i] < 0) continue;
            var c2 = e.Cond2;
            var state = (int)md.SkillState;
            if (e.State != state)
            {
                // ANYTARGET works with any state as long as there's a target
                if (!(state != MobSkillDb.MssDead && (e.State == MobSkillDb.MssAny
                    || (e.State == MobSkillDb.MssAnyTarget && md.TargetId != 0 && state != MobSkillDb.MssLoot))))
                    continue;
            }
            if (map.Random.Next(10000) > e.Permillage) continue;

            var flag = false;
            if ((int)e.Cond1 == ev) flag = true; // trigger skill
            else if (e.Cond1 == MobSkillCond.SkillUsed)
                flag = (ev & 0xffff) == MscSkillUsed && ((ev >> 16) == c2 || c2 == 0);
            else if (e.Cond1 == MobSkillCond.GroundAttacked && damage > 0)
                flag = (ev & 0xffff) == MscSkillUsed && ((data.Skills.Get(ev >> 16)?.Inf ?? 0) & 0x02) != 0; // INF_GROUND_SKILL
            else if (e.Cond1 == MobSkillCond.DamagedGt && damage > 0 && (ev & 0xffff) != MscSkillUsed)
                flag = damage > c2;
            else if (ev == -1)
            {
                // avoid the defined events here: "hyper-active skill use" from the many calls in battle
                switch (e.Cond1)
                {
                    case MobSkillCond.Always: flag = true; break;
                    case MobSkillCond.MyHpLtMaxRate: flag = Percentage(md.Hp, md.MaxHp) <= c2; break;
                    case MobSkillCond.MyHpInRate:
                    {
                        var r = Percentage(md.Hp, md.MaxHp);
                        flag = r >= c2 && r <= e.Val[0];
                        break;
                    }
                    case MobSkillCond.MyStatusOn:
                    case MobSkillCond.MyStatusOff:
                        flag = !md.Sc.Empty && StatusSub(md, e.Cond1, (int)c2);
                        break;
                    case MobSkillCond.FriendHpLtMaxRate: flag = (fbl = FriendHpRate(map, md, 0, c2)) is not null; break;
                    case MobSkillCond.FriendHpInRate: flag = (fbl = FriendHpRate(map, md, c2, e.Val[0])) is not null; break;
                    case MobSkillCond.FriendStatusOn:
                    case MobSkillCond.FriendStatusOff:
                        flag = (fmd = FriendStatus(map, md, e.Cond1, (int)c2)) is not null;
                        break;
                    case MobSkillCond.SlaveLt: flag = CountSlave(map, md) < c2; break;
                    case MobSkillCond.AttackPcGt: flag = md.TargetCount > c2; break; // unit_counttargeted
                    case MobSkillCond.SlaveLe: flag = CountSlave(map, md) <= c2; break;
                    case MobSkillCond.AttackPcGe: flag = md.TargetCount >= c2; break;
                    case MobSkillCond.AfterSkill: flag = md.AfterSkillId == c2; break;
                    case MobSkillCond.RudeAttacked:
                        flag = md.AttackedCount >= RudeAttackedCount;
                        if (flag) md.AttackedCount = 0; // reset after the condition is met
                        break;
                    case MobSkillCond.MasterHpLtMaxRate: flag = (fbl = MasterHpLtMaxRate(map, md, c2)) is not null; break;
                    case MobSkillCond.MasterAttacked:
                        flag = md.MasterId > 0 && (fbl = map.Find(md.MasterId)) is not null && fbl.TargetCount > 0;
                        break;
                    case MobSkillCond.Alchemist:
                        flag = md.SpecialAi != MobAiType.None && md.TrickCasting == 0 && md.Hp < md.MaxHp;
                        break;
                    case MobSkillCond.MobNearbyGt: flag = CountMobs(map, md, AreaSize) > c2; break;
                    case MobSkillCond.TrickCasting: flag = md.TrickCasting > 0; break;
                }
            }
            if (!flag) continue; // skill requisite failed to be fulfilled

            var sk = data.Skills.Get(e.SkillId);
            if (sk is null) continue;
            var range = SkillTree.Range2(md, sk, e.SkillLv, data);
            Unit? bl;
            if (UnitSkill.CastTypeOf(sk) == CastType.Ground)
            {
                switch (e.Target)
                {
                    case MobSkillTarget.Random: bl = GetEnemy(map, md, range); break; // a random enemy within skill range
                    case MobSkillTarget.Target or MobSkillTarget.Around5 or MobSkillTarget.Around6 or MobSkillTarget.Around7
                        or MobSkillTarget.Around8:
                        bl = md.TargetId != 0 ? map.Find(md.TargetId) : null;
                        break;
                    case MobSkillTarget.Master:
                        bl = md.MasterId != 0 ? map.Find(md.MasterId) : md;
                        bl ??= fbl ?? fmd ?? (Unit)md; // falls through to MST_FRIEND
                        break;
                    case MobSkillTarget.Friend: bl = fbl ?? fmd ?? (Unit)md; break;
                    default: bl = md; break;
                }
                if (bl is null)
                {
                    if ((ai & 0x1000) != 0) continue;
                    break;
                }
                int x = bl.X, y = bl.Y;
                // Look for an area to cast the spell around...
                if (e.Target >= MobSkillTarget.Around5)
                {
                    var j = e.Target >= MobSkillTarget.Around1 ? e.Target - MobSkillTarget.Around1 + 1 : e.Target - MobSkillTarget.Around5 + 1;
                    FreeCell(map, md, ref x, ref y, j, j, 3);
                }
                md.SkillIdx = i;
                if (!Combat.BattleCheckRange(md, bl, range) || !UnitSkill.UsePos(map, md, x, y, e.SkillId, e.SkillLv, e.CastTime, e.Cancel))
                {
                    if ((ai & 0x1000) != 0) continue;
                    break;
                }
            }
            else
            {
                // Targetted skill
                switch (e.Target)
                {
                    case MobSkillTarget.Random: bl = GetEnemy(map, md, range); break;
                    case MobSkillTarget.Target:
                        bl = md.TargetId != 0 ? map.Find(md.TargetId) : null;
                        // Monsters that cannot attack put their last attacker as target
                        if (bl is null && (md.Mode & MobMode.CanAttack) == 0 && md.AttackedId != 0) bl = map.Find(md.AttackedId);
                        break;
                    case MobSkillTarget.Master:
                        bl = md.MasterId != 0 ? map.Find(md.MasterId) : md;
                        bl ??= fbl ?? fmd ?? (Unit)md; // falls through to MST_FRIEND, then to self
                        break;
                    case MobSkillTarget.Friend: bl = fbl ?? fmd ?? (Unit)md; break;
                    default: bl = md; break;
                }
                if (bl is null)
                {
                    if ((ai & 0x1000) != 0) continue;
                    break;
                }
                md.SkillIdx = i;
                if (!Combat.BattleCheckRange(md, bl, range) || !UnitSkill.UseId(map, md, bl.Id, e.SkillId, e.SkillLv, e.CastTime, e.Cancel))
                {
                    if ((ai & 0x1000) != 0) continue;
                    break;
                }
            }
            // Skill used. Post-setups...
            if (e.MsgId != 0) ChatDisplay(map, md, e.MsgId);
            return true;
        }
        // No skill was used.
        md.SkillIdx = -1;
        return false;
    }

    // Ported from rathena src/map/mob.cpp:4505-4535 (commit 1c33058), GPL-3.0
    /// <summary>mobskill_event: flag -1 is MSC_CASTTARGETED, MSC_SKILLUSED|(id&lt;&lt;16), else the BF_* attack type.</summary>
    public static bool Event(MapInstance map, Mob md, Unit src, long tick, int flag, long damage = 0)
    {
        if (md.Map != map || md.Hp == 0) return false;
        var targetId = md.TargetId;
        if (targetId == 0 || Conf(map).Get("mob_changetarget_byskill", 0) != 0) md.TargetId = src.Id;
        bool res;
        if (flag == -1) res = Use(map, md, tick, (int)MobSkillCond.CastTargeted);
        else if ((flag & 0xffff) == MscSkillUsed) res = Use(map, md, tick, flag, damage);
        else if ((flag & BfShort) != 0) res = Use(map, md, tick, (int)MobSkillCond.ClosedAttacked, damage);
        else if ((flag & BfLong) != 0 && (flag & BfMagic) == 0) res = Use(map, md, tick, (int)MobSkillCond.LongRangeAttacked, damage); // not magic
        else res = damage > 0 && Use(map, md, tick, -2, damage); // any other damage, without the other triggers
        if (!res) md.TargetId = targetId; // restore the previous target only if no skill was used
        else if (!Combat.IsEnemy(md, src)) md.TargetId = targetId; // otherwise unlock a target that is no enemy
        return res;
    }

    /// <summary>The event value of MSC_SKILLUSED for a skill: MSC_SKILLUSED | (skill_id &lt;&lt; 16).</summary>
    public static int SkillUsedEvent(int skillId) => MscSkillUsed | (skillId << 16);

    /// <summary>battle_damage (battle.cpp:345-354): the hit connected on a living monster.</summary>
    public static void OnDamaged(MapInstance map, Mob md, Unit src, long tick, int attackType, int skillId, long damage)
    {
        if (damage > 0) Event(map, md, src, tick, attackType, damage);
        if (skillId > 0 && md.Map == map && !md.IsDead) Event(map, md, src, tick, MscSkillUsed | (skillId << 16), damage);
    }

    /// <summary>skill_castend_nodamage_id (skill.cpp:4605-4609): a no-damage skill on a monster.</summary>
    public static void NoDamageSkillUsed(MapInstance map, Mob md, Unit src, int skillId, long tick)
    {
        if (Conf(map).Get("exp_bonus_nodamage_attacker", 0) != 0 && src is Player sp) md.LogDamage(sp.CharId, 0); // counts as an attacker
        Event(map, md, src, tick, MscSkillUsed | (skillId << 16));
    }

    // Ported from rathena src/map/unit.cpp:2488-2516 (commit 1c33058), GPL-3.0
    /// <summary>A player starts casting at a monster: MSC_CASTTARGETED, and the cast sensors lock on the caster.</summary>
    public static void CastTargeted(MapInstance map, Mob md, Unit src, long tick)
    {
        Event(map, md, src, tick, -1);
        var mode = md.Mode;
        if ((mode & (MobMode.CastSensorIdle | MobMode.CastSensorChase)) == 0 || !Combat.IsEnemy(md, src)) return;
        switch (md.SkillState)
        {
            case MobSkillState.Rush:
            case MobSkillState.Follow:
                if ((mode & MobMode.CastSensorChase) == 0) break;
                md.TargetId = src.Id;
                md.Aggressive = (mode & MobMode.Angry) != 0;
                break;
            case MobSkillState.Idle:
            case MobSkillState.Walk:
                if ((mode & MobMode.CastSensorIdle) == 0) break;
                md.TargetId = src.Id;
                md.Aggressive = (mode & MobMode.Angry) != 0;
                break;
        }
    }

    /// <summary>unit_skilluse_id2 (unit.cpp:2328-2336): a summoned slave with a special AI does not summon or teleport.</summary>
    public static bool SummonBlocked(Unit src, int skillId) =>
        src is Mob { MasterId: not 0, SpecialAi: not MobAiType.None }
        && skillId is NPC_SUMMONSLAVE or NPC_SUMMONMONSTER or NPC_DEATHSUMMON or SkillIds.AL_TELEPORT;

    /// <summary>skill_castend_id / skill_castend_pos: the row's emotion once the cast ends, even when the skill fails.</summary>
    public static void CastEndEmotion(MapInstance map, Mob md)
    {
        if (Row(map, md) is { Emotion: >= 0 and < EtMax } e)
            map.SendArea(md.X, md.Y, new ZcEmotion { Gid = md.Id, Type = (byte)e.Emotion }); // clif_emotion
    }

    /// <summary>
    /// The end of skill_castend_id / skill_castend_pos for a monster: skill_idx = -1; a used skill stays for MSC_AFTERSKILL,
    /// a failed one is cleared (ud->skill_id = 0).
    /// </summary>
    public static void CastEndDone(Mob md, bool ok, int skillId)
    {
        md.SkillIdx = -1;
        md.AfterSkillId = ok ? skillId : 0;
    }

    /// <summary>unit_skillcastcancel (unit.cpp:3459-3464): DELAY_EVENT_CASTCANCEL, then skill_idx = -1.</summary>
    public static void CastCancelled(MapInstance map, Mob md, int skillId)
    {
        md.AfterSkillId = skillId; // ud->skill_id is not cleared by a cancel
        Combat.SetAttackDelay(map, md, map.Now, Combat.DelayEvent.CastCancel);
        md.SkillIdx = -1;
    }

    /// <summary>mob_dead (mob.cpp:2961-2965): with 1 HP and the dead state, try the dead skills once.</summary>
    public static void DeadSkill(MapInstance map, Mob md, long tick)
    {
        var hp = md.Hp;
        md.Hp = 1;
        md.SetState(MobSkillState.Dead);
        Use(map, md, tick, -1);
        md.Hp = hp;
    }

    /// <summary>status_db.hasSCF(sc, SCF_MOBLOSETARGET): a status that makes monsters drop their target.</summary>
    public static bool LosesTarget(MapInstance map, Mob md)
    {
        if (md.Sc.Empty || map.Data is not { } data) return false;
        foreach (var e in md.Sc.All)
            if (data.StatusChanges.Get(e.Type)?.Flags.Contains("MobLoseTarget") == true) return true;
        return false;
    }

    /// <summary>The walking skill check of unit_walktoxy_nextcell (unit.cpp:194-215). True when the walk stopped.</summary>
    public static bool WalkStep(MapInstance map, Mob md, long tick, out bool resend)
    {
        resend = false;
        if (md.ForceWalk || tick - md.LastSkillCheck <= MobAi.MobSkillInterval - md.Status.Speed / 2 || !Use(map, md, tick, -1))
            return false;
        var used = md.Cast.SkillId != 0 ? md.Cast.SkillId : md.AfterSkillId;
        if ((used != NPC_SPEEDUP || md.TrickCasting == 0) // stop only when trickcasting expired
            && used != NPC_EMOTION && used != NPC_EMOTION_ON // NPC_EMOTION doesn't make the monster stop
            && md.SkillState != MobSkillState.Walk) // walk skills are supposed to be used while walking
        {
            map.StopWalking(md, sendStop: true); // skill used, abort walking (clif_fixpos)
            return true;
        }
        resend = true; // resend the walk packet for a proper Self Destruction display
        return false;
    }

    // ---- friends, masters and slaves

    // Ported from rathena src/map/mob.cpp:4086-4124 (commit 1c33058), GPL-3.0
    /// <summary>
    /// mob_getfriendhprate: the first non-enemy within 8 cells (players for summons) whose HP % is in [min, max];
    /// itself only with monster_ai&amp;0x10.
    /// </summary>
    private static Unit? FriendHpRate(MapInstance map, Mob md, long min, long max)
    {
        var players = md.SpecialAi != MobAiType.None; // summoned creatures look after players
        var self = (Conf(map).Get("monster_ai", 0) & 0x10) != 0;
        // map_foreachinallrange(..., md, 8, type): the square around it, in the order map.Units had cut to it (perf48)
        foreach (var bl in map.ForRange(md.X, md.Y, 8, others: players, mobs: !players))
        {
            if (players ? bl is not Player : bl is not Mob) continue;
            if (bl.Id == md.Id && !self) continue;
            if (!Combat.CheckDistance(md, bl, 8) || Combat.IsEnemy(md, bl)) continue;
            var rate = Percentage(Combat.Hp(bl), Combat.MaxHp(bl));
            if (rate >= min && rate <= max) return bl;
        }
        return null;
    }

    // Ported from rathena src/map/mob.cpp:4128-4138 (commit 1c33058), GPL-3.0
    private static Unit? MasterHpLtMaxRate(MapInstance map, Mob md, long rate) =>
        md.MasterId > 0 && map.Find(md.MasterId) is { } bl && Percentage(Combat.Hp(bl), Combat.MaxHp(bl)) < rate ? bl : null;

    // Ported from rathena src/map/mob.cpp:4140-4164 (commit 1c33058), GPL-3.0
    /// <summary>mob_getstatus_sub: SC_NONE (-1) stands for any of the common ailments.</summary>
    private static bool StatusSub(Mob md, MobSkillCond cond, int type)
    {
        bool found;
        if (type == -1)
        {
            found = false;
            for (var sc = ScCommonMin; sc <= ScCommonMax; sc++)
                if (md.Sc.Has(sc)) { found = true; break; }
        }
        else found = md.Sc.Has(type);
        return cond switch
        {
            MobSkillCond.MyStatusOn or MobSkillCond.FriendStatusOn => found,
            MobSkillCond.MyStatusOff or MobSkillCond.FriendStatusOff => !found,
            _ => false,
        };
    }

    // Ported from rathena src/map/mob.cpp:4169-4202 (commit 1c33058), GPL-3.0
    /// <summary>mob_getfriendstatus: the last non-enemy monster within 8 cells that fits (itself only with monster_ai&amp;0x10).</summary>
    private static Mob? FriendStatus(MapInstance map, Mob md, MobSkillCond cond, int type)
    {
        Mob? fr = null;
        var self = (Conf(map).Get("monster_ai", 0) & 0x10) != 0;
        foreach (var bl in map.ForRange(md.X, md.Y, 8, others: false))
        {
            if (bl is not Mob m || !Combat.CheckDistance(md, m, 8)) continue;
            if (m.Id == md.Id && !self) continue;
            if (Combat.IsEnemy(md, m)) continue;
            if (StatusSub(m, cond, type)) fr = m;
        }
        return fr;
    }

    /// <summary>map_foreachinallrange(mob_count_sub) without monster ids: every monster in range, itself included.</summary>
    private static int CountMobs(MapInstance map, Mob md, int range) =>
        map.UnitsInRange(md.X, md.Y, range, others: false).Count(u => u is Mob && Combat.CheckDistance(md, u, range));

    // Ported from rathena src/map/mob.cpp:3931-3949 (commit 1c33058), GPL-3.0
    /// <summary>mob_countslave: the monsters on the map whose master is bl.</summary>
    public static int CountSlave(MapInstance map, Unit bl)
    {
        var n = 0;
        foreach (var u in map.ForMap(others: false)) // map_foreachinmap(..., BL_MOB): the monster blocks only, no copy (perf48)
            if (u is Mob m && m.MasterId == bl.Id) n++;
        return n;
    }

    // Ported from rathena src/map/mob.cpp:2639-2662 (commit 1c33058), GPL-3.0
    /// <summary>mob_deleteslave: the slaves die with their master (status_kill).</summary>
    public static void DeleteSlaves(MapInstance map, Mob md)
    {
        foreach (var u in map.Units.ToList())
            if (u is Mob m && m.MasterId > 0 && m.MasterId == md.Id && !m.IsDead && m.Map == map)
                Combat.StatusDamage(map, null, m, m.Hp, 0, 3); // status_kill
    }

    // Ported from rathena src/map/mob.cpp:3899-3926 (commit 1c33058), GPL-3.0
    /// <summary>mob_warpslave: the slaves teleport to a random cell within range of their master.</summary>
    public static int WarpSlave(MapInstance map, Unit master, int range)
    {
        if (range < 1) range = 1; // min range needed to avoid crashes and stuff
        var n = 0;
        foreach (var u in map.Units.ToList())
        {
            if (u is not Mob md || md.MasterId != master.Id) continue;
            int x = 0, y = 0;
            FreeCell(map, master, ref x, ref y, range, range, 0);
            UnitWarp(map, md, x, y);
            n++;
        }
        return n;
    }

    // Ported from rathena src/map/mob.cpp:3982-4058 (commit 1c33058), GPL-3.0
    /// <summary>mob_summonslave: summon amount monsters from value[] in turn (NPC_SUMMONSLAVE makes them slaves).</summary>
    public static void SummonSlave(MapInstance map, Mob md2, int[] value, int amount, int skillId)
    {
        if (map.Data is not { } data) return;
        if (data.Mobs.Get(value[0]) is null) return;
        md2.CanSummon = true; // flags this monster is able to summon
        var count = 0;
        while (count < 5 && count < value.Length && data.Mobs.Get(value[count]) is not null) count++;
        if (count < 1) return;
        var k = 0;
        if (amount > 0 && amount < count)
        {
            // do not start on 0, pick some random sub subset
            k = map.Random.Next(count);
            amount += k; // increase final value by same amount to preserve total number to summon
        }
        long hpRate = 0;
        if (Conf(map).Get("monster_class_change_full_recover", 1) == 0 && skillId is NPC_TRANSFORMATION or NPC_METAMORPHOSIS)
            hpRate = Percentage(md2.Hp, md2.MaxHp);
        var names = Conf(map).Get("override_mob_names", 0) == 1 ? "--en--" : "--ja--";
        var hpBars = Conf(map).Get("monster_hp_bars_info", 1) != 0;
        for (; k < amount; k++)
        {
            if (data.Mobs.Get(value[k % count]) is not { } mob) continue; // round-robin
            int x = md2.X, y = md2.Y;
            if (skillId == NPC_DEATHSUMMON || !FreeCell(map, md2, ref x, ref y, MobSummons.MobSlaveDistance, MobSummons.MobSlaveDistance, 0))
            {
                x = md2.X;
                y = md2.Y;
            }
            // data.state.size = md2->special_state.size (mob.cpp:3995): every summon has the summoner's size
            var md = new Mob(map.World?.NewUnitId() ?? NextLocalId(), mob, null, Spawner.ParseName(names, mob), 0, x, y)
            {
                HpBars = hpBars, SpecialSize = md2.SpecialSize,
            };
            if (skillId == NPC_SUMMONSLAVE)
            {
                md.MasterId = md2.Id;
                md.SpecialAi = md2.SpecialAi;
            }
            if (Spawner.Spawn(map, md) != 0) continue;
            if (hpRate != 0) md.Hp = (int)(md.MaxHp * hpRate / 100); // scale HP
            // status_calc_mob with the master (slaves_inherit_speed) and status_calc_slave_mode, NPC_SUMMONSLAVE only
            if (skillId == NPC_SUMMONSLAVE) MobSummons.ApplyMasterStatus(map, md, md2, skillId, 0);
            UnitSkill.NoDamage(map, md, md, skillId, amount); // clif_skill_nodamage(md, md, skill_id, amount)
        }
    }

    private static int _localId = 0x6800_0000;
    private static int NextLocalId() => Interlocked.Increment(ref _localId); // maps without a world (tests)

    // Ported from rathena src/map/mob.cpp:3725-3742 (commit 1c33058), GPL-3.0
    /// <summary>mob_random_class: one of the first valid ids of value (count 0: up to 5).</summary>
    public static int RandomClass(GameData data, IRandom rnd, int[] value, int count)
    {
        if (count < 1)
        {
            count = 0;
            while (count < 5 && count < value.Length && data.Mobs.Get(value[count]) is not null) count++;
            if (count < 1) return 0; // nothing found
        }
        else if (data.Mobs.Get(value[0]) is null) return 0;
        var id = value[rnd.Next(count)]; // pick a random value, hoping it exists
        return data.Mobs.Get(id) is not null ? id : 0;
    }

    // Ported from rathena src/map/mob.cpp:3803-3866 (commit 1c33058), GPL-3.0
    /// <summary>mob_class_change: the monster becomes another one on the spot.</summary>
    public static bool ClassChange(MapInstance map, Mob md, int mobId)
    {
        if (md.Map != map || map.Data is not { } data) return false;
        if (mobId == 0 || data.Mobs.Get(mobId) is not { } db) return false;
        if (md.Guardian is not null) return false; // Guardians / Emperium
        if (md.Data.Race2.Contains(Rc2Treasure)) return false; // Treasure Boxes
        if (md.SpecialAi > MobAiType.Attack) return false; // Marine Spheres and Floras
        if (md.Data.IsClone) return false; // Clones
        if (md.Data.Id == mobId) return false; // nothing to change
        var bc = data.Battle;
        var hpRate = Percentage(md.Hp, md.MaxHp);
        md.Data = db;
        md.Name = bc.Get("override_mob_names", 0) == 1 ? db.Name : db.JapaneseName;
        StatusChange.End(map, md, ScKeeping); // end before calling status_calc_mob()
        StatusChange.End(map, md, ScBarrier);
        Combat.StopAttack(map, md);
        map.StopWalking(md); // USW_NONE
        UnitSkill.CastCancel(map, md);
        md.FreeOwnView(); // status_set_viewdata(md, mob_id)
        if (!md.View.PcSprite) // clif_class_change: player classes yield missing sprites
            map.SendArea(md.X, md.Y, new ZcNpcspriteChange { Gid = (uint)md.Id, Type = 0, ClassId = (uint)md.View.Look[MobView.LookBase] });
        md.CalcFirst(bc); // status_calc_mob(md, SCO_FIRST)
        if (bc.Get("monster_class_change_full_recover", 1) != 0) md.DamageLog.Clear();
        else md.Hp = (int)Math.Max(1, md.MaxHp * hpRate / 100);
        Array.Clear(md.SkillDelay);
        // Targets should be cleared on morph
        md.TargetId = md.AttackedId = md.NormAttackedId = 0;
        MobName.SendArea(map, md); // clif_name_area
        map.BossMarksRefresh(md); // ro_server's map-wide boss marks (World/MapInstance.BossMarks.cs): added, changed or removed
        return true;
    }

    // Ported from rathena src/map/skill.cpp:1578-1585 (commit 1c33058), GPL-3.0
    /// <summary>bClassChange: a weapon hit may turn a monster that is not a boss into one of the Dead Branch monsters.</summary>
    public static void Polymorph(MapInstance map, Player sd, Unit bl, int attackType)
    {
        if (bl is not Mob dstmd || (attackType & 0x1) == 0 || map.Data is not { } data) return; // BF_WEAPON
        var rate = StatusCalcPort.BonusOf(sd).ClassChange;
        if (rate == 0 || (dstmd.Mode & MobMode.StatusImmune) != 0 || map.Random.Next(10000) >= rate) return;
        var cls = data.MobSummon.RandomId(MobSummonDb.BranchOfDeadTree, MobSummonDb.Rmf.DbRate, 0, map.Random);
        if (cls != 0 && data.Mobs.Get(cls) is not null) ClassChange(map, dstmd, cls);
    }

    // ---- moving

    // Ported from rathena src/map/map.cpp:1798-1868 (commit 1c33058), GPL-3.0
    /// <summary>
    /// map_search_freecell: flag&amp;1 searches around x,y instead of around src, flag&amp;2 needs a cell src can walk to.
    /// On failure x,y are the center.
    /// </summary>
    private static bool FreeCell(MapInstance map, Unit src, ref int x, ref int y, int rx, int ry, int flag, int tries = 50)
    {
        int bx, by;
        if ((flag & 1) != 0) { bx = x; by = y; }
        else { bx = src.X; by = src.Y; }
        var cells = map.Cells;
        if (rx == 0 && ry == 0)
        {
            x = bx;
            y = by;
            return cells.Walkable(x, y);
        }
        var edge = Conf(map).Get("map_edge_size", 15);
        var edgeValid = Math.Min(edge, 5);
        while (tries-- > 0)
        {
            x = rx >= 0 ? RndValue(map, bx - rx, bx + rx) : RndValue(map, edge, cells.Width - edge - 1);
            y = ry >= 0 ? RndValue(map, by - ry, by + ry) : RndValue(map, edge, cells.Height - edge - 1);
            if (x == bx && y == by) continue; // avoid picking the same target tile
            if (x < edgeValid || x > cells.Width - edgeValid || y < edgeValid || y > cells.Height - edgeValid) continue;
            if (!cells.Walkable(x, y)) continue; // CELL_CHKREACH
            // unit_can_reach_pos(src, x, y, 1)
            if ((flag & 2) != 0 && (src.X != x || src.Y != y) && PathSearchPort.Search(cells, src.X, src.Y, x, y, easy: true) is null) continue;
            return true;
        }
        x = bx;
        y = by;
        return false;
    }

    private static int RndValue(MapInstance map, int min, int max) => max < min ? min : min + map.Random.Next(max - min + 1);

    // Ported from rathena src/map/battle.cpp:156-209 (commit 1c33058), GPL-3.0
    /// <summary>battle_getenemy with DEFAULT_ENEMY_TYPE: a random visible enemy within range (of the first 30 found).</summary>
    private static Unit? GetEnemy(MapInstance map, Mob md, int range)
    {
        var all = md.SpecialAi != MobAiType.None; // BL_CHAR for summons, else BL_MOB|BL_PC|BL_HOM|BL_MER
        var found = new List<Unit>();
        // map_foreachinallrange(battle_getenemy_sub, target, range, ...): the square, in map.Units' order cut to it (perf48)
        foreach (var bl in map.ForRange(md.X, md.Y, range))
        {
            if (found.Count >= 30) break; // MAX_ENEMY_SEARCH_COUNT
            if (bl.Id == md.Id || !Combat.CheckDistance(md, bl, range)) continue;
            if (!(bl is Player or Mob or Homunculus or Mercenary || (all && bl is Elemental))) continue;
            if (bl.IsDead || !Combat.CheckVisibility(md, bl)) continue;
            if (Combat.IsEnemy(md, bl)) found.Add(bl);
        }
        return found.Count == 0 ? null : found[map.Random.Next(found.Count)];
    }

    // Ported from rathena src/map/unit.cpp:1137-1158 (commit 1c33058), GPL-3.0
    /// <summary>unit_escape: walk up to dist cells away from target (flag&amp;1: a straight line). The walk time, 0 for none.</summary>
    private static long Escape(MapInstance map, Mob md, Unit target, int dist, int flag)
    {
        var dir = target.X == md.X && target.Y == md.Y ? (int)target.Dir : SkillUnits.CalcDir(target.X, target.Y, md.X, md.Y);
        int dx = PathSearchPort.DirX[dir], dy = PathSearchPort.DirY[dir];
        if ((flag & 1) != 0)
        {
            // straight line escape: keep moving until we hit an unreachable cell
            for (var i = 1; i <= dist; i++)
                if (!map.Cells.Walkable(md.X + i * dx, md.Y + i * dy)) dist = i - 1;
        }
        else
        {
            // the furthest reachable cell (then a walkpath to it)
            while (dist > 0 && !map.Cells.Walkable(md.X + dist * dx, md.Y + dist * dy)) dist--;
        }
        if (dist <= 0) return 0;
        int tx = md.X + dist * dx, ty = md.Y + dist * dy;
        var path = PathSearchPort.Search(map.Cells, md.X, md.Y, tx, ty, (flag & 1) != 0);
        if (path is null || path.Count == 0 || path.Count > Conf(map).Get("max_walk_path", 17)) return 0;
        if (!map.WalkTo(md, tx, ty)) return 0;
        long t = 0; // unit_get_walkpath_time
        if (md.Path is { } p)
            for (var i = md.PathPos; i < p.Count; i++)
                t += PathSearchPort.IsDiagonal(p[i]) ? md.Speed * PathSearchPort.MoveDiagonalCost / PathSearchPort.MoveCost : md.Speed;
        return t;
    }

    // Ported from rathena src/map/unit.cpp:1427-1520 (commit 1c33058), GPL-3.0
    /// <summary>
    /// unit_warp(md, -1, x, y, clr) on its own map (CLR_TELEPORT unless given); x or y below 0 picks a random cell. True
    /// when it moved. Another map: Units/MobWarp.cs.
    /// </summary>
    public static bool UnitWarp(MapInstance map, Mob md, int x, int y, VanishType clr = VanishType.Teleport)
    {
        if (md.Map != map || map.Data is not { } data) return false;
        var bc = data.Battle;
        if (map.World is { } world)
        {
            var plan = ScriptUnits.PlanWarp(world, md, map, map, x, y, map.Random);
            if (plan.Code != 0) return false;
            (x, y) = (plan.X, plan.Y);
        }
        else if (x < 0 || y < 0)
        {
            if (!Spawner.SearchFreeCell(map, ref x, ref y, -1, -1, 1, 50, bc)) return false; // random map position
        }
        else if (!map.Cells.Walkable(x, y) && !Spawner.SearchFreeCell(map, ref x, ref y, 4, 4, 1, 50, bc)) return false;
        Combat.StopAttack(map, md);
        UnitSkill.CastCancel(map, md);
        map.Remove(md, clr); // unit_remove_map(bl, CLR_TELEPORT)
        md.X = md.ToX = x;
        md.Y = md.ToY = y;
        // If slaves are set to stick with their master they should drop target if recalled at range
        if (bc.Get("slave_stick_with_master", 0) != 0 && md.TargetId != 0
            && (map.Find(md.TargetId) is not { } tbl || !Combat.CheckDistance(md, tbl, AreaSize)))
            md.TargetId = 0;
        map.Add(md, spawned: true); // map_addblock + clif_spawn
        if (bc.Get("slave_stick_with_master", 0) == 0 && CountSlave(map, md) > 0) WarpSlave(map, md, MobSummons.MobSlaveDistance);
        return true;
    }

    // ---- looting

    /// <summary>md->lootitems != nullptr: a monster whose database entry is MD_LOOTER keeps a loot list.</summary>
    public static bool HasLootList(Mob md) => (md.Data.Mode & MobMode.Looter) != 0;

    // Ported from rathena src/map/mob.cpp:2008-2022 and 1414-1435 (commit 1c33058), GPL-3.0
    /// <summary>The loot search of mob_ai_sub_hard: an item within loot_range it can reach becomes the target.</summary>
    public static Unit? LootSearch(MapInstance map, Mob md, Unit? tbl, long tick, bool canMove, MobMode mode)
    {
        var bc = Conf(map);
        if (!canMove || (mode & MobMode.Looter) == 0 || !HasLootList(md) || tick - md.CanActTick <= 0) return tbl;
        if (md.LootItems.Count >= LootItemSize && bc.Get("monster_loot_type", 0) == 1) return tbl; // full and can't consume the items
        var lootRange = bc.Get("loot_range", 12);
        var searchType = bc.Get("monster_loot_search_type", 1);
        int range;
        if (tbl is null) range = lootRange; // search for items in loot range
        else if (tbl is FloorItem && searchType == 0)
        {
            // already has a target item, but there may be a closer one
            range = Combat.Distance(md, tbl) - 1;
            if (range <= 0) return tbl;
        }
        else return tbl;
        // map_foreachinshootrange(BL_ITEM) (map.cpp:719-791 with wall_check): the square of range cells around the monster,
        // block by block. The items are in the non-monster blocks, so their order is the one map.Units had cut to the square
        // (perf3: the whole-map copy here was most of the hard AI tick with 200 players on prt_fild08).
        // rathena looks for a path to every item and lets each better one replace the last, so it ends with the reachable item
        // of the lowest id (monster_loot_search_type 1) or the nearest one, the first of equals (0). Whether it can be
        // reached depends on the cell alone, so only the best item of each cell counts, and the best cells are tried first:
        // one path as a rule. With a path to every item, 200 Porings among 6,000 items took up to 4.2 s for one round of the AI.
        var side = 2 * range + 1;
        int[]? slots = null; // cell of the square -> its place in best, from 1
        FloorItem?[]? best = null; // the cells' best items, in the order the cells were met
        var count = 0;
        foreach (var bl in map.ForRange(md.X, md.Y, range, mobs: false))
        {
            if (bl is not FloorItem f) continue;
            if (slots is null)
            {
                slots = ArrayPool<int>.Shared.Rent(side * side);
                Array.Clear(slots, 0, side * side);
                best = ArrayPool<FloorItem?>.Shared.Rent(side * side);
            }
            ref var slot = ref slots[(f.Y - md.Y + range) * side + f.X - md.X + range];
            if (slot == 0)
            {
                best![count++] = f;
                slot = count;
            }
            else if (searchType != 0 && f.Id < best![slot - 1]!.Id) best[slot - 1] = f;
        }
        if (best is null) return tbl;
        for (var left = count; left > 0; left--)
        {
            var pick = -1;
            for (var i = 0; i < count; i++)
                if (best[i] is { } f && (pick < 0 || (searchType != 0 ? f.Id < best[pick]!.Id : Combat.Distance(md, f) < Combat.Distance(md, best[pick]!))))
                    pick = i;
            var item = best[pick]!;
            best[pick] = null;
            if (!Combat.PathSearchLong(map.Cells, md.X, md.Y, item.X, item.Y)
                || !map.CanReachBl(md, item, lootRange, false, out _, out _)) continue; // mob_can_reach
            tbl = item;
            md.TargetId = item.Id;
            break;
        }
        ArrayPool<int>.Shared.Return(slots!);
        Array.Clear(best, 0, count);
        ArrayPool<FloorItem?>.Shared.Return(best);
        return tbl;
    }

    // Ported from rathena src/map/mob.cpp:2077-2140 (commit 1c33058), GPL-3.0
    /// <summary>The loot branch of mob_ai_sub_hard: walk to the item, or pick it up when on it.</summary>
    public static void LootTarget(MapInstance map, Mob md, FloorItem fitem, long tick, bool canMove, MobMode mode)
    {
        var lootRange = 0;
        if (md.IsWalking)
        {
            if (md.X == fitem.X && md.Y == fitem.Y) lootRange = 1; // ready to loot
            else if (md.Target == fitem.Id) return; // already moving to target item
        }
        if (!HasLootList(md))
        {
            MobAi.UnlockTarget(map, md, tick); // can't loot...
            return;
        }
        if (!Combat.CheckDistance(md, fitem, lootRange))
        {
            // still not within loot range
            if ((mode & MobMode.CanMove) == 0)
            {
                MobAi.UnlockTarget(map, md, tick); // a looter that can't move? Real smart.
                return;
            }
            if (!canMove) return; // stuck: wait before walking
            md.SetState(MobSkillState.Loot);
            if (!map.WalkToBl(md, fitem, 0, 0)) MobAi.UnlockTarget(map, md, tick); // can't loot...
            else Combat.SetTarget(map, md, fitem.Id); // remember current loot target
            return;
        }
        if (md.AttackTimer is not null) return; // busy attacking?
        var item = fitem.Item.Clone();
        if (md.LootItems.Count >= LootItemSize) md.LootItems.RemoveAt(0); // destroy first looted item...
        md.LootItems.Add((item, fitem.MobId));
        if (md.View.PcSprite)
        {
            // Give them walk act/delay to properly mimic players. [Skotlex] (clif_takeitem, mob.cpp:2126-2131)
            map.SendArea(md.X, md.Y, new ZcNotifyAct { SrcId = md.Id, TargetId = fitem.Id, Type = (byte)DamageType.PickupItem });
            md.CanActTick = tick + md.Status.Amotion;
            Combat.SetWalkDelay(map, md, tick, md.Status.Amotion, 1);
        }
        FloorItems.Clear(fitem); // clear item
        MobAi.UnlockTarget(map, md, tick);
    }

    /// <summary>mob_setlootitem for each looted item: the item and the monster that first dropped it.</summary>
    public static IReadOnlyList<(InventoryItem Item, MobData? Mob)> Looted(Mob md)
    {
        if (md.LootItems.Count == 0 || md.Map?.Data is not { } data) return [];
        return md.LootItems.Select(l => (l.Item.Clone(), l.MobId != 0 ? data.Mobs.Get(l.MobId) : null)).ToList();
    }

    // ---- the NPC_* skills that need the mob_skill_db row (src/map/skills/npc/)

    public static void Register(Action<SkillImpl> add)
    {
        add(new Emotion(NPC_EMOTION, on: false));
        add(new Emotion(NPC_EMOTION_ON, on: true));
        add(new Summon(NPC_SUMMONSLAVE));
        add(new Summon(NPC_SUMMONMONSTER));
        add(new Summon(NPC_DEATHSUMMON));
        add(new Metamorphosis(NPC_METAMORPHOSIS));
        add(new Metamorphosis(NPC_TRANSFORMATION));
        add(new RecallSlaves());
        add(new RandomMove());
        add(new SpeedUp());
        add(new Run());
        add(new Talk());
        add(new FullHeal());
        add(new Rebirth());
        add(new PropertyImmune());
    }

    /// <summary>NPC_EMOTION / NPC_EMOTION_ON: show val[0] and change the mode (val[1] set, val[2] add, val[3] remove, val[4] reset).</summary>
    // Ported from rathena src/map/skills/npc/emotion.cpp and emotionon.cpp (commit 1c33058), GPL-3.0
    private sealed class Emotion(int skillId, bool on) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mob md || Row(map, md) is not { } e) return;
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            var behavior = Conf(map).Get("npc_emotion_behavior", 0);
            map.SendArea(target.X, target.Y, new ZcEmotion { Gid = target.Id, Type = (byte)e.Val[0] }); // clif_emotion
            if (e.Val[4] != 0 && type >= 0 && target.Sc.Has(type)) StatusChange.End(map, target, type);
            // NPC_EMOTION: if the mode gets set, the target should be reset
            if (!on && behavior == 0 && md.SkillState is not (MobSkillState.Idle or MobSkillState.Walk) && e.Val[1] != 0)
                MobAi.UnlockTarget(map, md, tick);
            if ((e.Val[1] != 0 || e.Val[2] != 0) && type >= 0)
                StatusChange.ScStart4(map, src, src, type, 100, lv, e.Val[1], e.Val[2], e.Val[3], UnitSkill.Time(map, SkillId, lv));
            if (behavior == 0) md.Aggressive = (md.Mode & MobMode.Angry) != 0; // reset aggressive state depending on resulting mode
        }
    }

    /// <summary>NPC_SUMMONSLAVE, NPC_SUMMONMONSTER, NPC_DEATHSUMMON: mob_summonslave with the row's monsters.</summary>
    // Ported from rathena src/map/skills/npc/followersummons.cpp, monstersummons.cpp, deathsummon.cpp (commit 1c33058), GPL-3.0
    private sealed class Summon(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Mob md && Row(map, md) is { } e) SummonSlave(map, md, e.Val, lv, SkillId);
        }
    }

    /// <summary>NPC_METAMORPHOSIS, NPC_TRANSFORMATION: turn into one of the row's monsters; above level 1 also summon level - 1.</summary>
    // Ported from rathena src/map/skills/npc/metamorphosis.cpp and transformation.cpp (commit 1c33058), GPL-3.0
    private sealed class Metamorphosis(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mob md || Row(map, md) is not { } e) return;
            var cls = RandomClass(map.Data!, map.Random, e.Val, 0);
            if (lv > 1) SummonSlave(map, md, e.Val, lv - 1, SkillId); // multiply the rest of mobs
            if (cls != 0) ClassChange(map, md, cls);
        }
    }

    // Ported from rathena src/map/skills/npc/recallslaves.cpp (commit 1c33058), GPL-3.0
    private sealed class RecallSlaves() : SkillImpl(NPC_CALLSLAVE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            WarpSlave(map, src, MobSummons.MobSlaveDistance);
    }

    /// <summary>NPC_RANDOMMOVE: a fake cast bar while the monster runs up to 8 cells (trickcasting).</summary>
    // Ported from rathena src/map/skills/npc/randommove.cpp (commit 1c33058), GPL-3.0
    private sealed class RandomMove() : SkillImpl(NPC_RANDOMMOVE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mob md) return;
            const int tricktime = MobAi.MobSkillInterval * 3;
            md.TrickCasting = tick + tricktime;
            md.CanEscape = true;
            UnitSkill.Casting(map, src, src, 0, 0, SkillId, lv, EleFire, tricktime + MobAi.MobSkillInterval / 2);
            Escape(map, md, target, 8, 3); // move up to 8 cells
        }
    }

    /// <summary>NPC_SPEEDUP: faster while trickcasting lasts, then stop and get ready for the next alchemist skill.</summary>
    // Ported from rathena src/map/skills/npc/speedup.cpp (commit 1c33058), GPL-3.0
    private sealed class SpeedUp() : SkillImpl(NPC_SPEEDUP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mob md) return;
            const int trickstop = MobAi.MobSkillInterval * 7 / 10; // trickcasting continues while more than 700 ms are left
            if (md.TrickCasting - tick >= trickstop)
            {
                md.Status.Speed = Math.Max(md.Status.Speed - 250, MinWalkSpeed); // the base speed
                md.Speed = md.Status.Speed;
                // skills are used only on each full cell, fix the inaccuracy on the last move interval
                if (md.TrickCasting - tick < trickstop + MobAi.MobSkillInterval) md.LastSkillCheck = tick + 100;
            }
            else
            {
                md.LastSkillCheck = md.TrickCasting; // synchronize skill usage
                md.TrickCasting = 0; // stop and get ready for the next alchemist skill
                md.CanEscape = false;
            }
        }
    }

    /// <summary>NPC_RUN: drop the target and run 7 cells (or level cells) away from it.</summary>
    // Ported from rathena src/map/skills/npc/npcrun.cpp (commit 1c33058), GPL-3.0
    private sealed class Run() : SkillImpl(NPC_RUN)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mob md || md.TargetId == 0 || map.Find(md.TargetId) is not { } tbl) return;
            md.CanEscape = true;
            MobAi.UnlockTarget(map, md, tick);
            var time = Escape(map, md, tbl, lv > 1 ? lv : 7, 3);
            if (time == 0) return;
            md.SetState(MobSkillState.Walk); // not set otherwise
            md.NextThinkTime = tick + time; // the AI is inactive for this movement
        }
    }

    // Ported from rathena src/map/skills/npc/talk.cpp (commit 1c33058), GPL-3.0
    private sealed class Talk() : SkillImpl(NPC_TALK)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>NPC_ALLHEAL: full HP, shown as Heal; a monster forgets who hurt it.</summary>
    // Ported from rathena src/map/skills/npc/fullheal.cpp (commit 1c33058), GPL-3.0
    private sealed class FullHeal() : SkillImpl(NPC_ALLHEAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (RebellionSkills.StatusIsImmune(map, target) != 0) return; // status_isimmune
            var heal = SkillHelpers.Heal(map, target, Combat.MaxHp(target), 0); // status_percent_heal(target, 100, 0)
            if (target is Mob hmd) Combat.MobDamage(map, hmd, null, 0); // mob_heal: the HP bar to the attackers around
            UnitSkill.NoDamage(map, null, target, SkillIds.AL_HEAL, heal);
            if (target is Mob dstmd) dstmd.DamageLog.Clear(); // reset damage logs
        }
    }

    /// <summary>
    /// SC_IMMUNE_PROPERTY_*: a hit of that element does nothing (battle.cpp:1305-1378). The ten statuses follow the
    /// element order (status.hpp:1299-1308), so the status is SC_IMMUNE_PROPERTY_NOTHING + element.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:1305-1378 (commit 1c33058), GPL-3.0
    public static bool ImmuneProperty(Unit target, int element)
    {
        if (element is < 0 or > 9 || target.Sc.Empty || target.Map?.Data is not { } data) return false;
        var first = data.StatusChanges.IdOf("SC_IMMUNE_PROPERTY_NOTHING");
        return first >= 0 && target.Sc.Has(first + element);
    }

    public const int NPC_MAXPAIN_ATK = 717;
    [ThreadStatic] private static int _maxPainDepth;

    /// <summary>
    /// SC_MAXPAIN: a weapon or misc hit (battle_do_reflect, battle.cpp:5350-5355) or a magic hit (skill_attack,
    /// skill.cpp:2883-2889) on the holder is stored and NPC_MAXPAIN_ATK answers the attacker. SC_KYOMU stops the answer,
    /// SC_DARKCROW too for short weapon hits. Not answered again from inside an answer (rathena has no such guard; two
    /// holders hitting each other would recurse).
    /// </summary>
    // Ported from rathena src/map/battle.cpp:5350-5355 and src/map/skill.cpp:2883-2889 (commit 1c33058), GPL-3.0
    public static void MaxPain(MapInstance map, Unit holder, Unit attacker, long damage, bool magic, int flag, long tick)
    {
        if (holder.Sc.Empty || holder == attacker || map.Data is not { } data) return;
        var type = data.StatusChanges.IdOf("SC_MAXPAIN");
        if (type < 0 || holder.Sc.Get(type) is not { } sce) return;
        var stored = (int)Math.Clamp(damage, int.MinValue, int.MaxValue);
        if (magic)
        {
            sce.Val3 = stored;
            sce.Val2 = 0;
        }
        else sce.Val2 = stored;
        if (NinjaGunHooks.NoReflect(holder)) return; // SC_KYOMU invalidates reflecting ability
        if (!magic && (flag & BfShort) != 0 && data.StatusChanges.IdOf("SC_DARKCROW") is var dc and >= 0 && holder.Sc.Has(dc)) return;
        if (_maxPainDepth > 0) return;
        _maxPainDepth++;
        try
        {
            UnitSkill.CastEndDamageId(map, holder, attacker, NPC_MAXPAIN_ATK, sce.Val1, tick, !magic && (flag & 1) != 0 ? flag - 1 : flag);
        }
        finally { _maxPainDepth--; }
    }

    /// <summary>NPC_MAXPAIN_ATK's damage (battle.cpp:5704-5716): level / 10 of the stored hit; null keeps the calculated one.</summary>
    public static long? MaxPainDamage(Unit? src, int lv)
    {
        if (src is null) return null;
        if (src.Sc.Empty) return 0; // no status at all: no damage
        if (src.Map?.Data?.StatusChanges.IdOf("SC_MAXPAIN") is not (>= 0 and var type) || src.Sc.Get(type) is not { } sce) return null;
        if (sce.Val2 != 0) return (long)sce.Val2 * lv / 10;
        if (sce.Val3 != 0) return (long)sce.Val3 * lv / 10;
        return null;
    }

    /// <summary>NPC_IMMUNE_PROPERTY: level 1-10 picks the element the target becomes immune to.</summary>
    // Ported from rathena src/map/skills/npc/propertyimmune.cpp (commit 1c33058), GPL-3.0
    private sealed class PropertyImmune() : SkillImpl(NPC_IMMUNE_PROPERTY)
    {
        // levels 1-10: Nothing, Water, Ground, Fire, Wind, Darkness, Saint, Poison, Telekinesis, Undead, as elements
        private static readonly int[] Elements = [0, 1, 2, 3, 4, 7, 6, 5, 8, 9];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var first = map.Data!.StatusChanges.IdOf("SC_IMMUNE_PROPERTY_NOTHING");
            var ok = first >= 0 && lv is >= 1 and <= 10
                && StatusChange.ScStart1(map, src, target, first + Elements[lv - 1], 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
        }
    }

    /// <summary>NPC_REBIRTH: SC_REBIRTH (revive once with 20 % HP per level, Battle/DeathRevive.cs).</summary>
    // Ported from rathena src/map/skills/npc/rebirth.cpp and status.cpp:11818-11820 (commit 1c33058), GPL-3.0
    private sealed class Rebirth() : SkillImpl(NPC_REBIRTH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Mob md && DeathRevive.Reborn(md)) return; // only works once
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type >= 0) StatusChange.ScStart2(map, src, target, type, 100, lv, 20 * lv, StatusChange.Infinite);
        }
    }
}
