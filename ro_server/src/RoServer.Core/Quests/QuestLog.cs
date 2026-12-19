// A character's quest log (rathena map_session_data quest_log / num_quests / avail_quests,
// struct quest in src/common/mmo.hpp). Saved in table quest (db/migrations, rathena sql-files
// main.sql `quest`). Owned by the player's map actor.
using RoServer.Core.Units;

namespace RoServer.Core.Quests;

/// <summary>e_quest_state (mmo.hpp).</summary>
public enum QuestState : byte { Inactive = 0, Active = 1, Complete = 2 }

/// <summary>e_quest_check_type (quest.hpp): what checkquest asks.</summary>
public enum QuestCheck { HaveQuest = 0, PlayTime = 1, Hunting = 2 }

/// <summary>struct quest: id, expire time (unix seconds, 0 = none), state and the kill counters.</summary>
public sealed class QuestEntry
{
    public int QuestId { get; set; }
    public uint Time { get; set; }
    public QuestState State { get; set; }
    public int[] Count { get; set; } = new int[QuestDb.MaxQuestObjectives];

    public QuestEntry Clone() => new() { QuestId = QuestId, Time = Time, State = State, Count = (int[])Count.Clone() };
}

public sealed class QuestLog
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, QuestLog> Logs = new();

    public static QuestLog Of(Player p) => Logs.GetValue(p, _ => new QuestLog());

    /// <summary>
    /// rathena's quest_log array: quests not yet complete first (avail_quests of them), completed quests at the end.
    /// </summary>
    public List<QuestEntry> Entries { get; } = [];

    /// <summary>sd->avail_quests.</summary>
    public int Avail => Entries.Count(e => e.State != QuestState.Complete);

    /// <summary>Loads the saved log: incomplete quests first, as intif_parse_questlog does.</summary>
    /// <summary>True once the log was read from the database; a save leaves the rows alone before that.</summary>
    public bool Loaded { get; private set; }

    public void Load(IEnumerable<QuestEntry> entries)
    {
        Loaded = true;
        Entries.Clear();
        var list = entries.ToList();
        Entries.AddRange(list.Where(e => e.State != QuestState.Complete));
        Entries.AddRange(list.Where(e => e.State == QuestState.Complete));
    }

    public List<QuestEntry> Snapshot() => Entries.Select(e => e.Clone()).ToList();
}
