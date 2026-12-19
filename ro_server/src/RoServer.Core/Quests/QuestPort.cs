// Quests: the log, hunting counters, time limits and the quest window packets.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/quest.cpp:531-548 quest_pc_login, 554-581 quest_time, 590-628 quest_add,
//    636-677 quest_change, 685-721 quest_delete, 757-841 quest_update_objective,
//    849-887 quest_update_status, 898-932 quest_check
//  - src/map/clif.cpp:17790-17795 clif_quest_len, 17797-17878 clif_quest_string,
//    17884-17979 clif_quest_send_list (PACKETVER >= 20150513), 18023-18097 clif_quest_add,
//    18101-18109 clif_quest_delete, 18115-18150 clif_quest_update_objective,
//    18155-18160 clif_parse_questStateAck, 18166-18175 clif_quest_update_status,
//    18189-18205 clif_quest_show_event
//  - src/map/mob.cpp:3575-3578 (mob_dead calls quest_update_objective for the killer)
//
// Left out: party sharing of kill counts (quest_update_objective_sub needs parties, M4), instance maps
// for Location, pc_show_questinfo (quest icons over NPCs from questinfo), quest reload
// (quest_reload_check_sub), logging, and save_settings CHARSAVE_QUEST: a quest change is written by the
// next save (PRD §3.2 #8 keeps immediate writes for the economy only).
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Quests;

public static class QuestPort
{
    private const int MobIdPoring = 1002; // mob.hpp MOBID_PORING
    private const int NameLength = 24;    // mmo.hpp NAME_LENGTH

    /// <summary>quest_pc_login: the whole log when the player has quests not yet completed.</summary>
    public static int PcLogin(Player p, GameData data)
    {
        if (QuestLog.Of(p).Avail == 0) return 1;
        p.Send(SendList(p, data));
        return 0;
    }

    /// <summary>quest_time: when a quest taken now (time(nullptr) and localtime of <paramref name="clock"/>) expires (unix seconds), 0 for no limit.</summary>
    public static long QuestTime(QuestData? qi, TimeProvider clock)
    {
        if (qi is null || qi.Time < 0) return 0;
        if (!qi.TimeAt && qi.Time > 0) return clock.UnixSeconds() + qi.Time;
        if (qi.TimeAt)
        {
            var now = clock.GetUtcNow();
            var t = now.ToUnixTimeSeconds();
            var lt = DateTimeOffset.FromUnixTimeSeconds(t).ToOffset(clock.LocalTimeZone.GetUtcOffset(now));
            var timeToday = lt.Hour * 3600 + lt.Minute * 60 + lt.Second;
            var wday = (int)lt.DayOfWeek;
            var dayShift = 0;
            if (timeToday >= qi.Time % 86400) dayShift = 1; // Carry over to the next day
            if (qi.TimeWeek > -1)
                dayShift = qi.TimeWeek < wday + dayShift ? qi.TimeWeek + 7 - wday : qi.TimeWeek - wday;
            return t + dayShift * 86400 + qi.Time - timeToday;
        }
        return 0;
    }

    /// <summary>
    /// Test tooling, not in rAthena (Game API Quest.SetProgress, server MCP quest_progress): the quest in the log in
    /// that state, every hunting counter at its target when hunted, the time limit past when expired. 0 ok, -1 unknown quest.
    /// </summary>
    public static int SetProgress(Player p, GameData data, int questId, QuestState state, bool hunted, bool expired)
    {
        var qi = data.Quests.Get(questId);
        if (qi is null) return -1;
        var log = QuestLog.Of(p);
        var q = log.Entries.FirstOrDefault(e => e.QuestId == questId);
        if (q is not null && q.State == QuestState.Complete && state != QuestState.Complete)
        {
            Delete(p, questId); // a complete quest cannot go back (quest_update_status takes only open ones)
            q = null;
        }
        if (q is null)
        {
            Add(p, data, questId);
            q = log.Entries.First(e => e.QuestId == questId);
        }
        if (hunted)
        {
            for (var j = 0; j < qi.Objectives.Count && j < q.Count.Length; j++) q.Count[j] = qi.Objectives[j].Count;
            SendUpdateObjective(p, data, q);
        }
        if (expired) q.Time = 1;
        if (q.State != state) UpdateStatus(p, questId, state);
        QuestInfo.Show(p);
        return 0;
    }

    /// <summary>quest_add: 0 ok, -1 unknown quest or already in the log.</summary>
    public static int Add(Player p, GameData data, int questId)
    {
        var qi = data.Quests.Get(questId);
        if (qi is null) return -1; // quest_add: quest not found in DB.
        if (Check(p, data, questId, QuestCheck.HaveQuest) >= 0) return -1; // already has quest
        var log = QuestLog.Of(p);
        var q = new QuestEntry { QuestId = qi.Id, Time = (uint)QuestTime(qi, WallClock.Of(p)), State = QuestState.Active };
        // The character has some completed quests, make room before them so that they will stay at the end of the array
        log.Entries.Insert(log.Avail, q);
        SendAdd(p, data, q);
        SendUpdateObjective(p, data, q);
        return 0;
    }

    /// <summary>quest_change: replaces qid1 (not yet complete) with qid2; 0 ok, -1 otherwise.</summary>
    public static int Change(Player p, GameData data, int qid1, int qid2)
    {
        var qi = data.Quests.Get(qid2);
        if (qi is null) return -1;
        if (Check(p, data, qid2, QuestCheck.HaveQuest) >= 0) return -1;
        if (Check(p, data, qid1, QuestCheck.HaveQuest) < 0) return -1;
        var log = QuestLog.Of(p);
        var i = log.Entries.FindIndex(0, log.Avail, e => e.QuestId == qid1);
        if (i < 0) return -1; // has completed quest qid1
        var q = log.Entries[i] = new QuestEntry { QuestId = qi.Id, Time = (uint)QuestTime(qi, WallClock.Of(p)), State = QuestState.Active };
        p.Send(new ZcDelQuest { QuestId = (uint)qid1 });
        SendAdd(p, data, q);
        SendUpdateObjective(p, data, q);
        return 0;
    }

    /// <summary>quest_delete: removes the quest in any state; 0 ok, -1 not in the log.</summary>
    public static int Delete(Player p, int questId)
    {
        var log = QuestLog.Of(p);
        var i = log.Entries.FindIndex(e => e.QuestId == questId);
        if (i < 0) return -1;
        log.Entries.RemoveAt(i);
        p.Send(new ZcDelQuest { QuestId = (uint)questId });
        return 0;
    }

    /// <summary>quest_update_status: only quests not yet complete; completing moves the quest behind the others.</summary>
    public static int UpdateStatus(Player p, int questId, QuestState status)
    {
        var log = QuestLog.Of(p);
        var avail = log.Avail;
        var i = log.Entries.FindIndex(0, avail, e => e.QuestId == questId);
        if (i < 0) return -1;
        log.Entries[i].State = status;
        if (status < QuestState.Complete)
        {
            p.Send(new ZcActiveQuest { QuestId = (uint)questId, Active = (byte)(status == QuestState.Active ? 1 : 0) });
            return 0;
        }
        // The quest is complete, so it needs to be moved to the completed quests block at the end of the array.
        var last = avail - 1;
        if (i < last) (log.Entries[i], log.Entries[last]) = (log.Entries[last], log.Entries[i]);
        p.Send(new ZcDelQuest { QuestId = (uint)questId });
        return 0;
    }

    /// <summary>
    /// quest_check: -1 when the quest is not in the log; HaveQuest = state (inactive reads as active);
    /// PlayTime = 2 expired, 1 complete, 0 otherwise; Hunting = 2 every counter full, 1 expired, 0 otherwise.
    /// </summary>
    public static int Check(Player p, GameData data, int questId, QuestCheck type)
    {
        var q = QuestLog.Of(p).Entries.FirstOrDefault(e => e.QuestId == questId);
        if (q is null) return -1;
        var now = (uint)WallClock.Of(p).UnixSeconds();
        switch (type)
        {
            case QuestCheck.HaveQuest:
                return q.State == QuestState.Inactive ? 1 : (int)q.State; // inactive is sent as Q_ACTIVE
            case QuestCheck.PlayTime:
                return q.Time < now ? 2 : q.State == QuestState.Complete ? 1 : 0;
            case QuestCheck.Hunting:
                if (q.State is QuestState.Inactive or QuestState.Active)
                {
                    var objectives = data.Quests.Get(q.QuestId)?.Objectives ?? [];
                    var j = 0;
                    while (j < objectives.Count && q.Count[j] >= objectives[j].Count) j++;
                    if (j == objectives.Count) return 2;
                    if (q.Time < now) return 1;
                }
                return 0;
            default:
                return -1; // quest_check_quest: Unknown parameter
        }
    }

    /// <summary>quest_update_objective: a monster the player killed counts for every matching objective; quest drops roll.</summary>
    public static void UpdateObjective(MapInstance map, Player p, Mob md)
    {
        if (map.Data is not { } data) return;
        var log = QuestLog.Of(p);
        var avail = log.Avail;
        for (var i = 0; i < avail && i < log.Entries.Count; i++)
        {
            var q = log.Entries[i];
            if (q.State == QuestState.Complete) continue; // Skip complete quests
            var qi = data.Quests.Get(q.QuestId);
            if (qi is null) continue;
            const int totalCheck = 7; // Must pass all checks
            for (var j = 0; j < qi.Objectives.Count; j++)
            {
                var o = qi.Objectives[j];
                var check = 0;
                if (o.MobId == md.Data.Id) check = totalCheck;
                else if (o.MobId == 0)
                {
                    if (o.MinLevel == 0 || o.MinLevel <= md.Level) check++;
                    if (o.MaxLevel == 0 || o.MaxLevel >= md.Level) check++;
                    if (o.Race == data.Quests.RaceAll || o.Race == md.Data.Race) check++;
                    if (o.Size == QuestDb.SizeAll || o.Size == md.Data.Status.Size) check++;
                    if (o.Element == data.Quests.ElementAll || o.Element == md.Data.Element) check++;
                    if (o.Map is null || string.Equals(o.Map, map.Name, StringComparison.OrdinalIgnoreCase)) check++;
                    if (o.MobsAllowed.Count == 0 || o.MobsAllowed.Contains(md.Data.Id)) check++;
                }
                if (check == totalCheck && q.Count[j] < o.Count)
                {
                    q.Count[j]++;
                    SendUpdateObjective(p, data, q);
                }
            }
            // Process quest-granted extra drop bonuses
            foreach (var d in qi.Drops)
            {
                if (d.MobId != 0 && d.MobId != md.Data.Id) continue;
                if (d.Rate < 10000 && map.Random.Next(10000) >= d.Rate) continue;
                if (data.Items.Get(d.ItemId) is not { } item) continue;
                var r = InventoryOps.Add(p, data, new InventoryItem { NameId = item.Id, Identify = true }, d.Count);
                if (r != AddItemResult.Success) // Failed to obtain the item: clif_additem(sd, 0, 0, result)
                    p.Send(InventoryOps.PickupAck(new InventoryItem { Index = 0 }, item, 0, (byte)r));
            }
        }
        QuestInfo.Show(p); // quest.cpp:837 pc_show_questinfo
    }

    /// <summary>
    /// mob_dead (mob.cpp:3575-3578): in a party, every member of that party within AREA_SIZE of the monster counts the
    /// kill (map_foreachinallrange(quest_update_objective_sub), the killer included only when it is in range);
    /// without a party the killer counts it when it has quests.
    /// </summary>
    public static void UpdateObjectiveForKill(MapInstance map, Player sd, Mob md)
    {
        if (sd.Character.PartyId is > 0 and var partyId)
        {
            foreach (var p in map.Players.ToList())
            {
                if (Math.Abs(p.X - md.X) > MapInstance.AreaSize || Math.Abs(p.Y - md.Y) > MapInstance.AreaSize) continue;
                // quest_update_objective_sub: sd->avail_quests, same party
                if (QuestLog.Of(p).Avail == 0 || p.Character.PartyId != partyId) continue;
                UpdateObjective(map, p, md);
            }
        }
        else if (QuestLog.Of(sd).Avail > 0)
            UpdateObjective(map, sd, md);
    }

    // ---- packets ----

    /// <summary>clif_quest_send_list: ZC_ALL_QUEST_LIST3 with every quest not yet complete.</summary>
    public static ZcAllQuestList3 SendList(Player p, GameData data)
    {
        const int size = 22 + NameLength;
        var log = QuestLog.Of(p);
        var avail = log.Avail;
        var limit = Math.Min((0xFFFF - 8) / (15 + size * QuestDb.MaxQuestObjectives), avail); // clif_quest_len
        var quests = new List<ZcAllQuestList3Sub>();
        for (var i = 0; i < limit; i++)
        {
            var q = log.Entries[i];
            var qi = data.Quests.Get(q.QuestId);
            var objectives = qi?.Objectives ?? [];
            var entry = new ZcAllQuestList3Sub
            {
                QuestId = (uint)q.QuestId, Active = (byte)q.State, RemainingTime = (uint)(q.Time - (qi?.Time ?? 0)), Time = (uint)q.Time,
            };
            for (var j = 0; j < objectives.Count; j++)
            {
                var o = objectives[j];
                var mob = data.Mobs.Get(o.MobId);
                entry.Hunts.Add(new ZcAllQuestList3Hunt
                {
                    HuntIdent = (uint)(q.QuestId * 1000 + j), MobType = (uint)MobType(o),
                    MobId = (uint)(mob is not null && o.MobId > 0 ? o.MobId : MobIdPoring),
                    MinLevel = (short)o.MinLevel, MaxLevel = (short)o.MaxLevel, Count = (short)q.Count[j], MaxCount = (short)o.Count,
                    MobName = Cut(mob is not null && o.MobId > 0 ? mob.JapaneseName : QuestString(o, data)), // safestrncpy NAME_LENGTH
                });
            }
            quests.Add(entry);
        }
        return new ZcAllQuestList3 { Num = limit, Quests = quests };
    }

    /// <summary>clif_quest_add: ZC_ADD_QUEST_EX, then ZC_HUNTING_QUEST_INFO.</summary>
    public static void SendAdd(Player p, GameData data, QuestEntry q)
    {
        var qi = data.Quests.Get(q.QuestId);
        if (qi is null) return;
        var packet = new ZcAddQuestEx
        {
            QuestId = (uint)q.QuestId,
            Active = (byte)q.State,
            // rathena writes one byte at offset 7 (WFIFOB of the start time); the other three are not set
            QuestSvrTime = (byte)(q.Time - qi.Time),
            QuestEndTime = (int)q.Time,
            HuntCount = (short)qi.Objectives.Count,
        };
        var info = new ZcHuntingQuestInfo();
        for (var i = 0; i < qi.Objectives.Count; i++)
        {
            var o = qi.Objectives[i];
            var mob = data.Mobs.Get(o.MobId);
            packet.Hunts[i] = new ZcAddQuestExSub
            {
                HuntIdent = (uint)(q.QuestId * 1000 + i),
                MobType = (uint)MobType(o),
                // 0 can't be used as it displays "Novice" job regardless of the clif_mobtype_name
                MobId = (uint)(mob is not null && o.MobId > 0 ? o.MobId : MobIdPoring),
                LevelMin = (short)o.MinLevel,
                LevelMax = (short)o.MaxLevel,
                HuntCount = (short)q.Count[i],
                MobName = Cut(mob is not null && o.MobId > 0 ? mob.JapaneseName : QuestString(o, data)),
            };
            info.Info.Add(new ZcHuntingQuestInfoSub { HuntIdent = (uint)(q.QuestId * 1000 + i), MobId = (uint)o.MobId, MaxCount = (short)o.Count, Count = (short)q.Count[i] });
        }
        p.Send(packet);
        p.Send(info);
    }

    /// <summary>clif_quest_update_objective: ZC_UPDATE_MISSION_HUNT_EX with every counter of the quest.</summary>
    public static void SendUpdateObjective(Player p, GameData data, QuestEntry q)
    {
        var qi = data.Quests.Get(q.QuestId);
        if (qi is null) return;
        var packet = new ZcUpdateMissionHuntEx { HuntCount = (short)qi.Objectives.Count };
        for (var i = 0; i < qi.Objectives.Count; i++)
            packet.Hunts.Add(new ZcUpdateMissionHuntExSub
            {
                QuestId = (uint)q.QuestId, HuntIdent = (uint)(q.QuestId * 1000 + i),
                MaxCount = (short)qi.Objectives[i].Count, Count = (short)q.Count[i],
            });
        p.Send(packet);
    }

    /// <summary>clif_parse_questStateAck: CZ_ACTIVE_QUEST.</summary>
    public static void ParseStateAck(Player p, int questId, bool active) =>
        UpdateStatus(p, questId, active ? QuestState.Active : QuestState.Inactive);

    /// <summary>clif_quest_show_event: ZC_QUEST_NOTIFY_EFFECT for one NPC, to this player only.</summary>
    public static void ShowEvent(Player p, Unit npc, int effect, int color) =>
        p.Send(new ZcQuestNotifyEffect { NpcId = (uint)npc.Id, X = (ushort)npc.X, Y = (ushort)npc.Y, Effect = (ushort)effect, Color = (ushort)color });

    /// <summary>The "mob type" of an objective: race, else size, else element (each is the ALL value when not set).</summary>
    private static int MobType(QuestObjective o) => o.Race != 0 ? o.Race : o.Size != 0 ? o.Size : o.Element != 0 ? o.Element : 0;

    /// <summary>safestrncpy(dst, s, NAME_LENGTH) for a str 24 field: at most 23 bytes, the writer adds the NUL.</summary>
    private static byte[] Cut(string s)
    {
        var b = Encoding.Latin1.GetBytes(s);
        return b.Length < NameLength ? b : b[..(NameLength - 1)];
    }

    /// <summary>clif_quest_string: "map, race, size, element" for objectives without a monster.</summary>
    public static string QuestString(QuestObjective o, GameData data)
    {
        string race = o.Race switch
        {
            0 => "Formless", 1 => "Undead", 2 => "Brute", 3 => "Plant", 4 => "Insect",
            5 => "Fish", 6 => "Demon", 7 => "Demihuman", 8 => "Angel", 9 => "Dragon", _ => "",
        };
        string size = o.Size switch { 0 => "Small", 1 => "Medium", 2 => "Large", _ => "" };
        string ele = o.Element switch
        {
            0 => "Neutral Element", 1 => "Water Element", 2 => "Earth Element", 3 => "Fire Element", 4 => "Wind Element",
            5 => "Poison Element", 6 => "Holy Element", 7 => "Shadow Element", 8 => "Ghost Element", 9 => "Undead Element", _ => "",
        };
        var parts = new[] { o.MapName, race, size, ele }.Where(s => s.Length > 0);
        return string.Join(", ", parts);
    }
}
