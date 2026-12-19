// Scripted quest walkthroughs for the NPC coverage of PRD §9.4 V4 (tools/gate/npc_coverage.py --walks): the dialog
// crawler (Crawl.cs) talks to one NPC at a time from a database put back before every path, so a quest whose later
// steps need what an earlier NPC wrote (a quest variable, an item, a job) is reached only as far as npc_seeds.py can
// guess the state. A walkthrough plays the quest the way a player does instead: one character, one database, the
// NPCs in order, each with the answers the script wants.
//
// The file is JSON (npc_walks/*.json): {"walks": [walk, ...]}, a walk
//   {"name", "sources": [URL or file:line, ...], "start": [GM command, ...], "party": false, "steps": [step, ...]}
// and a step
//   {"npc", "map", "x", "y", "answers": [n, ...], "commands": [GM command, ...], "kill": [mob id, ...], "hour": null,
//    "quests": [{"id", "state", "hunted", "expired"}, ...], "touch": false, "expectWarp": false, "chat": false,
//    "area": [xs, ys], "texts": [text, ...], "wait": seconds, "move": "unique name", "rand": [n, ...], "crowd": n,
//    "options": [[slot, index, id, value, param], ...], "during": {"after": n, "commands": [GM command, ...]},
//    "have": [[item id, count], ...], "expect": {"job", "base", "joblv", "map"}}.
// "expect" fails the step when, after its talk, the client was not told that job (the sprite of ZC_SPRITE_CHANGE2, so
// a mounted class has its own number), base level, job level or map: what proves a job change went through.
// In the npc_walks files a step may also be {"use": "<walk name>", "from", "to", ...}; npc_coverage.py load_walks
// replaces it by those steps before this program reads the file.
// "have" fails the step when the bag holds fewer than count of an item, before the step's commands run: what the
// earlier steps handed out.
// "options" puts random options on worn items before the talk with the server MCP's item_option (test tooling, admin:
// setrandomoption through the Game API; rAthena has no GM command for it): the item at EQI_* slot gets option id
// with value and param in option slot index (the Illusion Enchanter refuses such an item, enchan_illusion_dungeons.txt:363-368).
// "during" runs GM commands in the middle of the talk, once, at the first prompt (next, menu, input) after n answers:
// an item that is gone by the time the script checks it again (Bebete, 2010_headgears.txt:376-404). A GM's commands
// work while a dialog is open (is_atcommand checks disable_atcommand_on_npc, which PC_PERM_ENABLE_COMMAND clears,
// atcommand.cpp:11961, script.cpp:4364).
// "crowd" logs n more characters in (the --crowd-users accounts) and stands them next to the NPC for the talk, so a
// script that counts the players around it (getareausers) sees them; they log out after the step.
// "rand" queues numbers the next script rand(...) calls return, in order, right before the talk (the server MCP's
// rand_next, test tooling; the server runs with RO_SCRIPT_RAND): a game of chance played to a known end (Nia#yagu).
// "wait" lets the time pass after the step's commands, before its talk (the packets meanwhile are read, so the session
// stays alive); "move" brings
// an NPC that stands where the walker cannot get (a GM helper at a map's edge) to a free cell near the middle of the
// map with @npcmove before talking to it, as the crawler does for Target.Move.
// "party" starts the walk from "crawl_party" (the character leads a party of the --party-users characters, Crawl.cs).
// "female" plays the walk with the --female-user character (a female crawler, for the Dancer's and Gypsy's quests).
// "chat" enters the NPC's waiting room (chat room, CZ_REQ_ENTER_ROOM) instead of clicking it: the job tests and arenas
// start their event when the room is full. "area" clicks an NPC that also talks on touch from a cell outside its
// OnTouch span, so its click part runs (Melody-Jack, Guarding Monk). "commands" may hold "!equip <item id>": the item
// (handed over by an @item before it) is worn as a player does (CZ_REQ_WEAR_EQUIP), and "!use <item id>": the item is
// used (CZ_USE_ITEM2), its script runs (a scroll that summons a mercenary); "!merdelete" cancels the mercenary's
// contract as the client's button does (CZ_MER_COMMAND 2).
// "kill" spawns each monster next to the character (@monster) and attacks it until it dies, after "commands", so a
// quest's hunting counter moves the way it does for a player (a monster killed by @killmonster counts for no one).
// "hour" sets the NPC wall clock to that hour before the talk (the server MCP's clock tool; it stays for later steps).
// "quests" puts quests in the log through the server MCP's quest_progress (test tooling: full hunting counters, an
// expired time limit), after "commands"; @setquest / @completequest in "commands" do the plain states.
// "start" runs once after the database is put back (db_restore "crawl_base" with --mcp-info); "commands" run before
// the step's talk (items a monster would drop, a wait the quest asks for). "answers" are given in order at the
// talk's choice points: a menu takes the entry number (1..n, non-empty entries only; 255 cancels), a number input the
// number itself, a text input the next of "texts" (an empty text when there are none left). Past the last answer a
// menu is cancelled. A step without
// "npc" only runs its commands (a @warp into a test map). "expectWarp" makes the step fail when the talk did not move
// the character to another map.
//
// The answers come from the rathena script in upstream/rathena/npc (menu indexes, variables, items); sources lists
// that script and, when a walkthrough page told which NPC comes next, that page (read only for the order; no text of
// it is copied). One JSON line per walk on stdout: {"walk","steps","done","jobs","errors"}; "jobs" lists [steps done, job]
// every time the character's job was another one.
using System.Text.Json;
using System.Text.Json.Serialization;
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Diff;

public static class Walk
{
    public sealed record Step(
        string? Npc, string? Map, int X, int Y,
        IReadOnlyList<int>? Answers = null, IReadOnlyList<string>? Commands = null, bool Touch = false, bool ExpectWarp = false,
        IReadOnlyList<int>? Kill = null, int? Hour = null, IReadOnlyList<Crawl.QuestSeed>? Quests = null, bool Chat = false,
        IReadOnlyList<int>? Area = null, IReadOnlyList<string>? Texts = null, double? Wait = null, string? Move = null,
        IReadOnlyList<long>? Rand = null, int Crowd = 0, IReadOnlyList<IReadOnlyList<int>>? Options = null, During? During = null,
        IReadOnlyList<IReadOnlyList<int>>? Have = null, Expected? Expect = null);

    /// <summary>What the client must have been told after the step; null: not checked.</summary>
    public sealed record Expected(int? Job = null, int? Base = null, int? Joblv = null, string? Map = null)
    {
        public void Check(Player me, string step)
        {
            var wrong = new List<string>();
            if (Job is { } job && me.Job != job) wrong.Add($"job {me.Job}, not {job}");
            if (Base is { } b && me.BaseLevel != b) wrong.Add($"base level {me.BaseLevel}, not {b}");
            if (Joblv is { } j && me.JobLevel != j) wrong.Add($"job level {me.JobLevel}, not {j}");
            if (Map is { } map && me.MapName != map) wrong.Add($"map {me.MapName}, not {map}");
            if (wrong.Count > 0) throw new ScenarioException($"{step}: {string.Join("; ", wrong)}");
        }
    }

    /// <summary>GM commands run once in the middle of a talk, at the first prompt after After answers.</summary>
    public sealed record During(int After, IReadOnlyList<string> Commands);

    public sealed record Plan(string Name, IReadOnlyList<string>? Sources, IReadOnlyList<string>? Start, IReadOnlyList<Step> Steps, bool Party = false,
        bool Female = false);

    private sealed record WalkFile([property: JsonPropertyName("walks")] IReadOnlyList<Plan> Walks);

    public static IReadOnlyList<Plan> Load(string file) =>
        JsonSerializer.Deserialize<WalkFile>(File.ReadAllText(file), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })?.Walks ?? [];

    /// <summary>Plays the walks in order, each from "crawl_base" when mcp is given. freshRand also starts the rand cycle again
    /// for each, so a walk plays the same whatever ran before it. Returns the last session.</summary>
    public static async Task<Player?> RunAsync(Func<CancellationToken, Task<Player>> connect, IReadOnlyList<Plan> walks, McpJsonRpcClient? mcp, CancellationToken ct,
        IReadOnlyList<string>? partyUsers = null, Func<string, CancellationToken, Task<Player>>? helpers = null, string? femaleUser = null,
        bool vars = false, IReadOnlyList<string>? crowdUsers = null, bool freshRand = false)
    {
        var s = new Crawl.State(connect, new Crawl.Options(0, 0, mcp, partyUsers, helpers, femaleUser, vars));
        if (mcp is not null) await s.DbAsync("db_snapshot", Crawl.State.Base, ct);
        foreach (var w in walks)
        {
            if (ct.IsCancellationRequested) break;
            var errors = new List<string>();
            var done = 0;
            var job = -1;
            var changes = new List<int[]>();
            (string?, string?)? lastTouch = null;
            try
            {
                if (mcp is not null) await s.ResetAsync(w.Party, ct);
                var me = await s.OnlineAsync(ct, w.Female);
                s.Dirty = true;
                if (freshRand && mcp is not null) await mcp.CallAsync("rand_next", "admin", new { player = me.CharName, values = Array.Empty<long>(), restart = true }, ct);
                await Crawl.SeedAsync(me, new Crawl.Variant("start", w.Start ?? []), errors, ct);
                foreach (var step in w.Steps)
                {
                    if (me.Job != job) changes.Add([done, job = me.Job]); // changed by the steps before this one
                    foreach (var h in step.Have ?? [])
                    {
                        if (h is not [var item, var count]) throw new ScenarioException($"step {done + 1}: \"have\" is [item id, count]");
                        var held = me.Inventory.Values.Where(i => i.Nameid == item).Sum(i => (int)i.Count);
                        if (held < count) throw new ScenarioException($"step {done + 1}: the bag has {held} of item {item}, not {count}");
                    }
                    if (step.Commands is { Count: > 0 } c) await Crawl.SeedAsync(me, new Crawl.Variant($"step {done + 1}", c), errors, ct);
                    if (step.Quests is { Count: > 0 } q) await s.QuestsAsync(me, new Crawl.Variant($"step {done + 1}", [], Quests: q), errors, ct);
                    foreach (var mob in step.Kill ?? []) await KillAsync(me, mob, $"step {done + 1}", ct);
                    if (step.Hour is not null) await s.HourAsync(step.Hour, ct);
                    // after the commands, a quest timer that has to run first (the Ranger tests' OnTimer labels)
                    if (step.Wait is > 0 and var wait)
                    {
                        var waited = await me.SettleAsync($"step {done + 1} wait", null, (int)(wait * 1000) + 1000, (int)(wait * 1000), ct);
                        // a timer's mapwarp moved the character meanwhile: load the map, or every packet after is dropped
                        if (waited.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
                            await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 300, ct: ct);
                    }
                    if (step.Npc is null) { step.Expect?.Check(me, $"step {done + 1}"); done++; continue; }
                    var t = new Crawl.Target(step.Map!, step.X, step.Y, step.Npc, [], step.Touch, Move: step.Move);
                    // an NPC on a cell nobody reaches (a GM helper at the map's edge): @npcmove brings it near first
                    if (step.Move is not null) t = await Crawl.MoveNpcAsync(me, t, errors, ct);
                    // the same OnTouch area twice in a row: step out first, as a player would. A character put back on a cell
                    // the area still covers does not run OnTouch again (sd->areanpc survives the warp and clif_parse_LoadEndAck
                    // only prunes the areas the new cell left, clif.cpp:11148-11153 / npc.cpp npc_touch_area_allnpc)
                    if (step.Touch && step.Area is null && lastTouch == (step.Map, step.Npc) && me.MapName == step.Map
                        && MapCells.FreeAround(step.Map!, step.X, step.Y, 12).LastOrDefault() is (> 0, > 0) away)
                        await Crawl.WarpAsync(me, new Crawl.Target(step.Map!, away.X, away.Y, step.Npc, []), true, ct);
                    lastTouch = step.Touch ? (step.Map, step.Npc) : null;
                    var replies = new List<string>();
                    var (near, arrived) = step.Area is [var xs, var ys]
                        ? await Crawl.WarpOutsideAsync(me, t, (xs, ys), ct)
                        : await Crawl.WarpAsync(me, t, step.Touch, replies, ct);
                    // an OnTouch that warps (an exit like #eden_out): the move is what the step wanted
                    // (or a touch step whose OnTouch moved the character away at once, on the same map or another)
                    if (!near && (step.Touch || (step.ExpectWarp && me.MapName != step.Map))) { done++; continue; }
                    if (!near) throw new ScenarioException($"step {done + 1} {step.Npc}: not next to the NPC ({me.MapName} {me.X},{me.Y}; @warp: {replies.LastOrDefault() ?? "no answer"})");
                    // an NPC without a sprite answers only on touch: its dialog packets name it (Crawl.TouchedNpc)
                    var npc = Crawl.NpcAt(me, t, step.Area is null ? 1 : 0) ?? (step.Touch ? Crawl.TouchedNpc(arrived, t) : null)
                        ?? throw new ScenarioException($"step {done + 1} {step.Npc}: no NPC in view at its cell");
                    var map = me.MapName;
                    await using var crowd = step.Crowd > 0
                        ? await CrowdAsync(step, crowdUsers, helpers, mcp, $"step {done + 1} {step.Npc}", ct)
                        : new Crowd([]);
                    if (step.Rand is { Count: > 0 } rolls)
                    {
                        if (mcp is null) throw new ScenarioException($"step {done + 1} {step.Npc}: \"rand\" needs --mcp-info");
                        var rr = await mcp.CallAsync("rand_next", "admin", new { player = me.CharName, values = rolls }, ct);
                        if (!McpJsonRpcClient.IsOk(rr)) throw new ScenarioException($"step {done + 1} rand_next: {rr.ToJsonString()}");
                    }
                    foreach (var o in step.Options ?? [])
                    {
                        if (mcp is null) throw new ScenarioException($"step {done + 1} {step.Npc}: \"options\" needs --mcp-info");
                        if (o is not [var slot, var index, var id, var value, var param])
                            throw new ScenarioException($"step {done + 1} {step.Npc}: an option is [slot, index, id, value, param]");
                        var or = await mcp.CallAsync("item_option", "admin", new { player = me.CharName, slot, index, id, value, param }, ct);
                        if (!McpJsonRpcClient.IsOk(or)) throw new ScenarioException($"step {done + 1} item_option: {or.ToJsonString()}");
                    }
                    Func<int, Task>? onPrompt = null;
                    if (step.During is { } during)
                    {
                        var ran = false;
                        var label = $"step {done + 1} during";
                        onPrompt = async answered =>
                        {
                            if (ran || answered < during.After) return;
                            ran = true;
                            await Crawl.SeedAsync(me, new Crawl.Variant(label, during.Commands), errors, ct);
                        };
                    }
                    if (step.Chat)
                    {
                        arrived = await EnterRoomAsync(me, npc, $"step {done + 1} {step.Npc}", ct);
                        if (arrived.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId) || !arrived.Any(Crawl.IsDialog)) { done++; continue; }
                    }
                    var r = await Crawl.TalkAsync(me, npc, [.. step.Answers ?? []], arrived, ct, literal: true, texts: step.Texts, onPrompt: onPrompt);
                    if (step.ExpectWarp && !r.Warped && me.MapName == map)
                        throw new ScenarioException($"step {done + 1} {step.Npc}: no warp after [{string.Join(",", r.Taken)}]");
                    step.Expect?.Check(me, $"step {done + 1} {step.Npc}");
                    done++;
                }
                if (me.Job != job) changes.Add([done, me.Job]);
            }
            catch (Exception e) when (e is ScenarioException or InvalidDataException or ProtocolException or IOException or EndOfStreamException)
            {
                errors.Add(e.Message);
                if (s.Me is not null) { await s.Me.DisposeAsync(); s.Me = null; }
            }
            Console.WriteLine(JsonSerializer.Serialize(new { walk = w.Name, steps = w.Steps.Count, done, jobs = changes, errors = errors.Take(8) }));
        }
        if (mcp is not null) await s.LeaveAsync();
        return s.Me;
    }

    /// <summary>The "crowd" characters of a step, logged out (and their sessions closed) when the step is done.</summary>
    private sealed class Crowd(List<Player> players) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            foreach (var p in players)
            {
                try { await p.QuitAsync(CancellationToken.None); } catch (Exception e) when (e is IOException or ScenarioException or InvalidDataException) { }
                await p.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// "crowd": n more characters (the --crowd-users accounts, GM group 0) log in and are moved next to the NPC with the
    /// server MCP's warp tool, each loading the map (CZ_NOTIFY_ACTORINIT: rathena puts a warped player on the new map's
    /// blocks only in clif_parse_LoadEndAck, and getareausers counts the blocks), so a script that counts the players
    /// around it (Lospii's getareausers within 8 cells, npc/quests/partyrelay.txt:2467-2469) sees them.
    /// </summary>
    private static async Task<Crowd> CrowdAsync(Step step, IReadOnlyList<string>? users, Func<string, CancellationToken, Task<Player>>? helpers,
        McpJsonRpcClient? mcp, string name, CancellationToken ct)
    {
        if (mcp is null || helpers is null || users is null || users.Count < step.Crowd)
            throw new ScenarioException($"{name}: \"crowd\": {step.Crowd} needs --mcp-info and as many --crowd-users ({users?.Count ?? 0})");
        var cells = MapCells.FreeAround(step.Map!, step.X, step.Y, 4).Where(c => (c.X, c.Y) != (step.X, step.Y)).Take(step.Crowd).ToList();
        if (cells.Count < step.Crowd) throw new ScenarioException($"{name}: \"crowd\": only {cells.Count} free cells near the NPC");
        var players = new List<Player>();
        var crowd = new Crowd(players);
        try
        {
            for (var i = 0; i < step.Crowd; i++)
            {
                var h = await helpers(users[i], ct);
                players.Add(h);
                var r = await mcp.CallAsync("warp", "admin", new { player = h.CharName, map = step.Map, x = cells[i].X, y = cells[i].Y }, ct);
                if (!McpJsonRpcClient.IsOk(r)) throw new ScenarioException($"{name}: crowd warp {h.CharName}: {r.ToJsonString()}");
                var moved = await h.SettleAsync($"{name} crowd move", p => Player.IdOf(p) == ZcNpcackMapmove.PacketId, 8000, 200, ct);
                if (moved.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
                    await h.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 200, ct: ct);
            }
        }
        catch
        {
            await crowd.DisposeAsync();
            throw;
        }
        return crowd;
    }

    /// <summary>
    /// Enters the NPC's waiting room (clif_parse_ChatRoomJoin -> chat_joinchat): ZC_ENTER_ROOM, and when the room is
    /// full its event runs (warpwaitingpc moves the members, or a dialog opens). A warp loads the new map.
    /// </summary>
    private static async Task<List<byte[]>> EnterRoomAsync(Player me, Unit npc, string step, CancellationToken ct)
    {
        if (!me.Rooms.TryGetValue(npc.Id, out var room)) throw new ScenarioException($"{step}: the NPC has no waiting room in view");
        // ZC_REFUSE_ENTER_ROOM: full, wrong password, kicked, level or zeny out of range
        var got = await me.SendAsync($"{step} enter room", new CzReqEnterRoom { ChatId = room, Password = new byte[8] },
            p => Player.IdOf(p) is ZcEnterRoom.PacketId or ZcRefuseEnterRoom.PacketId, timeoutMs: 6000, quietMs: 1500, ct: ct);
        if (got.Any(p => Player.IdOf(p) == ZcRefuseEnterRoom.PacketId))
            throw new ScenarioException($"{step}: waiting room refused (result {ZcRefuseEnterRoom.Decode(got.Last(p => Player.IdOf(p) == ZcRefuseEnterRoom.PacketId)).Result})");
        if (got.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
            await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 300, ct: ct);
        return got;
    }

    /// <summary>
    /// Spawns one monster of the class next to the character (@monster) and attacks it until it dies, walking up to it
    /// when it is out of reach (as Scenarios.cs "attack_poring"). The kill is the character's, so quest hunting
    /// counters and the drops are the ones a player gets.
    /// </summary>
    internal static async Task KillAsync(Player me, int mobId, string step, CancellationToken ct)
    {
        var before = me.Units.Keys.ToHashSet();
        Unit? mob = null;
        bool Spawned(byte[] p)
        {
            mob = me.Units.Values.Where(u => u.Type == Player.TypeMob && u.Job == mobId && !before.Contains(u.Id))
                .OrderBy(u => Math.Max(Math.Abs(u.X - me.X), Math.Abs(u.Y - me.Y))).FirstOrDefault();
            return mob is not null;
        }
        await me.SayAsync($"{step} spawn", $"@monster {mobId} 1", Spawned, ct, quietMs: 200);
        if (mob is null) throw new ScenarioException($"{step}: kill {mobId}: no new monster in view");
        await AttackAsync(me, mob.Id, $"{step}: kill {mobId}", ct);
    }

    private static async Task AttackAsync(Player me, uint target, string step, CancellationToken ct)
    {
        bool Died(byte[] p) => Player.IdOf(p) == ZcNotifyVanish.PacketId && ZcNotifyVanish.Decode(p) is { Type: 1 } v && v.Gid == target;
        for (var chase = 0; ; chase++)
        {
            var got = await me.SendAsync($"{step} attack", new CzRequestAct2 { TargetGid = target, Action = 7 },
                p => Died(p) || Player.IdOf(p) == ZcAttackFailureForDistance.PacketId, timeoutMs: 60_000, quietMs: 400, ct: ct);
            if (got.Any(Died)) return;
            var away = ZcAttackFailureForDistance.Decode(got.Last(p => Player.IdOf(p) == ZcAttackFailureForDistance.PacketId));
            if (chase == 8) throw new ScenarioException($"{step}: still out of reach after 8 chases ({away.TargetX},{away.TargetY})");
            var (tx, ty) = (away.TargetX, away.TargetY);
            var (cx, cy) = (tx - Math.Sign(tx - me.X), ty - Math.Sign(ty - me.Y));
            var cells = Math.Max(Math.Abs(cx - me.X), Math.Abs(cy - me.Y));
            await me.SendAsync($"{step} chase", new CzRequestMove2 { Dest = new Pos((ushort)cx, (ushort)cy, 0) },
                p => Player.IdOf(p) == ZcNotifyPlayermove.PacketId || Died(p), quietMs: cells * 150 + 600, ct: ct);
        }
    }
}
