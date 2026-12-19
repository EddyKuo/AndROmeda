// The quest database: db/quest_db.yml with its Renewal and import files (PRD §3.2 #23, #30).
// Ported from rathena src/map/quest.cpp:42-447 QuestDatabase::parseBodyNode and 449-510
// split_exact_quest_time, src/common/timer.cpp:467-515 solve_time (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - Warnings for bad entries are not printed; a bad entry is skipped as rathena does.
// - TimeLimit "+..." is solved once at load like rathena (solve_time against the load time), so
//   month and year steps use the calendar of the load day.
using RoServer.Core.Data;
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Quests;

/// <summary>s_quest_objective. MobId 0 means "any monster matching the filters".</summary>
public sealed class QuestObjective
{
    public int Index { get; set; }
    public int MobId { get; set; }
    public int Count { get; set; }
    public int MinLevel { get; set; }
    public int MaxLevel { get; set; }
    /// <summary>e_race; RaceAll when not filtered.</summary>
    public int Race { get; set; }
    /// <summary>e_size; SizeAll when not filtered.</summary>
    public int Size { get; set; }
    /// <summary>e_element; ElementAll when not filtered.</summary>
    public int Element { get; set; }
    /// <summary>Location: the map kills count on; null for any map (mapid -1).</summary>
    public string? Map { get; set; }
    /// <summary>MapName: shown in the quest window.</summary>
    public string MapName { get; set; } = "";
    public List<int> MobsAllowed { get; } = [];
}

/// <summary>s_quest_dropitem.</summary>
public sealed class QuestDrop
{
    public int ItemId { get; set; }
    public int Count { get; set; }
    public int Rate { get; set; }
    public int MobId { get; set; }
}

/// <summary>s_quest_db.</summary>
public sealed class QuestData
{
    public int Id { get; init; }
    public string Title { get; set; } = "";
    /// <summary>Seconds; with TimeAt the time of day (seconds after midnight).</summary>
    public long Time { get; set; }
    public bool TimeAt { get; set; }
    /// <summary>Day of week for TimeAt (0 Sunday), -1 for every day.</summary>
    public int TimeWeek { get; set; } = -1;
    public List<QuestObjective> Objectives { get; } = [];
    public List<QuestDrop> Drops { get; } = [];
}

public sealed class QuestDb
{
    public const int MaxQuestObjectives = 3; // mmo.hpp MAX_QUEST_OBJECTIVES
    public const int SizeAll = 3;            // map.hpp e_size SZ_ALL

    private readonly Dictionary<int, QuestData> _quests = new();

    /// <summary>map.hpp e_race RC_ALL and e_element ELE_ALL (read from rathena at load).</summary>
    public int RaceAll { get; private set; } = 12;
    public int ElementAll { get; private set; } = 10;

    public QuestData? Get(int id) => _quests.GetValueOrDefault(id);
    public int Count => _quests.Count;

    /// <summary>Test helper: adds or replaces one quest.</summary>
    public void Add(QuestData q) => _quests[q.Id] = q;

    /// <summary>Reads quest_db.yml; a '+' TimeLimit is solved against <paramref name="clock"/>'s local time (the system clock by default).</summary>
    public static QuestDb Load(RathenaPaths paths, ItemDb items, MobDb mobs, IReadOnlyDictionary<string, MapCells> maps, TimeProvider? clock = null)
    {
        var now = (clock ?? TimeProvider.System).LocalNow(); // quest_db: solve_time(time(nullptr)) at load
        var db = new QuestDb();
        var mapHpp = Path.Combine(paths.Root, "src", "map", "map.hpp");
        var races = File.Exists(mapHpp) ? RathenaConstants.ReadEnum(mapHpp, "enum e_race : int8{") : new();
        var elements = File.Exists(mapHpp) ? RathenaConstants.ReadEnum(mapHpp, "enum e_element : int8{") : new();
        if (races.TryGetValue("RC_ALL", out var rcAll)) db.RaceAll = (int)rcAll;
        if (elements.TryGetValue("ELE_ALL", out var eleAll)) db.ElementAll = (int)eleAll;
        foreach (var node in Bodies(paths, "db/quest_db.yml", "QUEST_DB"))
            db.Parse(node, items, mobs, maps, races, elements, now);
        return db;
    }

    private void Parse(YamlMappingNode node, ItemDb items, MobDb mobs, IReadOnlyDictionary<string, MapCells> maps,
        Dictionary<string, long> races, Dictionary<string, long> elements, DateTime now)
    {
        if (Str(node, "Id") is not { } idText || !int.TryParse(idText, out var questId)) return;
        var exists = _quests.TryGetValue(questId, out var quest);
        if (!exists)
        {
            if (!Has(node, "Title")) return;
            quest = new QuestData { Id = questId };
        }
        if (Str(node, "Title") is { } title) quest!.Title = title;

        if (Str(node, "TimeLimit") is { } time)
        {
            if (time.Contains('+'))
            {
                var diff = SolveTime(time, now);
                if (diff <= 0) return; // Incorrect TimeLimit format
                quest!.Time = diff;
            }
            else
            {
                // '+' not found, set to specific time
                if (!SplitExactQuestTime(time, out var week, out var day, out var hour, out var minute, out var second)) return;
                quest!.Time = week > 0 ? hour * 3600 + minute * 60 + second : day * 86400 + hour * 3600 + minute * 60 + second;
                quest.TimeAt = true;
                quest.TimeWeek = week;
            }
        }
        else if (!exists)
        {
            quest!.Time = 0;
            quest.TimeAt = false;
            quest.TimeWeek = -1;
        }

        if (node.Children.TryGetValue(new YamlScalarNode("Targets"), out var targets) && targets is YamlSequenceNode targetList)
        {
            foreach (var t in targetList.Children.OfType<YamlMappingNode>())
            {
                if (quest!.Objectives.Count >= MaxQuestObjectives) return; // Targets list exceeds the maximum
                if (!Has(t, "Mob") && !Has(t, "Id")) return;
                int index = 0, mobId = 0;
                QuestObjective? target;
                if (Str(t, "Mob") is { } mobName)
                {
                    if (mobs.Get(mobName) is not { } mob) return; // Mob does not exist
                    mobId = mob.Id;
                    target = quest.Objectives.FirstOrDefault(o => o.MobId == mobId);
                }
                else
                {
                    index = Int(t, "Id");
                    if (index <= 0) return; // 'Id' can't be 0
                    target = quest.Objectives.FirstOrDefault(o => o.Index == index);
                }
                if (target is null)
                {
                    if (!Has(t, "Count")) return; // Targets has no Count value specified
                    target = new QuestObjective { Index = index, MobId = mobId, Race = RaceAll, Size = SizeAll, Element = ElementAll };
                }
                if (!Has(t, "Mob"))
                {
                    if (Has(t, "MinLevel")) target.MinLevel = Int(t, "MinLevel");
                    if (Has(t, "MaxLevel"))
                    {
                        var level = Int(t, "MaxLevel");
                        if (target.MinLevel > level) level = 275; // MAX_LEVEL (Renewal)
                        target.MaxLevel = level;
                    }
                    if (Str(t, "Race") is { } race)
                    {
                        if (!races.TryGetValue("RC_" + race.ToUpperInvariant(), out var c)) return; // Invalid race
                        if (c < 0 || c > RaceAll || c == races.GetValueOrDefault("RC_PLAYER_HUMAN", -1) || c == races.GetValueOrDefault("RC_PLAYER_DORAM", -1)) return;
                        target.Race = (int)c;
                    }
                    if (Str(t, "Size") is { } size)
                    {
                        var c = size.ToUpperInvariant() switch { "SMALL" => 0, "MEDIUM" => 1, "LARGE" => 2, "ALL" => SizeAll, _ => -1 };
                        if (c < 0) return; // Invalid size type
                        target.Size = c;
                    }
                    if (Str(t, "Element") is { } element)
                    {
                        if (!elements.TryGetValue("ELE_" + element.ToUpperInvariant(), out var c) || c < 0 || c > ElementAll) return;
                        target.Element = (int)c;
                    }
                    if (Str(t, "Location") is { } location)
                    {
                        var all = string.Equals(location, "All", StringComparison.OrdinalIgnoreCase);
                        if (!all && !maps.ContainsKey(location)) return; // Map not found
                        target.Map = all ? null : location;
                    }
                    if (Str(t, "MapName") is { } mapName) target.MapName = mapName;
                    if (Map(t, "MapMobTargets") is { } allowed)
                        foreach (var (k, v) in allowed.Children)
                        {
                            if (mobs.Get(k.ToString()) is not { } mob) continue;
                            if (!string.Equals(v.ToString(), "true", StringComparison.OrdinalIgnoreCase)) { target.MobsAllowed.Remove(mob.Id); continue; }
                            if (!target.MobsAllowed.Contains(mob.Id)) target.MobsAllowed.Add(mob.Id);
                        }
                    // if max_level is set, min_level is 1
                    if (target.MinLevel == 0 && target.MaxLevel > 0) target.MinLevel = 1;
                }
                if (Has(t, "Count")) target.Count = Int(t, "Count");
                if (!quest.Objectives.Contains(target)) quest.Objectives.Add(target); // rathena pushes an existing target again (import override); not repeated here
            }
        }

        if (node.Children.TryGetValue(new YamlScalarNode("Drops"), out var drops) && drops is YamlSequenceNode dropList)
        {
            foreach (var d in dropList.Children.OfType<YamlMappingNode>())
            {
                var mobId = 0;
                if (Str(d, "Mob") is { } mobName)
                {
                    if (mobs.Get(mobName) is not { } mob) continue;
                    mobId = mob.Id;
                }
                var target = quest!.Drops.FirstOrDefault(x => x.MobId == mobId);
                var targetExists = target is not null;
                if (!targetExists)
                {
                    if (!Has(d, "Item") || !Has(d, "Rate")) continue;
                    target = new QuestDrop { MobId = mobId };
                }
                if (Str(d, "Item") is { } itemName)
                {
                    if (items.Get(itemName) is not { } item) continue; // Item does not exist
                    target!.ItemId = item.Id;
                }
                if (Has(d, "Count")) target!.Count = InventoryStackable(items, target!.ItemId) ? Int(d, "Count") : 1; // non-stackable: capped to 1
                else if (!targetExists) target!.Count = 1;
                if (Has(d, "Rate")) target!.Rate = Int(d, "Rate");
                if (!targetExists) quest.Drops.Add(target!);
            }
        }

        if (!exists) _quests[questId] = quest!;
    }

    private static bool InventoryStackable(ItemDb items, int id) => items.Get(id) is { } d && Items.InventoryOps.IsStackable(d);

    /// <summary>solve_time: seconds from now to now + the "+1d +3h +10mn" offsets.</summary>
    public static long SolveTime(string modif, DateTime now)
    {
        int sec = 0, min = 0, hour = 0, day = 0, mon = 0, year = 0;
        var i = 0;
        while (i < modif.Length)
        {
            var value = Atoi(modif, i);
            if (value == 0) { i++; continue; }
            if (modif[i] is '-' or '+') i++;
            while (i < modif.Length && char.IsAsciiDigit(modif[i])) i++;
            if (i >= modif.Length) break;
            var c = modif[i];
            if (c == 's') { sec += value; i++; }
            else if (c == 'n') { min += value; i++; }
            else if (c == 'm' && i + 1 < modif.Length && modif[i + 1] == 'n') { min += value; i += 2; }
            else if (c == 'h') { hour += value; i++; }
            else if (c is 'd' or 'j') { day += value; i++; }
            else if (c == 'm') { mon += value; i++; }
            else if (c is 'y' or 'a') { year += value; i++; }
            else i++;
        }
        var then = now.AddYears(year).AddMonths(mon).AddDays(day).AddHours(hour).AddMinutes(min).AddSeconds(sec);
        return (long)(then - now).TotalSeconds;
    }

    /// <summary>split_exact_quest_time: "4h", "SUNDAY 0h", "1d 12h 30mn".</summary>
    public static bool SplitExactQuestTime(string modif, out int week, out int day, out int hour, out int minute, out int second)
    {
        int w = -1, d = -1, h = -1, mn = -1, s = -1;
        var i = 0;
        string[] days = ["SUNDAY", "MONDAY", "TUESDAY", "WEDNESDAY", "THURSDAY", "FRIDAY", "SATURDAY"];
        while (i < modif.Length)
        {
            var value = Atoi(modif, i);
            if (modif[i] is '-' or '+') i++;
            while (i < modif.Length && char.IsAsciiDigit(modif[i])) i++;
            if (i >= modif.Length) break;
            var dayIndex = Array.FindIndex(days, n => string.Compare(modif, i, n, 0, n.Length, StringComparison.OrdinalIgnoreCase) == 0);
            if (dayIndex >= 0) { w = dayIndex; i += days[dayIndex].Length; }
            else if (modif[i] == 's') { s = value; i++; }
            else if (modif[i] == 'm' && i + 1 < modif.Length && modif[i + 1] == 'n') { mn = value; i += 2; }
            else if (modif[i] == 'h') { h = value; i++; }
            else if (modif[i] is 'd' or 'j') { d = value; i++; }
            else i++;
        }
        week = w;
        day = Math.Max(0, d);
        hour = h;
        minute = Math.Max(0, mn);
        second = Math.Max(0, s);
        return !(h < 0 || h > 23 || mn > 59 || s > 59); // hour is required
    }

    /// <summary>atoi: optional sign and leading digits, 0 when none.</summary>
    private static int Atoi(string s, int i)
    {
        var sign = 1;
        if (i < s.Length && s[i] is '-' or '+') { sign = s[i] == '-' ? -1 : 1; i++; }
        var v = 0L;
        while (i < s.Length && char.IsAsciiDigit(s[i]) && v < int.MaxValue) v = v * 10 + (s[i++] - '0');
        return (int)Math.Clamp(sign * v, int.MinValue, int.MaxValue);
    }
}
