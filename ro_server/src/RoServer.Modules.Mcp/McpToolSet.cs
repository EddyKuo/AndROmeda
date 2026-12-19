// The MCP tool list as the SDK sees it: each tool reads the caller's level from
// the request (set by McpServerHost from the bearer token) and hands off to
// McpTools. Answers are JSON: {"code": ResultCode, "value": ..., "message": ...}.
using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;
using RoServer.GameApi;

namespace RoServer.Modules.Mcp;

[McpServerToolType]
public sealed class McpToolSet(McpTools tools, IHttpContextAccessor http)
{
    private McpLevel Level => http.HttpContext?.Items[McpServerHost.LevelKey] is McpLevel l ? l : McpLevel.Observe;
    private static string J(ToolResult r) => McpTools.ToJson(r);

    // ---- query ----

    [McpServerTool(Name = "server_info", ReadOnly = true), Description("API version, server clock, online count, loaded maps, item and monster database sizes.")]
    public string ServerInfo() => J(tools.ServerInfo(Level));

    [McpServerTool(Name = "list_sessions", ReadOnly = true), Description("Players online, with level, HP/SP, zeny, position and save point.")]
    public string ListSessions() => J(tools.ListSessions(Level));

    [McpServerTool(Name = "get_player", ReadOnly = true), Description("One online player: levels, exp, HP/SP, zeny, stats, points, dead or not, weight and inventory.")]
    public string GetPlayer([Description("Character name or char id.")] string player) => J(tools.GetPlayer(Level, player));

    [McpServerTool(Name = "get_map", ReadOnly = true), Description("Map size, whether it is loaded, players and monsters on it.")]
    public string GetMap([Description("Map name, e.g. prontera.")] string map) => J(tools.GetMap(Level, map));

    [McpServerTool(Name = "get_monsters", ReadOnly = true), Description("Monsters alive on a map: unit id, mob id, name, cell, HP.")]
    public string GetMonsters([Description("Map name.")] string map) => J(tools.GetMonsters(Level, map));

    [McpServerTool(Name = "map_loop", ReadOnly = true), Description("Map actor loop time per loaded map since the last reset: pumps, jobs, p50/p95/p99/max/mean ms (PRD §8 capacity target: p95 <= 50 ms).")]
    public string MapLoop([Description("Start a new window after reading.")] bool reset = false) => J(tools.MapLoop(Level, reset));

    [McpServerTool(Name = "gc_heap", ReadOnly = true), Description("GC heap of the server: heap, fragmented and committed MB, working set, gen2 count. collect = true (admin) runs a full compacting GC first, so heapMb is the live size.")]
    public string GcHeap([Description("admin: force a full compacting GC before reading.")] bool collect = false) => J(tools.GcHeap(Level, collect));

    // ---- events ----

    [McpServerTool(Name = "event_cursor", ReadOnly = true), Description("The newest event number; pass it to wait_event as after_seq to wait for what happens next.")]
    public string EventCursor() => J(tools.EventCursor(Level));

    [McpServerTool(Name = "wait_event", ReadOnly = true), Description("Waits for the first Game API event after after_seq (Player.Login, Player.Logout, Player.MapLoaded, Player.Died, Player.KilledPlayer, Player.KilledMonster, Player.BaseLevelUp, Player.JobLevelUp). status: found, timeout or evicted.")]
    public async Task<string> WaitEvent(
        [Description("Return only events with a larger seq.")] long after_seq,
        [Description("Event types to accept; empty for all.")] string[]? types = null,
        [Description("Only events about this character (name or char id).")] string? player = null,
        [Description("Up to 60000 ms.")] int timeout_ms = 10_000,
        CancellationToken ct = default) =>
        J(await tools.WaitEventAsync(Level, after_seq, types, player, timeout_ms, ct));

    [McpServerTool(Name = "get_actor", ReadOnly = true), Description("One unit by game id: a player (account id) like get_player; a monster or NPC with its getunitdata fields (UMOB_*/UNPC_* index, value).")]
    public async Task<string> GetActor([Description("Unit id (account id for players).")] int id) => J(await tools.GetActorAsync(Level, id));

    [McpServerTool(Name = "packet_stream", ReadOnly = true), Description("Packets of every login/char/map connection after after_seq, oldest first, as the proxy's trace lines (id, name, fields, hex). The first call turns the trace on; stop = true turns it off.")]
    public async Task<string> PacketStream(
        [Description("Return only entries with a larger seq; 0 from the oldest kept.")] long after_seq = 0,
        [Description("Only this character's connections (name or char id).")] string? player = null,
        [Description("Packet ids in hex, e.g. [\"0x0436\", \"09cb\"]; empty for all.")] string[]? ids = null,
        [Description("c2s or s2c; empty for both.")] string? dir = null,
        [Description("1..500.")] int limit = 100,
        [Description("Wait up to this many ms (max 10000) for the first match.")] int wait_ms = 0,
        [Description("Turn the trace off.")] bool stop = false,
        CancellationToken ct = default) =>
        J(await tools.PacketStreamAsync(Level, after_seq, player, ids, dir, limit, wait_ms, stop, ct));

    [McpServerTool(Name = "log_tail", ReadOnly = true), Description("The newest server console lines (stdout \"out\", stderr \"err\") after after_seq.")]
    public string LogTail([Description("Only lines with a larger seq.")] long after_seq = 0, [Description("1..1000.")] int limit = 100,
        [Description("out or err; empty for both.")] string? stream = null,
        [Description("Only lines containing this text (case-insensitive).")] string? contains = null) =>
        J(tools.LogTail(Level, after_seq, limit, stream, contains));

    // ---- diff ----

    [McpServerTool(Name = "trace_mark", ReadOnly = true), Description("Puts a labelled mark into the packet trace (turns it on); returns its seq for trace_export.")]
    public string TraceMark(string label) => J(tools.TraceMark(Level, label));

    [McpServerTool(Name = "trace_export", ReadOnly = true), Description("The packet trace from from_seq (exclusive) to to_seq (0: newest) as the proxy's JSON lines, marks included; path (admin) writes a file instead of returning at most 2000 lines.")]
    public async Task<string> TraceExport(long from_seq, long to_seq = 0,
        [Description("Only this character's connections (name or char id).")] string? player = null,
        [Description("admin: a file on the server machine.")] string? path = null) =>
        J(await tools.TraceExportAsync(Level, from_seq, to_seq, player, path));

    // ---- control ----

    [McpServerTool(Name = "inject_packet", Destructive = true), Description("admin: a client packet (hex, id first, little endian) handled on the player's map connection as if the client sent it. Checked against packets.yaml: a map server client packet with the right length that decodes.")]
    public async Task<string> InjectPacket(string player, [Description("e.g. \"8700...\"; spaces allowed.")] string hex) =>
        J(await tools.InjectPacketAsync(Level, player, hex));

    [McpServerTool(Name = "player_skills"), Description("A player's skill tree (id, name, level, max level); with skill, sets its learned level first (0 forgets it).")]
    public string PlayerSkills(string player, [Description("Skill id, or a name in the player's tree.")] string? skill = null,
        [Description("Level for skill.")] int level = 1) => J(tools.PlayerSkills(Level, player, skill, level));

    [McpServerTool(Name = "gm_command"), Description("Runs a GM command (@warp, @heal, @monster, @item, @blvl, ...) as the given player, with the same parser as chat.")]
    public async Task<string> GmCommand([Description("The command, e.g. \"@blvl 10\".")] string command,
        [Description("Character the command acts on (name or char id).")] string? player = null) =>
        J(await tools.GmCommandAsync(Level, player, command));

    [McpServerTool(Name = "plugin_list", ReadOnly = true), Description("The L2 plugin folder and the loaded plugin folders with their plugins (id and version).")]
    public string PluginList() => J(tools.PluginList(Level));

    [McpServerTool(Name = "plugin_load"), Description("admin: loads a folder of the plugin directory (plugins/<folder>); errors when refused.")]
    public async Task<string> PluginLoad([Description("Folder name under the plugin directory.")] string folder) => J(await tools.PluginLoadAsync(Level, folder));

    [McpServerTool(Name = "plugin_reload"), Description("admin: reloads a plugin folder; when the new version is refused the running one stays and the errors are returned.")]
    public async Task<string> PluginReload([Description("Folder name under the plugin directory.")] string folder) => J(await tools.PluginLoadAsync(Level, folder));

    [McpServerTool(Name = "plugin_unload"), Description("admin: unloads a plugin folder (its NPCs, commands and hooks go; the plugin store keeps its values).")]
    public async Task<string> PluginUnload([Description("Folder name under the plugin directory.")] string folder) => J(await tools.PluginUnloadAsync(Level, folder));

    [McpServerTool(Name = "warp"), Description("Moves a player; x = y = 0 picks a random free cell.")]
    public async Task<string> Warp(string player, string map, int x = 0, int y = 0) =>
        J(await tools.WarpAsync(Level, player, map, x, y));

    [McpServerTool(Name = "give_item"), Description("Gives a player an item by id or AegisName.")]
    public string GiveItem(string player, [Description("Item id or AegisName.")] string item, int amount = 1) => J(tools.GiveItem(Level, player, item, amount));

    [McpServerTool(Name = "spawn_monster"), Description("Spawns one-time monsters (mob_once_spawn). x or y < 0 spawns next to player; 0 picks a random cell.")]
    public string SpawnMonster(string map, [Description("Mob id, AegisName or name.")] string monster, int x = 0, int y = 0, int amount = 1,
        [Description("Display name; empty for the database name.")] string? name = null,
        [Description("Player to spawn next to when x or y < 0.")] string? player = null) =>
        J(tools.SpawnMonster(Level, map, monster, x, y, amount, name, player));

    [McpServerTool(Name = "clear_monsters"), Description("Kills every monster on a map; drops = true gives drops and exp (@killmonster), false does not (@killmonster2).")]
    public string ClearMonsters(string map, bool drops = false) => J(tools.ClearMonsters(Level, map, drops));

    [McpServerTool(Name = "heal"), Description("status_heal on a player: positive heals, negative hurts.")]
    public string Heal(string player, int hp, int sp = 0) => J(tools.Heal(Level, player, hp, sp));

    [McpServerTool(Name = "set_level"), Description("Sets base and/or job level the way @blvl/@jlvl do.")]
    public string SetLevel(string player, int? base_level = null, int? job_level = null) => J(tools.SetLevel(Level, player, base_level, job_level));

    [McpServerTool(Name = "kick"), Description("Disconnects a player.")]
    public string Kick(string player) => J(tools.Kick(Level, player));

    // ---- database (test databases only) ----

    [McpServerTool(Name = "db_snapshot", Destructive = true), Description("admin: copies the whole database into snapshot <name>.")]
    public async Task<string> DbSnapshot([Description("a-z, 0-9, _")] string name) => J(await tools.DbSnapshotAsync(Level, name));

    [McpServerTool(Name = "db_restore", Destructive = true), Description("admin: replaces the database with snapshot <name>; refused while players are online.")]
    public async Task<string> DbRestore(string name) => J(await tools.DbRestoreAsync(Level, name));

    [McpServerTool(Name = "vars_snapshot", Destructive = true), Description("admin, test tooling: copies every NPC variable (.name) and $@ variable into snapshot <name> (in memory; scripts registered while RO_SCRIPT_COVERAGE is set).")]
    public string VarsSnapshot([Description("Any name.")] string name) => J(tools.VarsSnapshot(Level, name));

    [McpServerTool(Name = "vars_restore", Destructive = true), Description("admin, test tooling: puts the NPC and $@ variables of snapshot <name> back.")]
    public string VarsRestore(string name) => J(tools.VarsRestore(Level, name));

    [McpServerTool(Name = "db_diff", ReadOnly = true), Description("Rows that differ between snapshot <name> and the live database, per table; empty when equal.")]
    public async Task<string> DbDiff(string name) => J(await tools.DbDiffAsync(Level, name));

    [McpServerTool(Name = "fault_inject", Destructive = true), Description("admin, test database: fault db_fail makes the next <count> trade/storage/NPC shop/vending/mail database writes fail (-1: until fault_clear); db_kill kills the server process at the <count>-th such write from now, before COMMIT.")]
    public string FaultInject([Description("db_fail or db_kill")] string fault, int count = 1) => J(tools.FaultInject(Level, fault, count));

    [McpServerTool(Name = "quest_progress", Destructive = true), Description("admin, test database (test tooling, not in rAthena): puts a quest in the player's log; state 0 inactive, 1 active, 2 complete; hunted fills every hunting counter, expired ends the time limit. Returns the quest log.")]
    public string QuestProgress(string player, int quest, [Description("0 inactive, 1 active, 2 complete.")] int state = 1,
        bool hunted = false, bool expired = false) => J(tools.QuestProgress(Level, player, quest, state, hunted, expired));

    [McpServerTool(Name = "rand_next", Destructive = true), Description("admin, test database (test tooling, not in rAthena): the numbers the next rand(...) calls of the player's scripts return, in order, clamped into each call's range; only with RO_SCRIPT_RAND set. An empty list drops the queued ones. Returns how many are queued.")]
    public string RandNext(string player, long[] values, bool restart = false) => J(tools.RandNext(Level, player, values, restart));

    [McpServerTool(Name = "item_option", Destructive = true), Description("admin, test database (test tooling, not in rAthena): puts a random option (id, value, param) into slot index 0..4 of the item the player wears at slot (EQI_*: 0 ACC_L, 1 ACC_R, 2 SHOES, 3 GARMENT, 4 HEAD_LOW, 5 HEAD_MID, 6 HEAD_TOP, 7 ARMOR, 8 HAND_L, 9 HAND_R, ...), as setrandomoption does. Returns the five option slots.")]
    public string ItemOption(string player, [Description("EQI_* equip index.")] int slot, [Description("Option slot 0..4.")] int index, int id, int value, int param = 0) =>
        J(tools.ItemOption(Level, player, slot, index, id, value, param));

    [McpServerTool(Name = "fault_clear", Destructive = true), Description("admin: removes injected faults.")]
    public string FaultClear() => J(tools.FaultClear(Level));

    [McpServerTool(Name = "clock", Destructive = true), Description("admin: runs the NPC wall clock (OnClock/OnHour/OnDay events, gettime) offset minutes ahead of local time; 0 resets.")]
    public string Clock([Description("Minutes ahead of local time (negative: behind).")] int offset = 0) => J(tools.Clock(Level, offset));
}
