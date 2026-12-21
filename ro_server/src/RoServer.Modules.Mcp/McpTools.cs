// The server MCP tools (PRD §11.1, M1-8, M2-7) without the transport, so tests
// can call them directly. Query, event and control tools go through the Game API
// as Caller.McpTool(level), so the permission table (Permissions.cs) decides what
// each level may do; only db_* work below the API, and only for admin on a test
// database (ServerConfig.McpDbTools).
//
// Tool names follow PRD §11.1. packet_stream, trace_mark and trace_export read the packet trace of every
// connection (PacketTrace.cs), log_tail the console lines (LogRing.cs); like db_* they work below the API.
// inject_packet (admin) hands a checked client packet to the map server (IPacketInjector). clock only moves the NPC wall clock (no pause, fast-forward of the game clock or
// random seed). fault_inject knows db_fail (economy transactions fail before COMMIT) and db_kill (the process is killed
// before COMMIT). player_set is split into
// heal and set_level, player_items into give_item.
using System.Text.Json;
using System.Text.Json.Serialization;
using RoServer.Bootstrap;
using RoServer.Core.Primitives;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Modules.Mcp;

/// <summary>Every tool answers with the API result code, a value and, for GM commands, the reply text.</summary>
public sealed record ToolResult(ResultCode Code, object? Value = null, string? Message = null)
{
    public static ToolResult Of<T>(ApiResult<T> r) => new(r.Code, r.Ok ? r.Value : null);
    public static ToolResult Of(ApiResult r) => new(r.Code);
}

/// <param name="mapLoop">Map loop timings (RoServer.Core.World.MapLoopStats); the argument resets the window.</param>
/// <param name="db">Database snapshots of the test database (Persistence/DbSnapshots.cs); null turns db_* off.</param>
/// <param name="faults">Fault injection for the test database (PlayerStore.Faults); null turns fault_inject off.</param>
/// <param name="wallClock">Sets how far the NPC wall clock (OnClock/OnHour/OnDay events, gettime) runs ahead of the
/// real local time and returns the clock's new reading; null turns clock off.</param>
/// <param name="packets">The packet trace of the listeners (GameServer.Packets); null turns packet_stream and trace_* off.</param>
/// <param name="logs">The console lines (LogRing.Install); null turns log_tail off.</param>
/// <param name="inject">The map server (MapServer.Inject.cs); null turns inject_packet off.</param>
/// <param name="traceDir">The only folder trace_export writes to (ServerConfig.McpTraceDir); null turns writing off.</param>
/// <param name="plugins">The L2 plugin folders (Game API 0.55, ContentSetup); null turns plugin_* off.</param>
public sealed class McpTools(IGameApi api, IGmCommandRunner gm, McpEventLog events, IDbTestTools? db = null, Func<bool, object>? mapLoop = null,
    IDbFaults? faults = null, Func<TimeSpan, DateTime>? wallClock = null, PacketTrace? packets = null, LogRing? logs = null,
    IPacketInjector? inject = null, RoServer.Scripting.Runtime.ScriptVarSnapshots? scriptVars = null,
    string? traceDir = null, IPluginAdmin? plugins = null)
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new ClientTextJson() },
    };

    /// <summary>Strings in tool answers: the client's UTF-8 bytes (names, chat) as readable text (ClientText, R6-5).</summary>
    private sealed class ClientTextJson : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetString();

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(ClientText.ToText(value));
    }

    public static string ToJson(ToolResult r) => JsonSerializer.Serialize(r, Json);

    private static CallContext Ctx(McpLevel level, int subject = 0) => new(Caller.McpTool(level), subject);

    /// <summary>
    /// A character by id or name, online. The name is typed as text ("測試") and stored as the client's bytes
    /// (ClientText, R6-5); the stored form is tried as given too.
    /// </summary>
    private ApiResult<PlayerInfo> Find(McpLevel level, string player)
    {
        if (int.TryParse(player, out var id)) return api.Player.Get(Ctx(level), id);
        var stored = ClientText.FromText(player);
        var found = api.Player.GetByName(Ctx(level), stored);
        return found.Code == ResultCode.NotFound && stored != player ? api.Player.GetByName(Ctx(level), player) : found;
    }

    // ---- query (observe) ----

    public ToolResult ServerInfo(McpLevel level) => ToolResult.Of(api.World.Info(Ctx(level)));

    public ToolResult ListSessions(McpLevel level) => ToolResult.Of(api.Admin.Who(Ctx(level)));

    /// <summary>Per map: pumps, p50/p95/p99/max loop time in ms since the last reset (PRD §8; read by ro_bot).</summary>
    public ToolResult MapLoop(McpLevel level, bool reset)
    {
        // reading is open to every level; starting a new window changes what every other reader sees (Wave 0 P0-9 ③)
        if (reset && level < McpLevel.Control) return new(ResultCode.NotPermitted);
        return mapLoop is null ? new(ResultCode.Unavailable) : new(ResultCode.Ok, mapLoop(reset));
    }

    /// <summary>
    /// GC heap of the server process (read by tools/gate/g6_load.py). With collect (admin) a blocking, compacting full
    /// collection runs first, so the size is what is still referenced: the working set alone cannot tell a leak from
    /// dead objects the GC has not collected yet (G6 with 500 bots, 2026-12-12: gen2 grew 300 MB with no gen2 GC).
    /// </summary>
    public ToolResult GcHeap(McpLevel level, bool collect)
    {
        if (collect && level < McpLevel.Admin) return new(ResultCode.NotPermitted);
        const double Mb = 1024 * 1024;
        var took = 0.0;
        double? live = null;
        if (collect)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            took = clock.Elapsed.TotalMilliseconds;
            // The full blocking GC just run, not GetGCMemoryInfo() of any kind: with players online a gen0 or a
            // background GC follows within a fraction of a second (its HeapSizeBytes counted 120 MB more than
            // dumpheap -live, and GC.GetTotalMemory 70 MB less). Heap minus fragmentation = what survived.
            var full = GC.GetGCMemoryInfo(GCKind.FullBlocking);
            live = Math.Round((full.HeapSizeBytes - full.FragmentedBytes) / Mb, 1);
        }
        var info = GC.GetGCMemoryInfo();
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        return new(ResultCode.Ok, new
        {
            collected = collect,
            collectMs = Math.Round(took, 1),
            liveMb = live,
            heapMb = Math.Round(info.HeapSizeBytes / Mb, 1),
            fragmentedMb = Math.Round(info.FragmentedBytes / Mb, 1),
            committedMb = Math.Round(info.TotalCommittedBytes / Mb, 1),
            totalMemoryMb = Math.Round(GC.GetTotalMemory(false) / Mb, 1),
            workingSetMb = Math.Round(self.WorkingSet64 / Mb, 1),
            gen2Collections = GC.CollectionCount(2),
        });
    }

    public ToolResult GetPlayer(McpLevel level, string player)
    {
        var p = Find(level, player);
        return p.Ok ? ToolResult.Of(api.Player.GetDetail(Ctx(level), p.Value!.CharId)) : new(p.Code);
    }

    public ToolResult GetMap(McpLevel level, string map) => ToolResult.Of(api.World.GetMap(Ctx(level), map));

    /// <summary>
    /// get_actor: one unit by its game id. A player (account id) answers like get_player; monsters and NPCs answer with
    /// their getunitdata fields (UMOB_* / UNPC_* index and value), read on the unit's map queue.
    /// </summary>
    public async Task<ToolResult> GetActorAsync(McpLevel level, int unitId)
    {
        var who = api.Admin.Who(Ctx(level));
        if (!who.Ok) return new(who.Code);
        if (who.Value!.FirstOrDefault(p => p.AccountId == unitId) is { } pc)
            return new(ResultCode.Ok, new { kind = nameof(UnitKind.Player), player = api.Player.GetDetail(Ctx(level), pc.CharId).Value });
        var r = await api.Unit.GetDataAsync(Ctx(level), unitId);
        if (!r.Ok) return new(r.Code);
        return new(ResultCode.Ok, new { kind = r.Value!.Kind.ToString(), fields = r.Value.Fields });
    }

    public ToolResult GetMonsters(McpLevel level, string map) => ToolResult.Of(api.Monster.List(Ctx(level), map));

    // ---- events (observe) ----

    public async Task<ToolResult> WaitEventAsync(McpLevel level, long afterSeq, string[]? types, string? player, int timeoutMs, CancellationToken ct = default)
    {
        int? charId = null;
        if (!string.IsNullOrEmpty(player))
        {
            // offline players can still be waited for by id (e.g. a login)
            if (int.TryParse(player, out var id)) charId = id;
            else if (Find(level, player) is { Ok: true } p) charId = p.Value!.CharId;
            else return new(ResultCode.NotFound);
        }
        if (types is not null && types.Except(McpEventLog.KnownTypes).Any()) return new(ResultCode.InvalidArgument, null, "known types: " + string.Join(", ", McpEventLog.KnownTypes));
        var w = await events.WaitAsync(afterSeq, types, charId, TimeSpan.FromMilliseconds(Math.Clamp(timeoutMs, 0, 60_000)), ct);
        return new(ResultCode.Ok, new
        {
            status = w.Status,
            seq = w.LastSeq,
            type = w.Event is null ? null : McpEventLog.NameOf(w.Event),
            @event = w.Event,
        });
    }

    /// <summary>The newest event number, to wait for what happens after now.</summary>
    public ToolResult EventCursor(McpLevel _) => new(ResultCode.Ok, events.LastSeq);

    // ---- control ----

    public async Task<ToolResult> GmCommandAsync(McpLevel level, string? player, string command)
    {
        var subject = 0;
        if (!string.IsNullOrEmpty(player))
        {
            var p = Find(level, player);
            if (!p.Ok) return new(p.Code);
            subject = p.Value!.CharId;
        }
        var r = await gm.RunAsync(Caller.McpTool(level), subject, command.StartsWith('@') || command.StartsWith('#') ? command : "@" + command);
        return new(r.Ok ? ResultCode.Ok : ResultCode.Unavailable, null, r.Message);
    }

    // ---- plugins (Game API 0.55) ----

    /// <summary>plugin_list: the plugin folder and the loaded plugins; Unavailable when the server loads no plugin folder.</summary>
    public ToolResult PluginList(McpLevel level) =>
        plugins is not { Directory: { } dir } p ? new(ResultCode.Unavailable) : new(ResultCode.Ok, new { directory = dir, loaded = p.Loaded });

    /// <summary>plugin_load / plugin_reload (admin): loads or reloads a folder of the plugin directory; the errors when refused.</summary>
    public async Task<ToolResult> PluginLoadAsync(McpLevel level, string folder)
    {
        if (level < McpLevel.Admin) return new(ResultCode.NotPermitted);
        if (plugins is not { Directory: not null } p) return new(ResultCode.Unavailable);
        if (!PluginFolder(folder)) return new(ResultCode.InvalidArgument);
        var errors = await p.LoadAsync(folder);
        return errors is null ? new(ResultCode.Ok, new { loaded = p.Loaded.ContainsKey(folder) }) : new(ResultCode.Unavailable, errors, string.Join('\n', errors));
    }

    /// <summary>plugin_unload (admin): NotFound when the folder is not loaded.</summary>
    public async Task<ToolResult> PluginUnloadAsync(McpLevel level, string folder)
    {
        if (level < McpLevel.Admin) return new(ResultCode.NotPermitted);
        if (plugins is not { Directory: not null } p) return new(ResultCode.Unavailable);
        if (!PluginFolder(folder)) return new(ResultCode.InvalidArgument);
        return new(await p.UnloadAsync(folder) ? ResultCode.Ok : ResultCode.NotFound);
    }

    /// <summary>A folder name of the plugin directory, not a path.</summary>
    private static bool PluginFolder(string folder) =>
        folder.Length > 0 && folder.IndexOfAny(['/', '\\', ':']) < 0 && folder is not ("." or "..");

    public async Task<ToolResult> WarpAsync(McpLevel level, string player, string map, int x, int y)
    {
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        return ToolResult.Of(await api.Movement.Warp(Ctx(level, p.Value!.CharId), new MapPosition(map, x, y)));
    }

    public ToolResult GiveItem(McpLevel level, string player, string item, int amount)
    {
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        var ctx = Ctx(level, p.Value!.CharId);
        var id = api.Inventory.FindItem(ctx, item);
        return id.Ok ? ToolResult.Of(api.Inventory.Give(ctx, new ItemAmount(id.Value, amount))) : new(id.Code);
    }

    public ToolResult SpawnMonster(McpLevel level, string map, string monster, int x, int y, int amount, string? name, string? player)
    {
        var subject = 0;
        if (!string.IsNullOrEmpty(player))
        {
            var p = Find(level, player);
            if (!p.Ok) return new(p.Code);
            subject = p.Value!.CharId;
        }
        return ToolResult.Of(api.Monster.Spawn(Ctx(level, subject), new MonsterSpawn(map, x, y, monster, amount, name)));
    }

    public ToolResult ClearMonsters(McpLevel level, string map, bool drops) => ToolResult.Of(api.Monster.KillAll(Ctx(level), map, drops));

    public ToolResult Heal(McpLevel level, string player, int hp, int sp)
    {
        var p = Find(level, player);
        return p.Ok ? ToolResult.Of(api.Player.Heal(Ctx(level, p.Value!.CharId), hp, sp)) : new(p.Code);
    }

    public ToolResult SetLevel(McpLevel level, string player, int? baseLevel, int? jobLevel)
    {
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        if (baseLevel is null && jobLevel is null) return new(ResultCode.InvalidArgument);
        var ctx = Ctx(level, p.Value!.CharId);
        if (baseLevel is { } b && b != p.Value.BaseLevel && api.Player.SetBaseLevel(ctx, b) is { Ok: false } rb) return new(rb.Code);
        if (jobLevel is { } j && j != p.Value.JobLevel && api.Player.SetJobLevel(ctx, j) is { Ok: false } rj) return new(rj.Code);
        return ToolResult.Of(api.Player.Get(ctx, p.Value.CharId));
    }

    /// <summary>player_skills: the player's skill tree; with skill set, sets that skill's learned level first (0 forgets it).</summary>
    public ToolResult PlayerSkills(McpLevel level, string player, string? skill, int skillLevel)
    {
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        var ctx = Ctx(level, p.Value!.CharId);
        if (!string.IsNullOrEmpty(skill))
        {
            var tree = api.Skill.GetSkills(ctx);
            if (!tree.Ok) return new(tree.Code);
            int id;
            if (!int.TryParse(skill, out id))
            {
                var e = tree.Value!.FirstOrDefault(x => x.Name.Equals(skill, StringComparison.OrdinalIgnoreCase));
                if (e is null) return new(ResultCode.NotFound, null, "not in the player's skill tree; pass the skill id");
                id = e.SkillId;
            }
            if (api.Skill.SetSkill(ctx, id, skillLevel) is { Ok: false } set) return new(set.Code);
        }
        return ToolResult.Of(api.Skill.GetSkills(ctx));
    }

    public ToolResult Kick(McpLevel level, string player)
    {
        var p = Find(level, player);
        return p.Ok ? ToolResult.Of(api.Admin.Kick(Ctx(level), p.Value!.CharId)) : new(p.Code);
    }

    // ---- packets and log (observe; below the API) ----

    private int AccountOf(McpLevel level, string? player, out ResultCode code)
    {
        code = ResultCode.Ok;
        if (string.IsNullOrEmpty(player)) return 0;
        var p = Find(level, player);
        if (!p.Ok) { code = p.Code; return 0; }
        return p.Value!.AccountId;
    }

    private static HashSet<int>? Ids(string[]? ids)
    {
        if (ids is null || ids.Length == 0) return null;
        var set = new HashSet<int>();
        foreach (var s in ids)
        {
            var t = s.Trim();
            var hex = t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? t[2..] : t;
            if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var v)) set.Add(v);
        }
        return set;
    }

    /// <summary>
    /// packet_stream: packets after afterSeq (0: from the oldest kept), oldest first, at most limit (1..500); waits up to
    /// waitMs for the first one. player keeps that account's connections, ids the packet ids (hex), dir c2s or s2c.
    /// The first call turns the trace on (stop = true turns it off); evicted says packets after afterSeq were dropped.
    /// </summary>
    public async Task<ToolResult> PacketStreamAsync(McpLevel level, long afterSeq, string? player, string[]? ids, string? dir, int limit,
        int waitMs, bool stop, CancellationToken ct = default)
    {
        if (packets is null) return new(ResultCode.Unavailable, null, "no packet trace");
        // turning the trace on or off is a write (Wave 0 P0-9 ③); observe may read a trace that is already on
        if ((stop || !packets.Enabled) && level < McpLevel.Control) return new(ResultCode.NotPermitted);
        if (stop)
        {
            packets.Enabled = false;
            return new(ResultCode.Ok, new { enabled = false, seq = packets.LastSeq });
        }
        var aid = AccountOf(level, player, out var code);
        if (code != ResultCode.Ok) return new(code);
        var idSet = Ids(ids);
        packets.Enabled = true;
        bool Keep(PacketTrace.Entry e) => (aid == 0 || e.Aid == aid) && (idSet is null || idSet.Contains(e.Id)) && (dir is null || e.Dir == dir);
        var until = DateTime.UtcNow + TimeSpan.FromMilliseconds(Math.Clamp(waitMs, 0, 10_000));
        var after = afterSeq;
        while (true)
        {
            var (list, last, evicted) = packets.Read(after, Math.Clamp(limit, 1, 500), Keep);
            if (list.Count > 0 || DateTime.UtcNow >= until || ct.IsCancellationRequested)
                return new(ResultCode.Ok, new
                {
                    enabled = true, seq = list.Count > 0 ? list[^1].Seq : last, evicted,
                    packets = list.Select(e => PacketTrace.Line(e)).ToList(),
                });
            after = Math.Max(after, last); // nothing matched up to last: wait for newer ones
            await packets.WaitAsync(after, until - DateTime.UtcNow, ct);
        }
    }

    /// <summary>trace_mark: a labelled point in the packet trace (turns it on); returns its number for trace_export.</summary>
    public ToolResult TraceMark(McpLevel level, string label)
    {
        if (packets is null) return new(ResultCode.Unavailable, null, "no packet trace");
        if (level < McpLevel.Control) return new(ResultCode.NotPermitted); // adds to the trace and turns it on
        return new(ResultCode.Ok, packets.Mark(label));
    }

    /// <summary>
    /// trace_export: the trace between two entry numbers (fromSeq exclusive, toSeq inclusive; 0 = newest) as the proxy's
    /// JSON lines (tools/RoServer.Proxy), optionally only one player's connections; written to path when given (admin:
    /// a file on the server machine), else returned (at most 2000 lines).
    /// </summary>
    public async Task<ToolResult> TraceExportAsync(McpLevel level, long fromSeq, long toSeq, string? player, string? path)
    {
        if (packets is null) return new(ResultCode.Unavailable, null, "no packet trace");
        if (path is not null && level < McpLevel.Admin) return new(ResultCode.NotPermitted);
        string? file = null;
        if (path is not null && (file = TraceFile(path)) is null) return new(ResultCode.InvalidArgument, null, "path is outside the trace folder");
        var aid = AccountOf(level, player, out var code);
        if (code != ResultCode.Ok) return new(code);
        var to = toSeq > 0 ? toSeq : packets.LastSeq;
        var (list, _, evicted) = packets.Read(fromSeq, path is null ? 2000 : int.MaxValue, e => aid == 0 || e.Aid == aid);
        var lines = list.Where(e => e.Seq <= to).Select(e => PacketTrace.Line(e).ToJsonString()).ToList();
        if (path is null) return new(ResultCode.Ok, new { evicted, lines });
        Directory.CreateDirectory(Path.GetDirectoryName(file!)!);
        await File.WriteAllLinesAsync(file!, lines);
        return new(ResultCode.Ok, new { evicted, path = file, count = lines.Count });
    }

    /// <summary>The full path of a trace_export file: inside traceDir (relative paths are taken from it), else null.</summary>
    private string? TraceFile(string path)
    {
        if (traceDir is null || path.Length == 0) return null;
        var root = Path.GetFullPath(traceDir);
        var full = Path.GetFullPath(Path.Combine(root, path));
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return full.StartsWith(prefix, cmp) && full.Length > prefix.Length ? full : null;
    }

    /// <summary>log_tail: the newest console lines after afterSeq (stream out or err, contains a text), at most limit.</summary>
    public ToolResult LogTail(McpLevel level, long afterSeq, int limit, string? stream, string? contains)
    {
        _ = level;
        if (logs is null) return new(ResultCode.Unavailable, null, "no log capture");
        var (lines, last, evicted) = logs.Read(afterSeq, Math.Clamp(limit, 1, 1000), stream, contains);
        return new(ResultCode.Ok, new { seq = last, evicted, lines });
    }

    /// <summary>
    /// inject_packet (admin): a client packet in hex, handled on the player's map connection as if the client had sent
    /// it. InvalidArgument when it is not a map server client packet of packets.yaml with the right length.
    /// </summary>
    public async Task<ToolResult> InjectPacketAsync(McpLevel level, string player, string hex)
    {
        if (level < McpLevel.Admin) return new(ResultCode.NotPermitted);
        if (inject is null) return new(ResultCode.Unavailable, null, "no map server");
        byte[] bytes;
        try { bytes = Convert.FromHexString(hex.Replace(" ", "").Replace("0x", "", StringComparison.OrdinalIgnoreCase)); }
        catch (FormatException) { return new(ResultCode.InvalidArgument, null, "hex: pairs of hex digits"); }
        if (inject.Check(bytes) is { } bad) return new(ResultCode.InvalidArgument, null, bad);
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        var error = await inject.InjectAsync(p.Value!.AccountId, bytes);
        return error is null ? new(ResultCode.Ok, bytes.Length) : new(ResultCode.NotFound, null, error);
    }

    // ---- database (admin; db_diff observe) ----

    private ToolResult? DbDenied(McpLevel level, McpLevel need)
    {
        if (db is null) return new(ResultCode.NotPermitted, null, "db tools are off (ServerConfig.McpDbTools)");
        return level < need ? new(ResultCode.NotPermitted) : null;
    }

    public async Task<ToolResult> DbSnapshotAsync(McpLevel level, string name)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        try { db!.SnapshotName(name); } catch (ArgumentException e) { return new(ResultCode.InvalidArgument, null, e.Message); }
        await db!.SnapshotAsync(name);
        return new(ResultCode.Ok, name);
    }

    public async Task<ToolResult> DbRestoreAsync(McpLevel level, string name)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        try { db!.SnapshotName(name); } catch (ArgumentException e) { return new(ResultCode.InvalidArgument, null, e.Message); }
        if (!await db!.ExistsAsync(name)) return new(ResultCode.NotFound);
        // the live state would be written back over the restored rows by the next save
        if (api.Player.Online(Ctx(level)).Value is { Count: > 0 } online) return new(ResultCode.Unavailable, online, "players are online");
        await db.RestoreAsync(name);
        return new(ResultCode.Ok, name);
    }

    /// <summary>
    /// vars_snapshot / vars_restore (test tooling, not in rAthena): the NPC variables (.name) and $@ variables, which
    /// db_restore does not touch, copied and put back (ScriptVarSnapshots; the NPC coverage crawler, Crawl.cs).
    /// </summary>
    public ToolResult VarsSnapshot(McpLevel level, string name)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        if (scriptVars is null) return new(ResultCode.Unavailable, null, "no NPC scripts loaded");
        return new(ResultCode.Ok, scriptVars.Take(name));
    }

    public ToolResult VarsRestore(McpLevel level, string name)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        if (scriptVars is null) return new(ResultCode.Unavailable, null, "no NPC scripts loaded");
        return scriptVars.Restore(name) ? new(ResultCode.Ok, name) : new(ResultCode.NotFound);
    }

    public async Task<ToolResult> DbDiffAsync(McpLevel level, string name)
    {
        if (DbDenied(level, McpLevel.Observe) is { } denied) return denied;
        try { db!.SnapshotName(name); } catch (ArgumentException e) { return new(ResultCode.InvalidArgument, null, e.Message); }
        if (!await db!.ExistsAsync(name)) return new(ResultCode.NotFound);
        return new(ResultCode.Ok, await db.DiffAsync(name));
    }

    /// <summary>
    /// fault_inject: "db_fail" makes the next count economy writes (trade, storage, NPC shop, vending, mail) fail; -1 until
    /// cleared. "db_kill" kills the server process at the count-th economy write from now, after its rows are written and
    /// before COMMIT (PRD §10 layer 7, M4-2; tools/gate/crash_test.py).
    /// </summary>
    public ToolResult FaultInject(McpLevel level, string fault, int count)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        if (faults is null) return new(ResultCode.NotPermitted, null, "fault injection is off");
        switch (fault)
        {
            case "db_fail":
                if (count == 0 || count < -1) return new(ResultCode.InvalidArgument, null, "count: 1 or more, or -1 until fault_clear");
                faults.Arm(count);
                return new(ResultCode.Ok, fault);
            case "db_kill":
                if (count < 1) return new(ResultCode.InvalidArgument, null, "count: which economy write from now kills the process (1 or more)");
                faults.ArmKill(count);
                return new(ResultCode.Ok, fault);
            default:
                return new(ResultCode.InvalidArgument, null, "known faults: db_fail, db_kill");
        }
    }

    /// <summary>
    /// clock (PRD §11.1, part): the NPC wall clock runs offsetMinutes ahead of the real local time, so OnClockHHMM
    /// events (castle treasure at 00:01, daily resets) can be reached without waiting. Admin on a test database only.
    /// </summary>
    public ToolResult Clock(McpLevel level, int offsetMinutes)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        if (wallClock is null) return new(ResultCode.NotPermitted, null, "no NPC runtime");
        if (Math.Abs(offsetMinutes) > 7 * 24 * 60) return new(ResultCode.InvalidArgument, null, "offset: at most 7 days");
        return new(ResultCode.Ok, wallClock(TimeSpan.FromMinutes(offsetMinutes)).ToString("yyyy-MM-dd HH:mm:ss"));
    }

    /// <summary>
    /// rand_next (test tooling, not in rAthena; admin with the db tools on): numbers the next rand calls of the
    /// player's scripts return, in order (RoServer.Scripting.Rathena.ScriptRand.Queue), so a walkthrough can play a
    /// game of chance to a known end. Only on a server started with RO_SCRIPT_RAND (a coverage run); an empty list
    /// drops what is still queued. restart also starts every call site's cycle again (ScriptRand.Restart).
    /// Value = how many numbers are queued for the player.
    /// </summary>
    public ToolResult RandNext(McpLevel level, string player, IReadOnlyList<long> values, bool restart = false)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        if (!RoServer.Scripting.Rathena.ScriptRand.On) return new(ResultCode.NotPermitted, null, "RO_SCRIPT_RAND is not set");
        if (values.Count > 1000) return new(ResultCode.InvalidArgument, null, "values: at most 1000");
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        if (restart) RoServer.Scripting.Rathena.ScriptRand.Restart();
        return new(ResultCode.Ok, RoServer.Scripting.Rathena.ScriptRand.Queue(p.Value!.CharId, values));
    }

    /// <summary>
    /// item_option (test tooling, not in rAthena; admin with the db tools on, like quest_progress): puts a random option
    /// into slot <paramref name="index"/> (0..4) of the item the player wears at <paramref name="slot"/> (EQI_*), through
    /// the Game API's ItemUi.SetEquipOption (setrandomoption, script.cpp:24916). rAthena has no GM command for it; the
    /// NPC coverage walks (tools/RoServer.Diff/Walk.cs "options") use it for getequiprandomoption(...) > 0 (the Illusion
    /// Enchanter, enchan_illusion_dungeons.txt:363-368). Returns the five slots.
    /// </summary>
    public ToolResult ItemOption(McpLevel level, string player, int slot, int index, int id, int value, int param)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        var ctx = Ctx(level, p.Value!.CharId);
        var r = api.ItemUi.SetEquipOption(ctx, slot, index, new RandomOptionValue(id, value, param));
        if (!r.Ok) return new(r.Code);
        return ToolResult.Of(api.ItemUi.GetEquipOptions(ctx, slot));
    }

    /// <summary>
    /// quest_progress (test tooling, not in rAthena; admin with the db tools on, like db_restore): a quest in the
    /// player's log in a given state, with full hunting counters or an expired time limit, through Quest.SetProgress.
    /// The NPC coverage crawler (tools/RoServer.Diff/Crawl.cs) seeds checkquest(id, HUNTING) == 2 and PLAYTIME == 2 with it.
    /// </summary>
    public ToolResult QuestProgress(McpLevel level, string player, int quest, int state, bool hunted, bool expired)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        var p = Find(level, player);
        if (!p.Ok) return new(p.Code);
        var ctx = Ctx(level, p.Value!.CharId);
        var r = api.Quest.SetProgress(ctx, quest, (QuestStateValue)state, hunted, expired);
        if (!r.Ok) return new(r.Code);
        return ToolResult.Of(api.Quest.Get(ctx, p.Value.CharId));
    }

    public ToolResult FaultClear(McpLevel level)
    {
        if (DbDenied(level, McpLevel.Admin) is { } denied) return denied;
        if (faults is null) return new(ResultCode.NotPermitted, null, "fault injection is off");
        faults.Clear();
        return new(ResultCode.Ok);
    }
}
