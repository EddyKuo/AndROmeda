// db/battleground_db.yml (with its import file): the battleground types of the queue system and their maps.
// Ported from rathena src/map/battleground.cpp:36-405 BattlegroundDatabase::parseBodyNode, 410-425 bg_search_name,
// src/map/battleground.hpp:17-89 (MAX_BG_MEMBERS, s_battleground_team / _map / _type) (commit 1c33058), GPL-3.0.
// Left out: the name's resize(NAME_LENGTH) padding (names are compared up to the first NUL there).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_battleground_team: respawn point and the team's events.</summary>
public sealed record BattlegroundTeamInfo(int WarpX, int WarpY, string QuitEvent, string DeathEvent, string ActiveEvent, string BgIdVar)
{
    public static BattlegroundTeamInfo Empty { get; } = new(0, 0, "", "", "", "");
}

/// <summary>s_battleground_map.</summary>
public sealed class BattlegroundMap
{
    public int Id { get; init; }
    public string Map { get; init; } = "";
    public BattlegroundTeamInfo Team1 { get; init; } = BattlegroundTeamInfo.Empty;
    public BattlegroundTeamInfo Team2 { get; init; } = BattlegroundTeamInfo.Empty;
    public string StartEvent { get; init; } = "";
    /// <summary>isReserved: bg_reserve / bg_unbook.</summary>
    public bool IsReserved { get; set; }
}

/// <summary>s_battleground_type.</summary>
public sealed class BattlegroundType
{
    public int Id { get; init; }
    public string Name { get; set; } = "";
    public int RequiredPlayers { get; set; } = 1;
    public int MaxPlayers { get; set; } = BattlegroundDb.MaxBgMembers / 2;
    public int MinLevel { get; set; } = 1;
    public int MaxLevel { get; set; } = BattlegroundDb.MaxLevel;
    public List<BattlegroundMap> Maps { get; } = [];
    public int DeserterTime { get; set; } = 600;
    public int StartDelay { get; set; }
    public bool Solo { get; set; } = true;
    public bool Party { get; set; } = true;
    public bool Guild { get; set; } = true;
    public List<int> JobRestrictions { get; } = [];
}

public sealed class BattlegroundDb
{
    /// <summary>MAX_BG_MEMBERS (battleground.hpp:17).</summary>
    public const int MaxBgMembers = 30;
    /// <summary>MAX_LEVEL (map.hpp, Renewal).</summary>
    public const int MaxLevel = 275;
    /// <summary>EVENT_NAME_LENGTH (npc.hpp: NAME_LENGTH * 2 + 3).</summary>
    public const int EventNameLength = 24 * 2 + 3;

    private readonly SortedDictionary<int, BattlegroundType> _types = new();

    public static BattlegroundDb Empty { get; } = new();

    public IEnumerable<BattlegroundType> All => _types.Values;

    public BattlegroundType? Get(int id) => _types.GetValueOrDefault(id);

    /// <summary>bg_search_name: case-insensitive (stricmp).</summary>
    public BattlegroundType? ByName(string name) =>
        _types.Values.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <param name="jobs">JOB_* constants (without the prefix lookup: "JOB_" + name).</param>
    /// <param name="mapSize">xs / ys of a map on this server; null when the map is not here (the location is skipped).</param>
    public static BattlegroundDb Load(RathenaPaths paths, IReadOnlyDictionary<string, int> jobs, Func<string, (int Xs, int Ys)?> mapSize,
        Action<string>? warn = null)
    {
        var db = new BattlegroundDb();
        foreach (var n in Bodies(paths, "db/battleground_db.yml", "BATTLEGROUND_DB"))
            db.Parse(n, jobs, mapSize, warn);
        return db;
    }

    /// <summary>Tests: battlegrounds without the files.</summary>
    public static BattlegroundDb With(params BattlegroundType[] types)
    {
        var db = new BattlegroundDb();
        foreach (var t in types) db._types[t.Id] = t;
        return db;
    }

    private static string Cap(string s, int size) => s.Length > size - 1 ? s[..(size - 1)] : s; // resize(size): a C string keeps size - 1

    private void Parse(YamlMappingNode node, IReadOnlyDictionary<string, int> jobs, Func<string, (int Xs, int Ys)?> mapSize, Action<string>? warn)
    {
        if (Str(node, "Id") is not { } idText || !int.TryParse(idText, out var id) || id < 0) return;
        var exists = _types.TryGetValue(id, out var bg);
        if (!exists)
        {
            if (!Has(node, "Name") || !Has(node, "Locations")) return;
            bg = new BattlegroundType { Id = id };
        }
        if (Str(node, "Name") is { } name) bg!.Name = Cap(name, 24);
        if (Has(node, "MinPlayers"))
        {
            var min = Int(node, "MinPlayers");
            if (min < 1) { warn?.Invoke($"battleground_db: Minimum players {min} cannot be less than 1, capping to 1."); min = 1; }
            if (min * 2 > MaxBgMembers) { warn?.Invoke($"battleground_db: Minimum players {min} exceeds MAX_BG_MEMBERS, capping to {MaxBgMembers / 2}."); min = MaxBgMembers / 2; }
            bg!.RequiredPlayers = min;
        }
        if (Has(node, "MaxPlayers"))
        {
            var max = Int(node, "MaxPlayers");
            if (max < 1) { warn?.Invoke($"battleground_db: Maximum players {max} cannot be less than 1, capping to 1."); max = 1; }
            if (max * 2 > MaxBgMembers) { warn?.Invoke($"battleground_db: Maximum players {max} exceeds MAX_BG_MEMBERS, capping to {MaxBgMembers / 2}."); max = MaxBgMembers / 2; }
            bg!.MaxPlayers = max;
        }
        if (Has(node, "MinLevel"))
        {
            var min = Int(node, "MinLevel");
            if (min > MaxLevel) { warn?.Invoke($"battleground_db: Minimum level {min} exceeds MAX_LEVEL, capping to {MaxLevel}."); min = MaxLevel; }
            bg!.MinLevel = min;
        }
        if (Has(node, "MaxLevel"))
        {
            var max = Int(node, "MaxLevel");
            if (max > MaxLevel) { warn?.Invoke($"battleground_db: Maximum level {max} exceeds MAX_LEVEL, capping to {MaxLevel}."); max = MaxLevel; }
            bg!.MaxLevel = max;
        }
        if (Has(node, "Deserter")) bg!.DeserterTime = Int(node, "Deserter");
        if (Has(node, "StartDelay")) bg!.StartDelay = Int(node, "StartDelay");
        if (Map(node, "Join") is { } join)
        {
            if (Has(join, "Solo")) bg!.Solo = Bool(join, "Solo");
            if (Has(join, "Party")) bg!.Party = Bool(join, "Party");
            if (Has(join, "Guild")) bg!.Guild = Bool(join, "Guild");
        }
        if (Has(node, "JobRestrictions"))
        {
            foreach (var (jobName, active) in Flags(node, "JobRestrictions"))
            {
                if (!jobs.TryGetValue("JOB_" + jobName, out var job) && !jobs.TryGetValue(jobName, out job))
                {
                    warn?.Invoke($"battleground_db: Job {jobName} does not exist.");
                    continue;
                }
                if (active) bg!.JobRestrictions.Add(job);
                else bg!.JobRestrictions.Remove(job);
            }
        }
        if (node.Children.TryGetValue(new YamlScalarNode("Locations"), out var locs) && locs is YamlSequenceNode seq)
        {
            var count = 0;
            foreach (var location in seq.Children.OfType<YamlMappingNode>())
            {
                var mapName = "";
                if (Str(location, "Map") is { } m)
                {
                    if (mapSize(m) is null) return; // invalid or on another map-server: the entry stops here
                    mapName = m;
                }
                var start = "";
                if (Str(location, "StartEvent") is { } se)
                {
                    if (se.Length > EventNameLength) warn?.Invoke($"battleground_db: StartEvent \"{se}\" exceeds maximum of {EventNameLength - 1} characters, capping...");
                    start = Cap(se, EventNameLength);
                    if (!start.Contains("::On", StringComparison.Ordinal))
                    {
                        warn?.Invoke($"battleground_db: Battleground StartEvent label {start} should begin with '::On', skipping.");
                        return;
                    }
                }
                var team1 = BattlegroundTeamInfo.Empty;
                var team2 = BattlegroundTeamInfo.Empty;
                var id1 = 0;
                foreach (var teamName in new[] { "TeamA", "TeamB" })
                {
                    if (Map(location, teamName) is not { } team) continue;
                    var info = teamName == "TeamA" ? team1 : team2;
                    var size = mapSize(mapName);
                    if (Has(team, "RespawnX"))
                    {
                        var x = Int(team, "RespawnX");
                        if (x == 0) { warn?.Invoke("battleground_db: RespawnX has to be greater than zero."); return; }
                        if (size is { } s && x >= s.Xs) { warn?.Invoke($"battleground_db: RespawnX has to be smaller than {s.Xs}."); return; }
                        info = info with { WarpX = x };
                    }
                    if (Has(team, "RespawnY"))
                    {
                        var y = Int(team, "RespawnY");
                        if (y == 0) { warn?.Invoke("battleground_db: RespawnY has to be greater than zero."); return; }
                        if (size is { } s && y >= s.Ys) { warn?.Invoke($"battleground_db: RespawnY has to be smaller than {s.Ys}."); return; }
                        info = info with { WarpY = y };
                    }
                    foreach (var (key, kind) in new[] { ("DeathEvent", 0), ("QuitEvent", 1), ("ActiveEvent", 2) })
                    {
                        if (Str(team, key) is not { } ev) continue;
                        ev = Cap(ev, EventNameLength);
                        if (!ev.Contains("::On", StringComparison.Ordinal))
                        {
                            warn?.Invoke($"battleground_db: Battleground {key} label {ev} should begin with '::On', skipping.");
                            return;
                        }
                        info = kind switch { 0 => info with { DeathEvent = ev }, 1 => info with { QuitEvent = ev }, _ => info with { ActiveEvent = ev } };
                    }
                    if (Str(team, "Variable") is { } v) info = info with { BgIdVar = Cap(v, 24) };
                    if (teamName == "TeamA") team1 = info; else team2 = info;
                    id1 = count++; // map_entry.id = count++
                }
                bg!.Maps.Add(new BattlegroundMap { Id = id1, Map = mapName, Team1 = team1, Team2 = team2, StartEvent = start });
            }
        }
        if (!exists) _types[id] = bg!;
    }
}
