// The game rules read time through the clock abstractions so tests can control it (05-rathena-diff §7.3, cov49):
//  - gettick() through IGameClock (GameWorld.Clock, MapActor.Clock, IScriptScheduler.NowMs),
//  - time(nullptr) and localtime through GameWorld.WallClock (Core/Time.cs WallClock.Of) and NpcRuntime.WallClock.
// A direct read of the system clock in src/ (DateTime.Now / UtcNow / Today, DateTimeOffset.Now / UtcNow,
// Environment.TickCount, Stopwatch, TimeProvider.System) must be one of the reviewed ones below: the defaults of those
// abstractions, logs and metrics, tool timeouts, and random seeds. A new one fails until it goes through a clock or is
// reviewed here. Comments and string literals are not read (CrossActorWaitRules.Strip).
using System.Text.RegularExpressions;

namespace RoServer.Architecture.Tests;

public sealed partial class WallClockRules
{
    private const string Default = "the default of a clock abstraction (production uses the system clock, tests pass another)";
    private const string Metrics = "a duration for a log or a metric, not game time";
    private const string ToolWait = "a time limit of an MCP tool waiting for packets or events, not game time";
    private const string Seed = "a random seed, not a time";

    /// <summary>File (relative to src/, '/' separated) -> how many direct reads it has and why each is not game time.</summary>
    private static readonly Dictionary<string, (int Count, string Why)> Reviewed = new(StringComparer.Ordinal)
    {
        ["RoServer.Bootstrap/GameServer.cs"] = (1, Metrics + ": the NPC load time printed at start"),
        ["RoServer.Core/Api/GameApiFacade.cs"] = (1, Seed),
        ["RoServer.Core/Items/GuildStorage.cs"] = (1, "MemoryGuildStorageStore stands in for the database: the log time is the store's, as now() of guild_storage_log in PostgreSQL"),
        ["RoServer.Core/Quests/QuestDb.cs"] = (1, Default + ": quest_db.yml is read before a world exists"),
        ["RoServer.Core/Time.cs"] = (3, "SystemClock (Stopwatch, 2) and WallClock.Of's fallback outside a world (1): the abstractions themselves"),
        ["RoServer.Core/Units/PetPort.cs"] = (1, Seed),
        ["RoServer.Core/World/GameWorld.cs"] = (2, Default + " (WallClock) and " + Seed + " (a random warp cell)"),
        ["RoServer.Core/World/MapActor.cs"] = (2, Metrics + ": the map loop statistics"),
        ["RoServer.Core/World/MapInstance.cs"] = (1, Seed),
        ["RoServer.Core/World/MapLoopStats.cs"] = (3, Metrics + ": the map loop statistics"),
        ["RoServer.Host/Program.cs"] = (1, Metrics + ": the start-up time printed"),
        ["RoServer.Modules.Gm/GmCommands.Jail.cs"] = (1, Default + ": GmModule passes World.WallClock"),
        ["RoServer.Modules.Mcp/LogRing.cs"] = (1, "the MCP log ring: a log timestamp"),
        ["RoServer.Modules.Mcp/McpEventLog.cs"] = (2, ToolWait),
        ["RoServer.Modules.Mcp/McpTools.cs"] = (4, Metrics + " (the forced GC of map_stats, 1) and " + ToolWait + " (3)"),
        ["RoServer.Modules.Network/AuthRegistry.cs"] = (1, Default + ": ServerNetwork passes World.WallClock"),
        ["RoServer.Modules.Network/MapServer.cs"] = (1, Metrics + ": the steps of a slow CZ_ENTER2 (G6)"),
        ["RoServer.Modules.Network/PacketConnection.cs"] = (1, Default + ": PacketListener passes World.WallClock"),
        ["RoServer.Modules.Network/SlowHandler.cs"] = (2, Metrics + ": the seconds in the log line about a handler that does not come back"),
        ["RoServer.Protocol/PacketTrace.cs"] = (3, "the MCP packet trace: a log timestamp (1) and " + ToolWait + " (2)"),
        ["RoServer.Scripting/ContentHost/PluginHost.cs"] = (1, "the time limit of stopping a content module's handlers, not game time"),
        ["RoServer.Scripting/Runtime/NpcRuntime.cs"] = (1, Default + ": NpcSetup passes World.WallClock"),
        ["RoServer.Scripting/ScriptCheck.cs"] = (1, Metrics + ": --script-check's run time"),
        ["RoServer.Scripting/ScriptHost.cs"] = (3, "SystemScriptClock: the clocks of a script host without a server (--script-check, tests)"),
    };

    [GeneratedRegex(@"\bDateTime(?:Offset)?\s*\.\s*(?:Now|UtcNow|Today)\b|\bEnvironment\s*\.\s*TickCount(?:64)?\b|\bStopwatch\b|\bTimeProvider\s*\.\s*System\b")]
    internal static partial Regex DirectRead();

    private static string Src() => Path.Combine(ReferenceRules.ServerRoot(), "src");

    /// <summary>File -> the lines of its direct reads of the system clock.</summary>
    internal static SortedDictionary<string, List<int>> DirectReads()
    {
        var found = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(Src(), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Src(), path).Replace('\\', '/');
            if (rel.Contains("/obj/", StringComparison.Ordinal) || rel.Contains("/bin/", StringComparison.Ordinal)) continue;
            var code = CrossActorWaitRules.Strip(File.ReadAllText(path));
            var lines = DirectRead().Matches(code).Select(m => code.AsSpan(0, m.Index).Count('\n') + 1).ToList();
            if (lines.Count > 0) found[rel] = lines;
        }
        return found;
    }

    [Fact]
    public void GameRulesReadTimeThroughTheClocks()
    {
        var bad = DirectReads()
            .Where(f => !Reviewed.TryGetValue(f.Key, out var r) || f.Value.Count > r.Count)
            .Select(f => $"{f.Key}: {f.Value.Count} read(s) at line {string.Join(", ", f.Value)}, reviewed {(Reviewed.TryGetValue(f.Key, out var r) ? r.Count : 0)}")
            .ToList();
        Assert.True(bad.Count == 0,
            "game rules read time through GameWorld.Clock / WallClock (Core/Time.cs) or the script host's Clock; a log, metric or " +
            "tool timeout may read the system clock if added to WallClockRules.Reviewed with the reason:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void TheReviewedListHasNoStaleEntries()
    {
        var found = DirectReads();
        var stale = Reviewed.Where(r => !found.TryGetValue(r.Key, out var l) || l.Count < r.Value.Count)
            .Select(r => $"{r.Key}: reviewed {r.Value.Count}, found {(found.TryGetValue(r.Key, out var l) ? l.Count : 0)}").ToList();
        Assert.True(stale.Count == 0, "fewer direct reads than reviewed, lower the count in WallClockRules.Reviewed:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void TheRuleFindsEveryFormOfADirectRead()
    {
        const string sample = """
            var a = DateTime.Now; var b = DateTime.UtcNow; var c = DateTimeOffset.UtcNow; var d = DateTime.Today;
            var e = Environment.TickCount64; var f = System.Diagnostics.Stopwatch.GetTimestamp(); var g = TimeProvider.System;
            // DateTime.Now in a comment
            var h = "DateTime.Now in a string"; var i = world.WallClock.UnixSeconds(); var j = DateTime.UnixEpoch;
            """;
        Assert.Equal(7, DirectRead().Matches(CrossActorWaitRules.Strip(sample)).Count);
    }
}
