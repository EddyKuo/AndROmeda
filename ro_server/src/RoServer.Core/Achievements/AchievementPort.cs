// Achievements of a player: adding, removing, objective updates, completion, level and rewards.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/achievement.cpp:390-1125 achievement_add, achievement_remove, achievement_done,
//    achievement_check_dependent, achievement_check_groups, achievement_update_achievement,
//    achievement_get_reward, achievement_check_reward, achievement_get_titles, achievement_check_progress,
//    achievement_level, achievement_check_condition, achievement_target_complete,
//    achievement_update_objectives, achievement_update_objective
//  - src/map/intif.cpp:2212-2221 (what intif_parse_achievements does once the list is loaded)
//  - src/char/int_achievement.cpp:295-326 mapif_parse_achievement_reward (rewarded is set only when the
//    achievement is completed and not yet rewarded)
//  - src/map/clif.cpp:21819-21916 clif_achievement_list_all, clif_achievement_update, clif_achievement_reward_ack
// Every method runs on the player's map queue.
// The reward item is mailed (int_achievement.cpp:303-321: sender "GM", "Achievement Reward Mail", "[<name>] Achievement
// Reward.") in the same transaction as the "rewarded" date and the character (Market.Run); rathena's char server writes the
// date first and the mail second. The ARG0.. variables of a condition are the player's permanent variables, set and
// cleared again as achievement_update_objective does (Scripting/AchievementScripts.cs).
// AG_BATTLE comes from Battle/Combat.cs (MobKilled); the other call sites are listed in AchievementHooks.cs.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Achievements;

/// <summary>Runs achievement conditions and reward scripts; implemented by RoServer.Host over the script layer.</summary>
public interface IAchievementScripts
{
    /// <summary>
    /// run_script(condition, 0, sd->id, fake_nd->id) of an "achievement_condition( ... );" script with ARG0..ARGn set to
    /// args; true when achievement_condition got a non-zero value.
    /// </summary>
    bool Condition(Player p, string script, IReadOnlyList<int> args);
    /// <summary>run_script(rewards.script, 0, sd->id, fake_nd->id).</summary>
    void Reward(Player p, string script);
}

public sealed class AchievementSystem(AchievementDb db, GameWorld world)
{
    public AchievementDb Db => db;
    public IAchievementScripts? Scripts { get; set; }
    /// <summary>time(nullptr) on the world's wall clock.</summary>
    public long Now() => world.WallClock.UnixSeconds();

    // ------------------------------------------------------------------ list changes

    /// <summary>achievement_add: null when the id is unknown or the player already has it.</summary>
    public AchievementEntry? Add(Player p, int id)
    {
        if (db.Get(id) is not { } adb) return null;
        var log = AchievementLog.Of(p);
        if (log.Find(id) is not null) return null;
        var index = log.IncompleteCount;
        var entry = new AchievementEntry { Id = id, Score = adb.Score };
        // completed achievements stay at the end of the list
        log.Entries.Insert(index, entry);
        log.IncompleteCount++;
        log.Dirty = true;
        SendUpdate(p, entry);
        return entry;
    }

    /// <summary>achievement_remove: false when the id is unknown or the player does not have it.</summary>
    public bool Remove(Player p, int id)
    {
        if (!db.Exists(id)) return false;
        var log = AchievementLog.Of(p);
        var i = log.Entries.FindIndex(e => e.Id == id);
        if (i < 0) return false;
        if (log.Entries[i].Completed == 0) log.IncompleteCount--;
        log.Entries.RemoveAt(i);
        log.Dirty = true;
        SendUpdate(p, new AchievementEntry { Id = id }); // a removed fake achievement
        return true;
    }

    private static bool Done(AchievementLog log, int id) => log.Entries.Any(e => e.Id == id && e.Completed > 0);

    /// <summary>achievement_check_dependent: every dependent achievement is complete.</summary>
    public bool CheckDependent(Player p, int id)
    {
        if (db.Get(id) is not { } adb) return false;
        var log = AchievementLog.Of(p);
        return adb.Dependents.All(d => Done(log, d));
    }

    /// <summary>achievement_check_groups: achievements that only wait for their dependents.</summary>
    private void CheckGroups(Player p, AchievementData ad)
    {
        if (ad.Group is not (AchievementGroup.Battle or AchievementGroup.Taming or AchievementGroup.Adventure)) return;
        if (ad.Dependents.Count == 0 || ad.Condition is not null) return;
        if (AchievementLog.Of(p).Find(ad.Id) is null && CheckDependent(p, ad.Id))
        {
            Add(p, ad.Id);
            UpdateAchievement(p, ad.Id, true);
        }
    }

    /// <summary>achievement_update_achievement: sends the entry; complete fills the targets and moves it to the completed block.</summary>
    public bool UpdateAchievement(Player p, int id, bool complete)
    {
        if (db.Get(id) is not { } adb) return false;
        var log = AchievementLog.Of(p);
        var i = log.Entries.FindIndex(0, log.IncompleteCount, e => e.Id == id);
        if (i < 0) return false;
        var entry = log.Entries[i];
        if (entry.Completed > 0) return false;
        if (complete)
        {
            foreach (var (t, target) in adb.Targets) entry.Count[t] = target.Count;
            entry.Completed = Now();
            if (i < --log.IncompleteCount)
            {
                // swap with the last incomplete one so it joins the completed block
                (log.Entries[i], log.Entries[log.IncompleteCount]) = (log.Entries[log.IncompleteCount], log.Entries[i]);
            }
            Level(p, true);
            foreach (var ach in db.All) CheckGroups(p, ach);
        }
        SendUpdate(p, entry);
        log.Dirty = true;
        return true;
    }

    // ------------------------------------------------------------------ rewards and titles

    /// <summary>
    /// CZ_REQ_ACH_REWARD: achievement_check_reward, the char server's reward update and achievement_get_reward.
    /// Answers ZC_REQ_ACH_REWARD_ACK 0 on every failure.
    /// </summary>
    public bool ClaimReward(Player p, int id)
    {
        if (db.Get(id) is not { } adb) { RewardAck(p, 0, id); return false; }
        var log = AchievementLog.Of(p);
        var entry = log.Find(id);
        if (entry is null || entry.Rewarded > 0 || entry.Completed == 0) { RewardAck(p, 0, id); return false; }

        // mapif_parse_achievement_reward (int_achievement.cpp:295-327): "rewarded" is stored and, when there is an item,
        // a mail from "GM" carries it (char_msg 227-229); here both go in one transaction with the character (Market.Run)
        var now = Now();
        MarketWrites? mails = null;
        if (adb.RewardItem != 0)
        {
            if (world.Data.Items.Get(adb.RewardItem) is null) { RewardAck(p, 0, id); return false; }
            mails = new MarketWrites();
            mails.NewMails.Add(new MailMessage
            {
                SendName = "GM", SendId = 0, DestName = p.Character.Name, DestId = p.CharId,
                Title = Latin1("Achievement Reward Mail"),
                Body = Latin1($"[{Truncate(adb.Name, AchievementNameLength - 1)}] Achievement Reward."),
                Time = now, Status = MailStatus.New, Zeny = 0, Type = 0,
                Items = [new InventoryItem { NameId = adb.RewardItem, Amount = Math.Max(1, adb.RewardAmount), Identify = true }],
            });
        }
        var ok = Economy.EconomyWrite.Run(world, p, () =>
        {
            entry.Rewarded = now;
            log.Dirty = true;
            return true;
        }, mails);
        if (!ok)
        {
            entry.Rewarded = 0;
            RewardAck(p, 0, id);
            return false;
        }
        if (mails is not null) Mail.NewMail(world, p); // intif_parse_Mail_new: the receiver is online

        // achievement_get_reward
        if (adb.RewardScript is { } script) Scripts?.Reward(p, script);
        if (adb.TitleId != 0)
        {
            log.Titles.Add(adb.TitleId);
            SendListAll(p);
        }
        else
        {
            RewardAck(p, 1, id);
            SendUpdate(p, entry);
        }
        return true;
    }

    /// <summary>ACHIEVEMENT_NAME_LENGTH (mmo.hpp:221).</summary>
    private const int AchievementNameLength = 50;

    private static byte[] Latin1(string s) => System.Text.Encoding.Latin1.GetBytes(s);

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>achievement_get_titles: the titles of completed achievements.</summary>
    public void GetTitles(Player p)
    {
        var log = AchievementLog.Of(p);
        log.Titles.Clear();
        foreach (var e in log.Entries)
            if (db.Get(e.Id) is { TitleId: not 0 } adb && e.Completed > 0)
                log.Titles.Add(adb.TitleId);
    }

    /// <summary>clif_parse_change_title: 0 (or below) removes the title; a title the player does not own is refused.</summary>
    public void ChangeTitle(Player p, int titleId)
    {
        if (titleId == p.Character.TitleId) return; // exactly the same as the old one
        if (titleId <= 0) p.Character.TitleId = 0;
        else
        {
            if (!AchievementLog.Of(p).Titles.Contains(titleId))
            {
                p.Send(new ZcAckChangeTitle { Result = 1, TitleId = (uint)titleId });
                return;
            }
            p.Character.TitleId = titleId;
        }
        // clif_name_area: everyone around sees the new title
        if (p.Map is { } map)
            map.SendArea(p.X, p.Y, new ZcAckReqnameall2 { Gid = p.Id, UnitName = System.Text.Encoding.Latin1.GetBytes(p.Character.Name), TitleId = p.Character.TitleId });
        p.Send(new ZcAckChangeTitle { Result = 0, TitleId = (uint)titleId });
    }

    // ------------------------------------------------------------------ progress

    /// <summary>achievement_check_progress: -1 when the player lacks the achievement, -2 for an unknown type.</summary>
    public int CheckProgress(Player p, int id, int type)
    {
        var log = AchievementLog.Of(p);
        if (type == AchieveInfo.Level) return log.Level;
        if (type == AchieveInfo.Score) return log.TotalScore;
        if (log.Find(id) is not { } e) return -1;
        return type switch
        {
            >= AchieveInfo.Count1 and <= AchieveInfo.Count10 => e.Count[type - 1],
            AchieveInfo.Complete => e.Completed > 0 ? 1 : 0,
            AchieveInfo.CompleteDate => (int)e.Completed,
            AchieveInfo.GotReward => e.Rewarded > 0 ? 1 : 0,
            _ => -2,
        };
    }

    /// <summary>achievement_level: recounts the score and level; flag gives AG_GOAL_ACHIEVE when the level changed.</summary>
    public (int Left, int Right) Level(Player p, bool flag)
    {
        var log = AchievementLog.Of(p);
        log.TotalScore = log.Entries.Where(e => e.Completed > 0).Sum(e => e.Score);
        int left, right, old = log.Level;
        for (log.Level = 0; ; log.Level++)
        {
            var level = db.LevelPoints(log.Level);
            if (level is { } points && log.TotalScore > points)
            {
                if (db.LevelPoints(log.Level + 1) is null)
                {
                    left = log.TotalScore - points;
                    right = 0;
                    log.Level++; // for client side display
                    break;
                }
                continue; // enough points for this level, check the next one
            }
            if (log.Level == 0)
            {
                left = log.TotalScore;
                right = level ?? 0;
                break;
            }
            var previous = db.LevelPoints(log.Level - 1) ?? 0;
            left = log.TotalScore - previous;
            right = (level ?? previous) - previous;
            break;
        }
        if (flag && old != log.Level) UpdateObjective(p, AchievementGroup.GoalAchieve);
        return (left, right);
    }

    private bool CheckCondition(Player p, string? condition, int[] args) =>
        condition is not null && Scripts is { } s && s.Condition(p, condition, args);

    private static bool TargetComplete(AchievementData ad, int[] count) => ad.Targets.All(t => count[t.Key] >= t.Value.Count);

    /// <summary>achievement_update_objectives for one achievement.</summary>
    private bool UpdateObjectives(Player p, AchievementData ad, AchievementGroup group, int[] update, int[] args)
    {
        if (group is <= AchievementGroup.None or >= AchievementGroup.Max || group != ad.Group) return false;
        var log = AchievementLog.Of(p);
        var entry = log.Find(ad.Id);
        var isNew = entry is null;
        var current = new int[AchievementDb.MaxObjectives];
        bool changed = false, complete = false;
        if (isNew)
        {
            if (!CheckDependent(p, ad.Id)) return false; // dependents first
        }
        else
        {
            if (entry!.Completed > 0) return false;
            entry.Count.CopyTo(current, 0);
        }

        switch (group)
        {
            case AchievementGroup.AddFriend or AchievementGroup.Baby or AchievementGroup.ChattingCount or AchievementGroup.ChattingCreate
                or AchievementGroup.ChattingDying or AchievementGroup.GetItem or AchievementGroup.GetZeny or AchievementGroup.GoalLevel
                or AchievementGroup.GoalStatus or AchievementGroup.JobChange or AchievementGroup.Marry or AchievementGroup.Party
                or AchievementGroup.EnchantFail or AchievementGroup.EnchantSuccess:
                if (ad.Condition is null) return false;
                if (!CheckCondition(p, ad.Condition, args)) return false;
                changed = complete = true;
                break;
            case AchievementGroup.SpendZeny:
                if (ad.Targets.Count == 0 || ad.Condition is null) return false;
                foreach (var (t, target) in ad.Targets)
                    if (current[t] < target.Count) current[t] += update[t];
                if (!CheckCondition(p, ad.Condition, args)) return false;
                changed = true;
                complete = TargetComplete(ad, current);
                break;
            case AchievementGroup.Battle or AchievementGroup.Taming:
                if (ad.Targets.Count == 0) return false;
                foreach (var (t, target) in ad.Targets)
                    if (target.Mob == update[0] && current[t] < target.Count) // update[0] is the killed/tamed monster
                    {
                        current[t]++;
                        changed = true;
                    }
                if (!changed) return false;
                complete = TargetComplete(ad, current);
                break;
            case AchievementGroup.GoalAchieve:
                if (!CheckCondition(p, ad.Condition, args)) return false;
                changed = complete = true;
                break;
        }

        if (isNew)
        {
            // add it only when it was completed or a counter moved
            if (complete || current.Any(c => c != 0))
            {
                if ((entry = Add(p, ad.Id)) is null) return false;
            }
            else changed = false;
        }
        if (changed)
        {
            current.CopyTo(entry!.Count, 0);
            UpdateAchievement(p, ad.Id, complete);
        }
        return true;
    }

    /// <summary>achievement_update_objective: args are the event values (ARG0.. for conditions, update[0] for kills).</summary>
    public void UpdateObjective(Player p, AchievementGroup group, params int[] args)
    {
        if (!db.Enabled) return;
        var update = new int[AchievementDb.MaxObjectives];
        for (var i = 0; i < args.Length && i < update.Length; i++) update[i] = args[i];
        foreach (var ad in db.All.ToList()) UpdateObjectives(p, ad, group, update, args);
    }

    /// <summary>
    /// mob_dead (mob.cpp:3580-3585): sd is the killer, or the master of the killing pet, homunculus or mercenary (not the
    /// player with loot priority), whether or not the monster has an event label. With achievement_mob_share every party
    /// member within AREA_SIZE of the monster counts it (achievement_update_objective_sub, achievement.cpp:1128-1150).
    /// Call on the map queue.
    /// </summary>
    public void MobKilled(MapInstance map, Player sd, int mobId, int mobX, int mobY)
    {
        if (!db.MobExists(mobId)) return;
        if (world.Data.Battle.Get("achievement_mob_share", 0) > 0 && sd.Character.PartyId is > 0 and var partyId)
        {
            // only players within AREA_SIZE of the monster count: the square around it, in map.Units' order (perf48)
            foreach (var p in map.UnitsInRange(mobX, mobY, MapInstance.AreaSize, mobs: false).OfType<Player>())
                if (p.Character.PartyId == partyId && MapInstance.InArea(mobX, mobY, p.X, p.Y))
                    UpdateObjective(p, AchievementGroup.Battle, mobId);
            return;
        }
        UpdateObjective(sd, AchievementGroup.Battle, mobId);
    }

    /// <summary>
    /// After the list was loaded (intif_parse_achievements): every group is checked once, then the level, titles and the
    /// whole list go to the client.
    /// </summary>
    public void OnLoaded(Player p)
    {
        if (!db.Enabled) return;
        for (var g = AchievementGroup.None + 1; g < AchievementGroup.Max; g++) UpdateObjective(p, g);
        Level(p, false); // level info without AG_GOAL_ACHIEVE
        GetTitles(p);
        SendUpdate(p, null);
        SendListAll(p);
    }

    // ------------------------------------------------------------------ packets

    public static AchListInfo Info(AchievementEntry e) => new()
    {
        AchId = (uint)e.Id,
        Completed = (byte)(e.Completed > 0 ? 1 : 0),
        Objective = e.Count.Select(c => new AchObjective { Value = (uint)c }).ToArray(),
        CompletedAt = (uint)e.Completed,
        Reward = (byte)(e.Rewarded > 0 ? 1 : 0),
    };

    /// <summary>clif_achievement_list_all: nothing when the list is empty.</summary>
    public void SendListAll(Player p)
    {
        var log = AchievementLog.Of(p);
        if (log.Count == 0) return;
        var (left, right) = Level(p, true);
        p.Send(new ZcAllAchList
        {
            TotalAchievements = (uint)log.Count, TotalPoints = (uint)log.TotalScore, Rank = (ushort)log.Level,
            CurrentRankPoints = (uint)left, NextRankPoints = (uint)right, Ach = log.Entries.Select(Info).ToList(),
        });
    }

    /// <summary>clif_achievement_update: null sends zeros for the achievement part.</summary>
    public void SendUpdate(Player p, AchievementEntry? e)
    {
        var (left, right) = Level(p, true);
        var log = AchievementLog.Of(p);
        p.Send(new ZcAchUpdate
        {
            TotalPoints = (uint)log.TotalScore, Rank = (ushort)log.Level, CurrentRankPoints = (uint)left, NextRankPoints = (uint)right,
            Ach = e is null ? new AchListInfo() : Info(e),
        });
    }

    public static void RewardAck(Player p, byte result, int id) => p.Send(new ZcReqAchRewardAck { Result = result, AchId = (uint)id });
}
