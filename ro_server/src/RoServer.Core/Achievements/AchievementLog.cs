// A player's achievements (rathena map_session_data::achievement_data and titles, mmo.hpp struct achievement).
// Like rathena the list keeps the incomplete achievements first and the completed ones after them
// (achievement_add, achievement_update_achievement move entries to keep that order); ZC_ALL_ACH_LIST
// sends them in this order.
using System.Runtime.CompilerServices;
using RoServer.Core.Units;

namespace RoServer.Core.Achievements;

/// <summary>struct achievement (mmo.hpp): counters, completed and rewarded as Unix times.</summary>
public sealed class AchievementEntry
{
    public int Id { get; set; }
    public int[] Count { get; set; } = new int[AchievementDb.MaxObjectives];
    public long Completed { get; set; }
    public long Rewarded { get; set; }
    public int Score { get; set; }

    public AchievementEntry Clone() => new() { Id = Id, Count = (int[])Count.Clone(), Completed = Completed, Rewarded = Rewarded, Score = Score };
}

public sealed class AchievementLog
{
    private static readonly ConditionalWeakTable<Player, AchievementLog> Logs = new();

    public static AchievementLog Of(Player p) => Logs.GetValue(p, _ => new AchievementLog());

    /// <summary>achievement_data.achievements: incomplete ones first, then completed ones.</summary>
    public List<AchievementEntry> Entries { get; } = [];
    public int IncompleteCount { get; set; }
    public int Level { get; set; }
    public int TotalScore { get; set; }
    /// <summary>sd->titles: title ids of completed achievements.</summary>
    public List<int> Titles { get; } = [];
    /// <summary>achievement_data.save: changed since the last write.</summary>
    public bool Dirty { get; set; }
    /// <summary>Achievement ids the database holds rows for (the saver deletes the rest).</summary>
    public HashSet<int> Stored { get; } = [];
    /// <summary>The list came from the database (or a test set it): only then is it written back.</summary>
    public bool Loaded { get; set; }

    public int Count => Entries.Count;
    public int CompletedCount => Entries.Count - IncompleteCount;

    public AchievementEntry? Find(int id) => Entries.FirstOrDefault(e => e.Id == id);

    /// <summary>intif_parse_achievements: incomplete rows go to the front, completed ones to the back.</summary>
    public void Load(IEnumerable<AchievementEntry> rows)
    {
        Entries.Clear();
        Stored.Clear();
        var list = rows.ToList();
        Entries.AddRange(list.Where(e => e.Completed == 0));
        IncompleteCount = Entries.Count;
        Entries.AddRange(list.Where(e => e.Completed != 0));
        foreach (var e in list) Stored.Add(e.Id);
        Dirty = false;
    }

    /// <summary>A copy for saving (taken on the map queue).</summary>
    public IReadOnlyList<AchievementEntry> Snapshot() => Entries.ConvertAll(e => e.Clone());
}
