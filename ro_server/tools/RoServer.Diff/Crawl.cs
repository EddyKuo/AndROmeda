// The dialog crawler of PRD §9.4 V4 (ro_server/tools/gate/npc_coverage.py): one GM character warps next to each NPC it
// is given, clicks it and answers its prompts breadth first.
//
// Paths. A path is the list of answers given at the choice points of one talk. At a menu (ZC_MENU_LIST) with n
// non-empty entries the answer is 1..n; when the path has run out there, the crawler cancels (255, the cancel
// branch is covered by that talk) and queues the path plus 1..n. A number input (ZC_OPEN_EDITDLG) has the answers
// 1, 0 and 1000 (in range, the usual "cancel" value and above most limits); when the path has run out there, the talk
// goes on with the first and queues the other two. A text input answers one of the strings the script compares it
// with (the variant's "texts", npc_seeds.py), then an empty text, the same way. "next" and "close" are answered
// as the client does, a progress bar (ZC_PROGRESS) after its seconds, a shop with "buy" and nothing bought. A warp
// (ZC_NPCACK_MAPMOVE, also one that only comes after the close button of close2) loads the new map; the talk ends
// there unless the script goes on with more dialog (warp; ...; close;), which is answered too. A menu with one entry
// is answered by itself and is not a choice point. Paths stop at --depth answers (a path whose talk showed something
// new goes on, up to MaxNewDepth answers) and --max-paths per variant (a variant's own "paths" when it has one); every talk that shows something the
// NPC's earlier talks did not (another dialog signature) adds one more path, up to MaxVariantPaths, so a menu puzzle
// whose every answer leads somewhere else is followed further than one where all answers end the same way.
//
// Variants. Each NPC can come with variants: GM commands that put the character in a state the script tests (@job,
// @jlvl, @set quest_variable N, @item, @allskill; npc_coverage.py reads them out of the script). Every variant is
// crawled on its own. Variants of a group (one quest variable, several values) are dropped once two of them showed
// on the first talk exactly what the variant without the variable showed.
//
// db_restore. With --mcp-info (the server's MCP info file; it needs McpDbTools) the database is put back before
// every path, as PRD §9.4 V4 asks: the crawler snapshots the database once at start ("crawl_base"); every path then
// logs out, restores "crawl_base", logs in, runs the variant's commands and warps next to the NPC. db_restore is
// refused while a player is online, and copying the database while a logout save is still being written would end
// that save's connection, so the crawler waits until list_sessions is empty. What lives only in the server's memory
// (server variables, NPC variables, NPCs hidden by a script, timers) is not put back.
// Without --mcp-info nothing is put back: the variant's commands run once and a quest variable set by one path stays
// for the next. Timings (login, quit, db_restore, seed, warp, talk) go to stderr.
//
// Parties and the hour (test tooling, with --mcp-info only). A variant with "party" starts from a second snapshot,
// "crawl_party": the first time one is asked for, the crawler and the --party-users characters (one account each)
// log in, the crawler makes a party (@party) and invites them (CZ_PARTY_JOIN_REQ, each accepts with
// CZ_PARTY_JOIN_REQ_ACK), everyone logs out and the database is saved as "crawl_party". The helpers stay offline on
// the paths: getpartymember, is_party_leader and getcharid(1) read the party from the database; what wants them on the
// map (getareausers, getmapusers) is not reached. A variant with "hour" moves the NPC wall clock (the server MCP's
// clock tool, gettime / OnClock) so that its hour is that hour and 30 minutes; variants without go back to local time.
//
// When a session stops answering (a @warp with no answer at all), the crawler logs in again and goes on (at most
// MaxReconnects times). One JSON line per NPC on stdout: {"npc","map","x","y","variants","paths","menus","inputs",
// "warps","errors"}.
//
// The crawler is split by topic: this file has the targets, the options and the crawl loop (RunAsync); Crawl.State.cs
// the login, db_restore, party and clock state; Crawl.Seed.cs the variant's GM and "!" commands; Crawl.Warp.cs getting
// next to an NPC; Crawl.Talk.cs one talk and its signature.
using System.Text;
using System.Text.Json;
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Diff;


public static partial class Crawl
{
    /// <param name="Group">Variants that set the same variable the same way (npc_seeds.py: "name|job").</param>
    /// <param name="Ref">The variant the group's ones differ from only by that variable. When the first talk of two
    /// variants of a group shows exactly what Ref's showed and none showed anything else, the variable makes no
    /// difference there and the group's other variants are left out.</param>
    /// <param name="Party">Start from "crawl_party" (the crawler leads a party of the --party-users characters).</param>
    /// <param name="Hour">The hour (0..23) of the NPC wall clock during the talk; null: local time.</param>
    /// <param name="Quests">Quests put in the log through the server MCP's quest_progress after the commands (full
    /// hunting counters, an expired time limit: what @setquest / @completequest cannot do).</param>
    /// <param name="Female">Played by the --female-user character (a script that tests Sex: the Dancer's quests).</param>
    /// <param name="Texts">Answers for text inputs (TalkAsync's texts).</param>
    /// <param name="Click">For an NPC with an OnTouch area: warp to a cell outside the area and click, so the click part
    /// of the script runs instead of the OnTouch one (Melody-Jack, Guarding Monk talk on touch and on click).</param>
    public sealed record Variant(string Name, IReadOnlyList<string> Commands, int? Paths = null, string? Group = null, string? Ref = null,
        bool Party = false, int? Hour = null, IReadOnlyList<QuestSeed>? Quests = null, bool Female = false, bool Click = false,
        IReadOnlyList<string>? Texts = null);

    /// <summary>One quest_progress call: state 0 inactive, 1 active, 2 complete.</summary>
    public sealed record QuestSeed(int Id, int State = 1, bool Hunted = false, bool Expired = false);

    /// <param name="Touch">The script has an OnTouch area: a talk starts by warping into it (npc_touch_area_allnpc after the
    /// map is loaded, clif_parse_LoadEndAck), a click only when that showed nothing.</param>
    /// <param name="Area">The OnTouch span (xs, ys) of a Touch NPC: every variant is played a second time as a click from
    /// outside it (Variant.Click).</param>
    /// <param name="Move">The unique name of an NPC placed out of reach (izlude 1,1): it is brought next to the crawler
    /// with @npcmove (rathena ACMD_FUNC(npcmove)) before its first path, to a free cell near the middle of its map.</param>
    /// <param name="Unique">The NPC's unique name. An NPC that is not in view at its cell (a script disabled it at start,
    /// as Etinifni#iz's OnInit does; another NPC's talk shows it, but only while that talk runs) is shown with @shownpc
    /// (rathena ACMD_FUNC(shownpc)) once and hidden again with @hidenpc after its last path.</param>
    public sealed record Target(string Map, int X, int Y, string Name, IReadOnlyList<Variant> Variants, bool Touch = false,
        (int Xs, int Ys)? Area = null, string? Move = null, string? Unique = null);

    /// <param name="Helpers">Logs one of the --party-users in (by user name), for "crawl_party".</param>
    /// <param name="FemaleUser">The account of a female crawler character (Variant.Female), logged in through Helpers.</param>
    public sealed record Options(int Depth, int MaxPaths, McpJsonRpcClient? Mcp, IReadOnlyList<string>? PartyUsers = null,
        Func<string, CancellationToken, Task<Player>>? Helpers = null, string? FemaleUser = null, bool Vars = false);

    private const int MaxReconnects = 60;
    /// <summary>A variant's path budget grows by one for every talk that showed something new, up to this.</summary>
    private const int MaxVariantPaths = 64;
    private const int MaxNpcPaths = 400;
    private static readonly int[] NumberAnswers = [1, 0, 1000];
    private const int TalkQuietMs = 60;
    /// <summary>Prompts answered in one talk before it counts as stuck.</summary>
    private const int MaxTurns = 400; // forging a weapon in the Kagerou test takes more than 200 (kagerou_oboro.txt:2266-2403)
    /// <summary>One-entry menus a crawl answers by itself in one talk (a loop of them is then cancelled as usual).</summary>
    private const int MaxSingleMenus = 24;
    /// <summary>
    /// A path that showed something no earlier talk of the NPC showed goes on past --depth, up to this many answers: a
    /// long tutorial asks its questions one after another (Dequ'ee, Shorty#fgtg01's guides), and a menu loop that keeps
    /// showing the same stops there.
    /// </summary>
    private const int MaxNewDepth = 16;

    /// <summary>One talk: the answers given (defaults included), the choice point it stopped at and what happened.</summary>
    /// <param name="Signature">A hash of the dialog packets seen (texts, menus, prompts, warps): two talks that show the same.</param>
    internal sealed record TalkResult(List<int> Taken, int Menu, List<List<int>> More, bool Warped, int Inputs, ulong Signature);

    /// <summary>Crawls the targets; connect logs a new crawler in. Returns the last crawler (or null when it is logged out).</summary>
    public static async Task<Player?> RunAsync(Func<CancellationToken, Task<Player>> connect, IReadOnlyList<Target> targets, Options o, CancellationToken ct)
    {
        var s = new State(connect, o);
        if (o.Mcp is not null) await s.DbAsync("db_snapshot", State.Base, ct);
        s.Dirty = false;
        foreach (var t in targets)
        {
            if (ct.IsCancellationRequested) break;
            int paths = 0, menus = 0, inputs = 0, warps = 0, variants = 0;
            var errors = new List<string>();
            IReadOnlyList<Variant> variantList = t.Variants.Count > 0 ? t.Variants : [new Variant("base", [])];
            if (o.FemaleUser is null) variantList = [.. variantList.Where(v => !v.Female)];
            // an NPC that talks on touch and on click: every variant once each way
            if (t.Touch && t.Area is not null)
                variantList = [.. variantList.SelectMany(v => new[] { v, v with { Name = v.Name + ",click", Click = true,
                    Group = v.Group is null ? null : v.Group + ",click", Ref = v.Ref is null ? null : v.Ref + ",click" } })];
            var at = t; // where the NPC stands (moved by @npcmove)
            var moved = false;
            var firstSig = new Dictionary<string, ulong>();
            var groups = new Dictionary<string, (int Same, int Diff)>();
            var skipped = 0;
            var shown = new HashSet<ulong>(); // signatures of the NPC's talks so far
            var talks = new List<string>(); // RO_DIFF_SIGS=1: "variant [path] signature" of every talk, for a cross-server comparison
            var dumps = new List<string>(); // RO_DIFF_SIGS=2: also "variant [path] packets" (what the signature hashed, hex)
            var unreachable = false;
            bool triedShow = false, showed = false; // @shownpc was tried / showed the NPC
            foreach (var v in variantList)
            {
                if (ct.IsCancellationRequested || paths >= MaxNpcPaths || unreachable) break;
                if (v.Group is not null && groups.TryGetValue(v.Group, out var g) && g.Same >= 2 && g.Diff == 0) { skipped++; continue; }
                variants++;
                var queue = new Queue<List<int>>();
                queue.Enqueue([]);
                var seen = new HashSet<string>();
                var variantPaths = 0;
                var budget = v.Paths ?? o.MaxPaths;
                var seeded = false; // without db_restore the variant's commands run once, before its first path
                while (queue.Count > 0 && variantPaths < budget && paths < MaxNpcPaths && !ct.IsCancellationRequested)
                {
                    var path = queue.Dequeue();
                    if (!seen.Add(string.Join(",", path))) continue;
                    paths++;
                    variantPaths++;
                    try
                    {
                        if (o.Mcp is not null) await s.ResetAsync(v.Party, ct);
                        var me = await s.OnlineAsync(ct, v.Female);
                        s.Dirty = true;
                        if (t.Move is not null && !moved) { at = await MoveNpcAsync(me, t, errors, ct); moved = true; }
                        if (o.Mcp is not null || !seeded)
                        {
                            var t1 = Environment.TickCount64;
                            await SeedAsync(me, v, errors, ct);
                            await s.QuestsAsync(me, v, errors, ct);
                            await s.HourAsync(v.Hour, ct);
                            State.Time("seed", t1);
                            seeded = true;
                        }
                        var t2 = Environment.TickCount64;
                        var (near, arrived) = v.Click ? await WarpOutsideAsync(me, at, t.Area!.Value, ct) : await WarpAsync(me, at, t.Touch, ct);
                        State.Time("warp", t2);
                        // no variant changes the cells or who is shown: the NPC's other variants are left out
                        if (!near && v.Click) break; // no free cell outside the area within click range
                        if (!near) { errors.Add($"{v.Name}: warp: not next to the NPC"); unreachable = true; break; }
                        var npc = NpcAt(me, at, v.Click ? 0 : 1) ?? (t.Touch && !v.Click ? TouchedNpc(arrived, at) : null);
                        if (npc is null && t.Touch)
                        {
                            // an NPC without a sprite (HIDDEN_WARP_NPC, -1) is only reached by its OnTouch: this variant's
                            // state did not make it say anything (or there is nothing to click from outside)
                            if (path.Count == 0) firstSig[v.Name] = 0;
                            continue;
                        }
                        if (npc is null && !t.Touch && !triedShow && t.Unique is not null)
                        {
                            triedShow = true;
                            var before = errors.Count;
                            await SeedAsync(me, new Variant("show", [$"@shownpc {t.Unique}"]), errors, ct);
                            // showed: hidden again after the NPC; not when @shownpc failed (an unloaded NPC, rathena message 111)
                            showed = errors.Count == before;
                            if (showed)
                            {
                                try { await me.SettleAsync("shown", _ => NpcAt(me, at) is not null, 3000, TalkQuietMs, ct); }
                                catch (ScenarioException) { }
                                npc = NpcAt(me, at);
                            }
                        }
                        if (npc is null) { errors.Add("no NPC in view at its cell"); unreachable = true; break; }
                        var t0 = Environment.TickCount64;
                        SigDump.Value = Environment.GetEnvironmentVariable("RO_DIFF_SIGS") == "2" ? new StringBuilder() : null;
                        var r = await TalkAsync(me, npc, path, v.Click ? [] : arrived, ct, texts: v.Texts);
                        if (SigDump.Value is { } dump) dumps.Add($"{v.Name} [{string.Join(",", r.Taken)}] {dump}");
                        State.Time("talk", t0);
                        await ServerVarsBackAsync(me, v, ct);
                        if (path.Count == 0)
                        {
                            firstSig[v.Name] = r.Signature;
                            if (v.Group is not null && v.Ref is not null && firstSig.TryGetValue(v.Ref, out var refSig))
                            {
                                var gg = groups.GetValueOrDefault(v.Group);
                                groups[v.Group] = refSig == r.Signature ? (gg.Same + 1, gg.Diff) : (gg.Same, gg.Diff + 1);
                            }
                        }
                        talks.Add($"{v.Name} [{string.Join(",", r.Taken)}] {r.Signature:x16}");
                        var isNew = shown.Add(r.Signature);
                        if (isNew) budget = Math.Min(budget + 1, Math.Max(budget, MaxVariantPaths));
                        if (r.Warped) warps++;
                        inputs += r.Inputs;
                        if (r.Menu > 0) menus++;
                        if (r.Taken.Count < o.Depth || (isNew && r.Taken.Count < Math.Max(o.Depth, MaxNewDepth)))
                        {
                            foreach (var more in r.More) queue.Enqueue(more);
                            for (var i = 1; i <= Math.Min(r.Menu, 254); i++) queue.Enqueue([.. r.Taken, i]);
                        }
                    }
                    catch (Exception e) when (e is ScenarioException or InvalidDataException or ProtocolException or IOException or EndOfStreamException)
                    {
                        errors.Add($"{v.Name} [{string.Join(",", path)}] {e.Message}");
                        if (!await RecoverAsync(s, errors, ct)) break;
                    }
                }
            }
            if (showed && s.Me is { } who)
            {
                // the NPC back as the scripts left it (the server keeps it shown otherwise: db_restore does not touch NPCs)
                try { await SeedAsync(who, new Variant("hide", [$"@hidenpc {t.Unique}"]), errors, ct); }
                catch (Exception e) when (e is ScenarioException or IOException or InvalidDataException) { }
            }
            if (Environment.GetEnvironmentVariable("RO_DIFF_SIGS") == "2")
                Console.WriteLine(JsonSerializer.Serialize(new { npc = t.Name, map = t.Map, x = t.X, y = t.Y, variants, skipped, paths, menus, inputs, warps, errors = errors.Take(8), talks, dumps }));
            else if (Environment.GetEnvironmentVariable("RO_DIFF_SIGS") == "1")
                Console.WriteLine(JsonSerializer.Serialize(new { npc = t.Name, map = t.Map, x = t.X, y = t.Y, variants, skipped, paths, menus, inputs, warps, errors = errors.Take(8), talks }));
            else
                Console.WriteLine(JsonSerializer.Serialize(new { npc = t.Name, map = t.Map, x = t.X, y = t.Y, variants, skipped, paths, menus, inputs, warps, errors = errors.Take(8) }));
        }
        // leave the database and the clock as they were found: the next crawler on this server (npc_coverage.py runs
        // one per batch of NPCs) snapshots it again as its "crawl_base"
        if (o.Mcp is not null) await s.LeaveAsync();
        return s.Me;
    }

    /// <summary>
    /// Sets the server variables ($name, not $@name) the variant set back to 0: db_restore puts back the mapreg table,
    /// not the values the server holds in memory, and the next NPCs on this server would see them.
    /// </summary>
    private static async Task ServerVarsBackAsync(Player me, Variant v, CancellationToken ct)
    {
        foreach (var c in v.Commands)
            if (c.StartsWith("@set $", StringComparison.Ordinal) && !c.StartsWith("@set $@", StringComparison.Ordinal)
                && c.Split(' ') is [_, var name, ..])
                await SeedAsync(me, new Variant("server variables back", [$"@set {name} 0"]), [], ct);
    }

    /// <summary>After an error: with db_restore the next path logs in anyway; without it, a session that does not answer is replaced.</summary>
    private static async Task<bool> RecoverAsync(State s, List<string> errors, CancellationToken ct)
    {
        if (s.Reconnects >= MaxReconnects) return false;
        s.Reconnects++;
        if (s.Me is not null)
        {
            await s.Me.DisposeAsync(); // no quit: the session may be stuck
            s.Me = null;
        }
        await Task.Delay(1500, ct);
        errors.Add("logged in again");
        return true;
    }
}
