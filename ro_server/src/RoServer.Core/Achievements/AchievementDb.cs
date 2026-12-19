// db/achievement_db.yml and db/achievement_level_db.yml (with the Renewal imports).
// Ported from rathena src/map/achievement.cpp:44-381 (AchievementDatabase::parseBodyNode, loadingFinished,
// mobexists, AchievementLevelDatabase::parseBodyNode) and achievement.hpp:21-71 (e_achievement_group,
// e_achievement_info, e_title_table) (commit 1c33058), GPL-3.0.
// Conditions and reward scripts stay text: RoServer.Host compiles and runs them through the script layer
// (IAchievementScripts). Left out: the Map field of AG_CHATTING (that group is commented out in rathena's
// achievement_update_objectives as well), reloading.
using RoServer.Core.Data;
using YamlDotNet.RepresentationModel;

namespace RoServer.Core.Achievements;

/// <summary>e_achievement_group (achievement.hpp:21-45).</summary>
public enum AchievementGroup
{
    None = 0, AddFriend, Adventure, Baby, Battle, Chatting, ChattingCount, ChattingCreate, ChattingDying, Eat, GetItem,
    GetZeny, GoalAchieve, GoalLevel, GoalStatus, JobChange, Marry, Party, EnchantFail, EnchantSuccess, SpendZeny, Taming, Max,
}

/// <summary>e_achievement_info (achievement.hpp:47-65).</summary>
public static class AchieveInfo
{
    public const int Count1 = 1, Count10 = 10, Complete = 11, CompleteDate = 12, GotReward = 13, Level = 14, Score = 15;
}

public sealed record AchievementTarget(int Mob, int Count);

public sealed class AchievementData
{
    public int Id { get; init; }
    public string Name { get; set; } = "";
    public AchievementGroup Group { get; set; }
    /// <summary>Objective index (0..9) -> target.</summary>
    public SortedDictionary<int, AchievementTarget> Targets { get; } = [];
    public List<int> Dependents { get; } = [];
    /// <summary>Script text "achievement_condition( ... );", null for none.</summary>
    public string? Condition { get; set; }
    public int RewardItem { get; set; }
    public int RewardAmount { get; set; } = 1;
    public string? RewardScript { get; set; }
    public int TitleId { get; set; }
    public int Score { get; set; }
}

public sealed class AchievementDb
{
    /// <summary>MAX_ACHIEVEMENT_OBJECTIVES, MAX_ACHIEVEMENT_DEPENDENTS (mmo.hpp).</summary>
    public const int MaxObjectives = 10, MaxDependents = 20;
    /// <summary>e_title_table (achievement.hpp:67-71).</summary>
    public const int TitleBase = 1000, TitleMax = 1046;

    // rathena keeps achievement_db in a std::unordered_map (database.hpp:86) and walks it in libstdc++'s hash order
    // (achievement.cpp:645, 1109). ro_server walks by id on purpose: same achievements and final points, only the order
    // of the ZC_ACH_UPDATE packets in between differs (426-rathena-diff.md section 7.2, live batch 46).
    private readonly SortedDictionary<int, AchievementData> _all = [];
    private readonly HashSet<int> _mobs = [];
    /// <summary>Zero-based level -> points needed (AchievementLevelDatabase stores Level - 1).</summary>
    private readonly SortedDictionary<int, int> _levels = [];

    /// <summary>battle_config.feature_achievement.</summary>
    public bool Enabled { get; set; } = true;

    public static AchievementDb Empty { get; } = new();

    public IReadOnlyCollection<AchievementData> All => _all.Values;
    public int Count => _all.Count;
    public AchievementData? Get(int id) => _all.GetValueOrDefault(id);
    public bool Exists(int id) => _all.ContainsKey(id);

    /// <summary>Points needed for a zero-based level, null when the table has no such level.</summary>
    public int? LevelPoints(int level) => _levels.TryGetValue(level, out var p) ? p : null;

    /// <summary>AchievementDatabase::mobexists: only kills of these monsters can count.</summary>
    public bool MobExists(int mobId) => Enabled && _mobs.Contains(mobId);

    /// <summary>For tests and new content: adds or replaces an entry.</summary>
    public void Put(AchievementData a)
    {
        _all[a.Id] = a;
        foreach (var t in a.Targets.Values) if (t.Mob != 0) _mobs.Add(t.Mob);
    }

    public void PutLevel(int level, int points) => _levels[level - 1] = points;

    public static AchievementDb Load(RathenaPaths paths, ItemDb items, MobDb mobs, Action<string>? warn = null)
    {
        var db = new AchievementDb();
        foreach (var node in RathenaYaml.Bodies(paths, "db/achievement_db.yml", "ACHIEVEMENT_DB"))
            db.Parse(node, items, mobs, warn);
        // loadingFinished: drop dependents that do not exist
        foreach (var a in db._all.Values)
            a.Dependents.RemoveAll(d =>
            {
                if (db._all.ContainsKey(d)) return false;
                warn?.Invoke($"achievement_read_db: An invalid Dependent ID {d} was given for Achievement {a.Id}. Removing from list.");
                return true;
            });
        foreach (var node in RathenaYaml.Bodies(paths, "db/achievement_level_db.yml", "ACHIEVEMENT_LEVEL_DB"))
        {
            if (!RathenaYaml.Has(node, "Level") || !RathenaYaml.Has(node, "Points")) continue;
            var level = RathenaYaml.Int(node, "Level");
            if (level == 0) { warn?.Invoke("Invalid achievement level 0 (minimum value: 1), skipping."); continue; }
            db._levels[level - 1] = RathenaYaml.Int(node, "Points");
        }
        return db;
    }

    private void Parse(YamlMappingNode node, ItemDb items, MobDb mobs, Action<string>? warn)
    {
        if (RathenaYaml.Str(node, "Id") is not { } idText || !int.TryParse(idText, out var id)) return;
        var exists = _all.TryGetValue(id, out var a);
        if (a is null)
        {
            if (!RathenaYaml.Has(node, "Name")) return;
            a = new AchievementData { Id = id };
        }
        if (RathenaYaml.Str(node, "Group") is { } groupName)
        {
            // "AG_" + Group through script_get_constant (constants ignore case)
            if (!Enum.TryParse<AchievementGroup>(groupName.Replace("_", ""), ignoreCase: true, out var g) || g is AchievementGroup.None or AchievementGroup.Max)
            {
                warn?.Invoke($"Invalid Group {groupName} for achievement {id}, skipping.");
                return;
            }
            a.Group = g;
        }
        if (RathenaYaml.Str(node, "Name") is { } name) a.Name = name;
        if (node.Children.TryGetValue(new YamlScalarNode("Targets"), out var targets) && targets is YamlSequenceNode seq)
        {
            foreach (var t in seq.Children.OfType<YamlMappingNode>())
            {
                if (RathenaYaml.Str(t, "Id") is not { } tidText || !int.TryParse(tidText, out var tid)) continue;
                if (tid >= MaxObjectives)
                {
                    warn?.Invoke($"Target Id is out of valid range [0,{MaxObjectives}], skipping.");
                    continue;
                }
                var had = a.Targets.TryGetValue(tid, out var target);
                if (!had && !RathenaYaml.Has(t, "Count") && !RathenaYaml.Has(t, "Mob"))
                {
                    warn?.Invoke("Target has no data specified, skipping.");
                    return;
                }
                var count = target?.Count ?? 1;
                if (RathenaYaml.Has(t, "Count"))
                {
                    count = RathenaYaml.Int(t, "Count");
                    if (count == 0)
                    {
                        if (had) { a.Targets.Remove(tid); continue; }
                        warn?.Invoke("Target count has to be > 0, skipping.");
                        return;
                    }
                }
                var mob = target?.Mob ?? 0;
                if (RathenaYaml.Str(t, "Mob") is { } mobName)
                {
                    if (a.Group is not (AchievementGroup.Battle or AchievementGroup.Taming))
                    {
                        warn?.Invoke("Target Mob is only supported for targets in group AG_BATTLE or AG_TAMING, skipping.");
                        continue;
                    }
                    if (mobs.Get(mobName) is not { } m)
                    {
                        warn?.Invoke($"Target Mob {mobName} does not exist, skipping.");
                        return;
                    }
                    mob = m.Id;
                    _mobs.Add(mob);
                }
                a.Targets[tid] = new AchievementTarget(mob, count);
            }
        }
        if (RathenaYaml.Str(node, "Condition") is { } condition)
            a.Condition = condition.Contains("achievement_condition", StringComparison.Ordinal) ? condition : $"achievement_condition( {condition} );";
        if (RathenaYaml.Map(node, "Dependents") is { } deps)
            foreach (var (k, v) in deps.Children)
            {
                if (!int.TryParse(k.ToString(), out var dep)) continue;
                if (string.Equals((v as YamlScalarNode)?.Value, "true", StringComparison.OrdinalIgnoreCase))
                {
                    if (a.Dependents.Contains(dep)) { warn?.Invoke($"Dependent achievement {dep} is already part of the list, skipping."); continue; }
                    if (a.Dependents.Count >= MaxDependents) { warn?.Invoke($"Maximum amount ({MaxDependents}) of dependent achievements reached, skipping."); break; }
                    a.Dependents.Add(dep);
                }
                else a.Dependents.Remove(dep);
            }
        if (RathenaYaml.Map(node, "Rewards") is { } rewards)
        {
            if (RathenaYaml.Str(rewards, "Item") is { } itemName)
            {
                if (items.Get(itemName) is not { } item)
                {
                    warn?.Invoke($"Reward Item {itemName} does not exist, skipping.");
                    return;
                }
                a.RewardItem = item.Id;
            }
            if (RathenaYaml.Has(rewards, "Amount")) a.RewardAmount = RathenaYaml.Int(rewards, "Amount");
            if (RathenaYaml.Str(rewards, "Script") is { } script) a.RewardScript = script;
            if (RathenaYaml.Has(rewards, "TitleId"))
            {
                var title = RathenaYaml.Int(rewards, "TitleId");
                if (title is < TitleBase or > TitleMax)
                {
                    warn?.Invoke($"Reward Title ID {title} does not exist ({TitleBase}~{TitleMax}), skipping.");
                    return;
                }
                a.TitleId = title;
            }
        }
        if (RathenaYaml.Has(node, "Score")) a.Score = RathenaYaml.Int(node, "Score");
        if (!exists) _all[id] = a;
    }
}
