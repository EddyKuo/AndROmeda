// V1 static coverage (§9.4): expands the NPC file list as the map-server does (§6.2),
// parses every definition and reports files, definition counts, command use and, per
// §6.5, which NPCs would be disabled because they reach a command without an adapter.
// Written for ro_server; the loading itself is the port in Rathena/.
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting;

/// <summary>§6.5: strict fails on any NPC that uses a command without an adapter; dev disables those NPCs.</summary>
public enum ScriptMode { Strict, Dev }

public sealed record ScriptFileReport(string Path, bool Parsed, int Definitions, int ScriptErrors, bool Stopped, IReadOnlyList<string> Errors);

public sealed record ScriptCommandReport(string Name, int Uses, bool Adapted, IReadOnlyList<string> Locations, IReadOnlyDictionary<string, int> ArgForms);

public sealed record DisabledNpc(string Name, string ExName, string Kind, string File, int Line, IReadOnlyList<string> Reasons);

/// <summary>The numbers rAthena prints in "Done loading" (npc.cpp:3655).</summary>
public sealed record DoneLoadingCounts(int Npcs, int Warps, int Shops, int Scripts, int SpawnSets);

public sealed class ScriptCheckReport
{
    public required string Mode { get; init; }
    public required bool Passed { get; init; }
    public required int FileCount { get; init; }
    public required int FilesParsed { get; init; }
    public required double EnvironmentSeconds { get; init; }
    public required double ParseSeconds { get; init; }
    public required DoneLoadingCounts DoneLoading { get; init; }
    public required IReadOnlyDictionary<string, int> Definitions { get; init; }
    public required IReadOnlyDictionary<string, int> SkippedLines { get; init; }
    public required int ScriptErrors { get; init; }
    public required int CommandsUsed { get; init; }
    public required int CommandsUsedAdapted { get; init; }
    public required int CommandsUsedNotAdapted { get; init; }
    public required int CommandsRegistered { get; init; }
    public required int CommandsAdapted { get; init; }
    public required int NpcsChecked { get; init; }
    public required int NpcsDisabled { get; init; }
    public required IReadOnlyList<ScriptFileReport> Files { get; init; }
    public required IReadOnlyList<ScriptCommandReport> Commands { get; init; }
    public required IReadOnlyList<DisabledNpc> Disabled { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }

    public string ToJson() => JsonSerializer.Serialize(this, ScriptCheckJsonContext.Default.ScriptCheckReport);
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ScriptCheckReport))]
internal sealed partial class ScriptCheckJsonContext : JsonSerializerContext;

/// <summary>Everything loaded from the NPC files.</summary>
public sealed class NpcLoadResult
{
    public required ScriptEnvironment Environment { get; init; }
    public required MapCatalog Maps { get; init; }
    public required NpcFileList FileList { get; init; }
    public required NpcFileParser Parser { get; init; }
    public required double EnvironmentSeconds { get; init; }
    public required double ParseSeconds { get; init; }
}

public static class ScriptCheck
{
    private const int MaxLocations = 5;
    private const int MaxArgForms = 10;

    /// <summary>
    /// Loads like map-server: map_athena.conf (maps, npc: lines), importRoot/npc (in place of conf/import/map_conf.txt,
    /// whose npc: lines map_config_read adds before map_reloadnpc reads npc/re/scripts_main.conf: map.cpp:4172-4173,
    /// 5359-5365), then npc/re/scripts_main.conf.
    /// </summary>
    public static NpcLoadResult Load(string rathenaRoot, string? importRoot)
    {
        var sw = Stopwatch.StartNew();
        var env = ScriptEnvironment.Load(rathenaRoot, importRoot is not null && Directory.Exists(importRoot) ? importRoot : null);
        var envSeconds = sw.Elapsed.TotalSeconds;

        sw.Restart();
        var files = new NpcFileList(rathenaRoot);
        var maps = MapCatalog.Load(rathenaRoot, files);
        if (importRoot is not null) files.AddImport(importRoot);
        files.ReadConf("npc/re/scripts_main.conf");
        var parser = new NpcFileParser(env, maps);
        foreach (var f in files.Files) parser.ParseFile(f.FullPath, f.Path);
        return new NpcLoadResult
        {
            Environment = env, Maps = maps, FileList = files, Parser = parser,
            EnvironmentSeconds = envSeconds, ParseSeconds = sw.Elapsed.TotalSeconds,
        };
    }

    public static ScriptCheckReport Run(string rathenaRoot, string? importRoot, ScriptMode mode) =>
        Report(Load(rathenaRoot, importRoot), CommandRegistry.CreateDefault(), mode);

    public static ScriptCheckReport Report(NpcLoadResult load, CommandRegistry commands, ScriptMode mode)
    {
        var env = load.Environment;
        var defs = load.Parser.Definitions;

        // ---- definition counts
        var byType = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var d in defs)
        {
            var key = d.Kind == NpcKind.Duplicate ? $"duplicate({d.Effective.ToString().ToLowerInvariant()})" : d.Type;
            byType[key] = byType.GetValueOrDefault(key) + 1;
        }
        int Count(NpcKind k) => defs.Count(d => d.Counted && d.Effective == k && d.Kind != NpcKind.Monster);
        var warps = Count(NpcKind.Warp);
        var shops = Count(NpcKind.Shop);
        var scripts = Count(NpcKind.Script);
        var spawns = defs.Count(d => d.Counted && d.Kind == NpcKind.Monster);

        // ---- command use
        var uses = new Dictionary<string, CommandUse>(StringComparer.Ordinal);
        var perCode = new Dictionary<ScriptCode, CodeInfo>(ReferenceEqualityComparer.Instance);
        foreach (var d in defs)
        {
            if (d.Script is null || d.Kind == NpcKind.Duplicate || perCode.ContainsKey(d.Script)) continue;
            perCode[d.Script] = Scan(env, d.Script, uses);
        }

        // ---- NPCs that reach a command without an adapter (directly or through callfunc)
        var funcMemo = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        HashSet<string> Unadapted(CodeInfo info, HashSet<string> visiting)
        {
            var set = new HashSet<string>(info.Commands.Where(c => !commands.IsAdapted(c)), StringComparer.Ordinal);
            foreach (var f in info.Functions)
            {
                if (funcMemo.TryGetValue(f, out var known)) { set.UnionWith(known); continue; }
                if (!visiting.Add(f)) continue; // recursion
                if (env.UserFunctions.TryGetValue(f, out var code) && perCode.TryGetValue(code, out var fi))
                {
                    var sub = Unadapted(fi, visiting);
                    funcMemo[f] = sub;
                    set.UnionWith(sub);
                }
                visiting.Remove(f);
            }
            return set;
        }

        var disabled = new List<DisabledNpc>();
        var checkedNpcs = 0;
        foreach (var d in defs)
        {
            if (d.Effective != NpcKind.Script || d.Kind == NpcKind.Function) continue;
            checkedNpcs++;
            var reasons = new List<string>();
            var code = d.Script;
            if (d.Kind == NpcKind.Duplicate && d.Source!.ParseError is not null) reasons.Add($"source '{d.Source.ExName}' does not parse: {d.Source.ParseError}");
            else if (d.ParseError is not null) reasons.Add($"does not parse (line {d.ParseErrorLine}): {d.ParseError}");
            if (code is not null && perCode.TryGetValue(code, out var info))
            {
                var direct = info.Commands.Where(c => !commands.IsAdapted(c)).Order(StringComparer.Ordinal).ToList();
                if (direct.Count > 0) reasons.Add("not adapted: " + string.Join(", ", direct));
                foreach (var f in info.Functions.Order(StringComparer.Ordinal))
                {
                    if (!env.UserFunctions.TryGetValue(f, out var fc)) { reasons.Add($"callfunc \"{f}\": function not found"); continue; }
                    if (!perCode.TryGetValue(fc, out var fi)) continue;
                    var sub = Unadapted(fi, new HashSet<string>(StringComparer.Ordinal) { f });
                    if (sub.Count > 0) reasons.Add($"callfunc \"{f}\" reaches not adapted: " + string.Join(", ", sub.Order(StringComparer.Ordinal)));
                }
                if (info.DynamicCallfunc > 0) reasons.Add($"callfunc with a computed name ({info.DynamicCallfunc}x), not followed");
            }
            if (reasons.Count > 0)
                disabled.Add(new DisabledNpc(d.Name, d.ExName, d.Kind.ToString().ToLowerInvariant(), d.File, d.Line, reasons));
        }

        // ---- files
        var files = load.Parser.Files
            .Select(f => new ScriptFileReport(f.Path, f.ScriptErrors == 0 && !f.Stopped, f.Definitions, f.ScriptErrors, f.Stopped, f.Errors))
            .ToList();
        var parsedFiles = files.Count(f => f.Parsed);

        var cmdReports = uses.Values
            .OrderByDescending(u => u.Uses).ThenBy(u => u.Name, StringComparer.Ordinal)
            .Select(u => new ScriptCommandReport(u.Name, u.Uses, commands.IsAdapted(u.Name), u.Locations,
                u.ArgForms.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(MaxArgForms)
                    .ToDictionary(kv => kv.Key, kv => kv.Value)))
            .ToList();

        var registered = env.Buildins.Select(b => b.Name).Distinct(StringComparer.Ordinal).ToList();
        var warnings = new List<string>();
        warnings.AddRange(env.Warnings);
        warnings.AddRange(load.FileList.Messages);
        warnings.AddRange(load.Maps.Messages.Where(m => !m.StartsWith("map ", StringComparison.Ordinal)));
        var removedMaps = load.Maps.Messages.Count(m => m.StartsWith("map ", StringComparison.Ordinal));
        if (removedMaps > 0) warnings.Add($"{removedMaps} maps of maps_athena.conf not loaded (no index or not in a map cache)");

        var passed = parsedFiles == files.Count && (mode == ScriptMode.Dev || disabled.Count == 0);
        return new ScriptCheckReport
        {
            Mode = mode.ToString().ToLowerInvariant(),
            Passed = passed,
            FileCount = files.Count,
            FilesParsed = parsedFiles,
            EnvironmentSeconds = Math.Round(load.EnvironmentSeconds, 3),
            ParseSeconds = Math.Round(load.ParseSeconds, 3),
            DoneLoading = new DoneLoadingCounts(warps + shops + scripts, warps, shops, scripts, spawns),
            Definitions = byType,
            SkippedLines = new SortedDictionary<string, int>(load.Parser.Skipped, StringComparer.Ordinal),
            ScriptErrors = files.Sum(f => f.ScriptErrors),
            CommandsUsed = cmdReports.Count,
            CommandsUsedAdapted = cmdReports.Count(c => c.Adapted),
            CommandsUsedNotAdapted = cmdReports.Count(c => !c.Adapted),
            CommandsRegistered = registered.Count,
            CommandsAdapted = registered.Count(commands.IsAdapted),
            NpcsChecked = checkedNpcs,
            NpcsDisabled = disabled.Count,
            Files = files,
            Commands = cmdReports,
            Disabled = disabled,
            Warnings = warnings,
        };
    }

    private sealed class CommandUse(string name)
    {
        public string Name { get; } = name;
        public int Uses;
        public List<string> Locations { get; } = [];
        public Dictionary<string, int> ArgForms { get; } = new(StringComparer.Ordinal);
    }

    private sealed class CodeInfo
    {
        public HashSet<string> Commands { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Functions { get; } = new(StringComparer.Ordinal);
        public int DynamicCallfunc;
    }

    private sealed class Frame(string name, int pos)
    {
        public string Name { get; } = name;
        public int Pos { get; } = pos;
        public List<string> Items { get; } = [];
        public string? FirstString;
    }

    /// <summary>
    /// Walks the bytecode (get_com/get_num) and records each command call with its argument
    /// forms: i int, s string, v variable, c constant, p parameter, l label, a array element,
    /// f call, e expression.
    /// </summary>
    private static CodeInfo Scan(ScriptEnvironment env, ScriptCode code, Dictionary<string, CommandUse> uses)
    {
        var info = new CodeInfo();
        var buf = code.Code;
        var frames = new Stack<Frame>();
        var top = new List<string>(); // values outside any call
        List<string> Items() => frames.Count > 0 ? frames.Peek().Items : top;
        void Reduce(int n)
        {
            var items = Items();
            for (var k = 0; k < n && items.Count > 0; k++) items.RemoveAt(items.Count - 1);
            items.Add("e");
        }

        var i = 0;
        string? pendingFunc = null;
        var pendingPos = 0;
        while (i < buf.Length)
        {
            var opPos = i;
            var op = Disassembler.GetCom(buf, ref i);
            switch (op)
            {
                case COp.C_INT:
                    Disassembler.GetNum(buf, ref i);
                    Items().Add("i");
                    break;
                case COp.C_POS:
                case COp.C_USERFUNC_POS:
                    i += 3;
                    Items().Add("l");
                    break;
                case COp.C_NAME:
                    {
                        var id = Disassembler.GetValue(buf, i);
                        i += 3;
                        var e = id == 0xffffff ? null : env.Str[id];
                        if (e is { Type: COp.C_FUNC })
                        {
                            pendingFunc = env.Str.GetString(id);
                            pendingPos = opPos;
                        }
                        else Items().Add(e?.Type switch { COp.C_INT => "c", COp.C_PARAM => "p", _ => "v" });
                        break;
                    }
                case COp.C_ARG:
                    if (pendingFunc is not null)
                    {
                        frames.Push(new Frame(pendingFunc, pendingPos));
                        pendingFunc = null;
                    }
                    break;
                case COp.C_STR:
                    {
                        var end = Array.IndexOf(buf, (byte)0, i);
                        if (frames.Count > 0 && frames.Peek().Items.Count == 0) frames.Peek().FirstString = CType.Latin1(buf.AsSpan(i, end - i));
                        i = end + 1;
                        Items().Add("s");
                        break;
                    }
                case COp.C_FUNC:
                    {
                        if (frames.Count == 0) break;
                        var f = frames.Pop();
                        Record(f);
                        Items().Add(f.Name == "getelementofarray" ? "a" : "f");
                        break;
                    }
                case COp.C_NEG:
                case COp.C_NOT:
                case COp.C_LNOT:
                    Reduce(1);
                    break;
                case COp.C_OP3:
                    Reduce(3);
                    break;
                case COp.C_EOL:
                case COp.C_NOP:
                    top.Clear();
                    break;
                case COp.C_REF:
                    break;
                default:
                    Reduce(2); // binary operators
                    break;
            }
        }
        return info;

        void Record(Frame f)
        {
            info.Commands.Add(f.Name);
            if (f.Name == "callfunc")
            {
                if (f.Items.Count > 0 && f.Items[0] == "s" && f.FirstString is not null) info.Functions.Add(f.FirstString);
                else info.DynamicCallfunc++;
            }
            if (!uses.TryGetValue(f.Name, out var u)) uses[f.Name] = u = new CommandUse(f.Name);
            u.Uses++;
            if (u.Locations.Count < MaxLocations) u.Locations.Add($"{code.File}:{code.LineAt(f.Pos)}");
            var form = string.Join(",", f.Items);
            u.ArgForms[form] = u.ArgForms.GetValueOrDefault(form) + 1;
        }
    }
}
