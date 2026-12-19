// ro_diff: the scenario player of the cross-server diff tests
// (docs/2-dev/22-server/227-csharp-server-prd.md §9.2, gate G5; steps in docs/4-status/43-testing/439-ro-server-local-gates.md).
//
//   ro_diff play SCENARIO [--host 127.0.0.1] [--port 7000] [--user tester4] [--password tester] [--char NAME]
//                [--npc NAME --choices 1,2]       (scenario "npc": click the NPC of that name, answer the menus)
//                [--seconds 20]                   (scenario "hold": stay online that long, for the server MCP checks of G4)
//                [--say "@cmd;@cmd" --attack MOBID --throw ITEMID]  (scenario "gm": live checks)
//                [--say "@cmd;hex:...;wait:MS;talk:NAME:1,2"]  (scenario "steps": scripted live comparisons)
//       Logs in through the given login port (normally ro_proxy's, so the run is recorded), plays the scenario
//       and quits. Progress on stderr; one JSON line on stdout: {"scenario","ok","error","notes","aid","cid"}.
//       Exit 0 when the scenario finished, 1 when it did not.
//   ro_diff economy --users A,B [--password PW] [--port P] [--item 501] [--seconds 600] [--seed N] [--steps trade,storage,vend,mail,walk]
//       [--kill-in trade|storage|vend|mail-send|mail-take --kill-round N --mcp-info FILE]
//       Two characters trade an item back and forth, store, vend, mail and walk until the time is up or the server dies
//       (tools/gate/crash_test.py, Economy.cs). One JSON line per finished step on stdout.
//   ro_diff crawl --user U --targets FILE [--depth 3] [--max-paths 20] [--seconds 1800] [--mcp-info FILE] [--female-user F] [--vars]
//       The dialog crawler of PRD §9.4 V4 (Crawl.cs, tools/gate/npc_coverage.py).
//   ro_diff walk --user U --walks FILE [--seconds 1800] [--mcp-info FILE] [--female-user F] [--vars] [--fresh-rand]
//       Scripted quest walkthroughs for the same coverage (Walk.cs, tools/gate/npc_walks/).
//   ro_diff list
//       The scenario names.
//
// The rest of the test (fixture, proxy, both servers, the L1 comparison with protocol/diff_rules.yaml) is
// diff_run.py next to this file.
using System.Text.Json;
using RoServer.Diff;
using RoServer.Protocol;
using RoServer.Tooling;

var cli = new CliArgs(args);

var verb = args.Length > 0 ? args[0] : "list";
if (verb == "list")
{
    foreach (var s in Scenarios.All) Console.WriteLine(s);
    return 0;
}
if (verb == "economy")
{
    // tools/gate/crash_test.py: ro_diff economy --users A,B [--password PW] [--port P] [--item 501] [--seconds 600] [--seed N]
    var users = cli.Get("--users", "").Split(',', StringSplitOptions.RemoveEmptyEntries);
    if (users.Length != 2) { Console.Error.WriteLine("economy: --users A,B"); return 2; }
    var table = PacketLengths.Load(cli.LengthsFile());
    using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(int.Parse(cli.Get("--seconds", "600")) + 120));
    await using var pa = new Player(table, Console.Error);
    await using var pb = new Player(table, Console.Error);
    try
    {
        var port = int.Parse(cli.Get("--port", "7000"));
        await pa.EnterAsync(cli.Get("--host", "127.0.0.1"), port, users[0], cli.Get("--password", "secret"), null, cancel.Token);
        await pb.EnterAsync(cli.Get("--host", "127.0.0.1"), port, users[1], cli.Get("--password", "secret"), null, cancel.Token);
    }
    catch (Exception e) when (e is ScenarioException or IOException or System.Net.Sockets.SocketException or EndOfStreamException or OperationCanceledException)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { step = "end", stop = $"enter: {e.GetType().Name}: {e.Message}" }));
        return 1;
    }
    var steps = cli.Get("--steps", string.Join(',', Economy.AllSteps)).Split(',', StringSplitOptions.RemoveEmptyEntries);
    using var killMcp = cli.Get("--kill-in", "") != "" ? McpJsonRpcClient.FromInfoFile(cli.Get("--mcp-info", ""), TimeSpan.FromSeconds(120)) : null;
    var kill = killMcp is null ? null : new Economy.KillPlan(cli.Get("--kill-in", ""), int.Parse(cli.Get("--kill-round", "0")), killMcp);
    return await Economy.RunAsync(pa, pb, uint.Parse(cli.Get("--item", "501")), int.Parse(cli.Get("--seconds", "600")), int.Parse(cli.Get("--seed", "1")), cancel.Token, steps, kill);
}
if (verb == "crawl")
{
    // tools/gate/npc_coverage.py (PRD §9.4 V4): ro_diff crawl --user U --targets FILE [--depth 3] [--max-paths 20]
    //   [--seconds 1800] [--mcp-info FILE] [--female-user U]; FILE has one NPC a line:
    //   map<TAB>x<TAB>y<TAB>name[<TAB>variants[<TAB>flags[<TAB>unique name to move[<TAB>unique name]]]], the variants a JSON list of
    //   {"name", "commands": [GM command, ...], "paths", ...} (Crawl.Variant), flags "touch" for an NPC with an OnTouch
    //   area, "touch area=XS,YS" with its span, and the last field the unique name of an NPC out of reach that @npcmove
    //   brings near (Crawl.Target.Move), then the NPC's unique name (@shownpc when it is not in view, Crawl.Target.Unique).
    //   One JSON line per NPC (Crawl.cs).
    var table = PacketLengths.Load(cli.LengthsFile());
    static (int, int)? Area(string flags) =>
        flags.Split(' ').FirstOrDefault(f => f.StartsWith("area=", StringComparison.Ordinal)) is { } a
        && a[5..].Split(',') is [var xs, var ys] ? (int.Parse(xs), int.Parse(ys)) : null;
    var targets = File.ReadAllLines(cli.Get("--targets", "")).Select(l => l.Split('\t')).Where(f => f.Length >= 4)
        .Select(f => new Crawl.Target(f[0], int.Parse(f[1]), int.Parse(f[2]), f[3], f.Length > 4 && f[4].Length > 0
            ? JsonSerializer.Deserialize<List<Crawl.Variant>>(f[4], new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? []
            : [], f.Length > 5 && f[5].Split(' ').Contains("touch"), f.Length > 5 ? Area(f[5]) : null,
            f.Length > 6 && f[6].Length > 0 ? f[6] : null, f.Length > 7 && f[7].Length > 0 ? f[7] : null)).ToList();
    using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(int.Parse(cli.Get("--seconds", "1800"))));
    var mcpInfo = cli.Get("--mcp-info", "");
    using var mcp = mcpInfo.Length > 0 ? McpJsonRpcClient.FromInfoFile(mcpInfo, TimeSpan.FromSeconds(120)) : null;
    try
    {
        async Task<Player> Connect(CancellationToken ct)
        {
            var p = new Player(table, TextWriter.Null) { EnterQuietMs = 150 };
            await p.EnterAsync(cli.Get("--host", "127.0.0.1"), int.Parse(cli.Get("--port", "7000")), cli.Get("--user", "tester4"), cli.Get("--password", "tester"), null, ct);
            return p;
        }
        var options = new Crawl.Options(int.Parse(cli.Get("--depth", "3")), int.Parse(cli.Get("--max-paths", "20")), mcp, PartyUsers(), Helper,
            FemaleUser(), cli.Has("--vars"));
        var crawler = await Crawl.RunAsync(Connect, targets, options, cancel.Token);
        if (crawler is not null)
        {
            await crawler.QuitAsync(CancellationToken.None);
            await crawler.DisposeAsync();
        }
    }
    catch (Exception e) when (e is ScenarioException or IOException or System.Net.Sockets.SocketException or EndOfStreamException
                                   or OperationCanceledException or InvalidDataException or HttpRequestException)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { stop = $"{e.GetType().Name}: {e.Message}" }));
        return 1;
    }
    return 0;
}
if (verb == "walk")
{
    // tools/gate/npc_coverage.py --walks: ro_diff walk --user U --walks FILE [--seconds 1800] [--mcp-info FILE]; FILE is
    // a list of scripted quest walkthroughs (Walk.cs). One JSON line per walk; RO_DIFF_TRACE=1 logs the packets to stderr.
    var table = PacketLengths.Load(cli.LengthsFile());
    var walks = Walk.Load(cli.Get("--walks", ""));
    using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(int.Parse(cli.Get("--seconds", "1800"))));
    var mcpInfo = cli.Get("--mcp-info", "");
    using var mcp = mcpInfo.Length > 0 ? McpJsonRpcClient.FromInfoFile(mcpInfo, TimeSpan.FromSeconds(120)) : null;
    try
    {
        async Task<Player> Connect(CancellationToken ct)
        {
            var p = new Player(table, Environment.GetEnvironmentVariable("RO_DIFF_TRACE") is "1" ? Console.Error : TextWriter.Null) { EnterQuietMs = 150 };
            await p.EnterAsync(cli.Get("--host", "127.0.0.1"), int.Parse(cli.Get("--port", "7000")), cli.Get("--user", "tester4"), cli.Get("--password", "tester"), null, ct);
            return p;
        }
        var last = await Walk.RunAsync(Connect, walks, mcp, cancel.Token, PartyUsers(), Helper, FemaleUser(), cli.Has("--vars"),
            cli.Get("--crowd-users", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), cli.Has("--fresh-rand"));
        if (last is not null)
        {
            await last.QuitAsync(CancellationToken.None);
            await last.DisposeAsync();
        }
    }
    catch (Exception e) when (e is ScenarioException or IOException or System.Net.Sockets.SocketException or EndOfStreamException
                                   or OperationCanceledException or InvalidDataException or HttpRequestException or JsonException)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { stop = $"{e.GetType().Name}: {e.Message}" }));
        return 1;
    }
    return 0;
}
// --party-users A,B (crawl, walk): the characters (one account each, --password) the crawler invites into its party for
// the "crawl_party" snapshot (Crawl.cs)
IReadOnlyList<string> PartyUsers() => cli.Get("--party-users", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
// --crowd-users A,B (walk): characters (GM group 0, --password) a step's "crowd" logs in next to the NPC (Walk.cs)
// --female-user U (crawl, walk): the account of a female character (GM group 99, --password) for variants and walks
// that need one (Crawl.Variant.Female, a walk's "female")
string? FemaleUser() => cli.Get("--female-user", "") is { Length: > 0 } u ? u : null;
// --vars (crawl, walk; with --mcp-info): the NPC and $@ variables are put back with the database (vars_snapshot /
// vars_restore), so a path does not start from what the paths before it left there

async Task<Player> Helper(string user, CancellationToken ct)
{
    var p = new Player(PacketLengths.Load(cli.LengthsFile()), TextWriter.Null) { EnterQuietMs = 150 };
    await p.EnterAsync(cli.Get("--host", "127.0.0.1"), int.Parse(cli.Get("--port", "7000")), user, cli.Get("--password", "tester"), null, ct);
    return p;
}

if (verb != "play" || args.Length < 2)
{
    Console.Error.WriteLine("usage: ro_diff play SCENARIO [--host H] [--port P] [--user U] [--password PW] [--char NAME] | ro_diff list");
    return 2;
}

var scenario = args[1];
var lengths = PacketLengths.Load(cli.LengthsFile());
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(180, int.Parse(cli.Get("--seconds", "20")) + 120)));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
await using var me = new Player(lengths, Console.Error);
string? error = null;
try
{
    await me.EnterAsync(cli.Get("--host", "127.0.0.1"), int.Parse(cli.Get("--port", "7000")), cli.Get("--user", "tester4"), cli.Get("--password", "tester"),
        cli.Has("--char") ? cli.Get("--char", "") : null, stop.Token);
    var choices = cli.Get("--choices", "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(byte.Parse).ToArray();
    await Scenarios.RunAsync(scenario, me, stop.Token, cli.Has("--npc") ? cli.Get("--npc", "") : null, choices, int.Parse(cli.Get("--seconds", "20")),
        cli.Get("--say", "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), short.Parse(cli.Get("--attack", "0")),
        uint.Parse(cli.Get("--throw", "0")));
    await me.QuitAsync(stop.Token);
}
catch (Exception e) when (e is ScenarioException or EndOfStreamException or IOException or System.Net.Sockets.SocketException or OperationCanceledException or InvalidDataException)
{
    error = $"{e.GetType().Name}: {e.Message}";
    Console.Error.WriteLine($"FAILED: {error}");
}
Console.WriteLine(JsonSerializer.Serialize(new { scenario, ok = error is null, error, notes = me.Notes, aid = me.Aid, cid = me.Cid }));
return error is null ? 0 : 1;
