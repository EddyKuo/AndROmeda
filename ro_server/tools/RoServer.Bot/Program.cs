// Load-test bot (docs/2-dev/22-server/227-csharp-server-prd.md §3.2 #14, §8 容量): N
// headless players against one ro_server, then a report of how many got in,
// the server's map loop p95 and the packet round trips the bots saw.
//
//   ro_bot [--host 127.0.0.1] [--port 7900] [--bots 50] [--prefix bot] [--first 1] [--password secret]
//          [--ramp-ms 50] [--duration 60] [--action-ms 1000] [--warp prt_fild08 | --no-warp] [--no-gm]
//          [--mcp-info ../build/ro_server_mcp.json] [--json FILE] [--lengths FILE] [--seed 1]
//          [--chaos-seconds 0 [--disconnect-pct 2] [--warpkill-pct 2] [--storms 1] [--settle-seconds 90]]
//          [--sample-seconds 5] [--bg-queue NAME [--bg-setup "@jobchange 1;@baselevelup 79"]]
//
// Accounts PREFIX{first}..PREFIX{first+bots-1} must exist; make them with
//   ro_server --add-accounts bot 200 secret 99 10000
// (group 99 so @warp and @alive work; 10000 PBKDF2 iterations so 200 logins do
// not turn the test into a password-hashing benchmark). A bot whose account has
// no character makes a novice (CH_MAKE_CHAR). With --warp the bots go to that
// field with @warp; without, they stay where their character is.
//
// Phases: ramp (one bot every --ramp-ms; waits until every bot is in or failed,
// at most 120 s), then the server's map_loop window is reset and the bots play
// for --duration seconds; round trips are recorded only in that window. The map
// loop numbers come from the server MCP (start ro_server with --mcp); without
// it the report says so. The server's working set is sampled every --sample-seconds
// from then on (memory growth). With --chaos-seconds a chaos phase follows (PRD §10
// layer 7, Bot.cs Chaos): random disconnects, @warp with the connection dropped
// during the map change, and --storms relog storms where every bot drops at once.
// Then chaos stops and the bots get --settle-seconds to be back in game; the
// server's list_sessions must then count every bot once.
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using RoServer.Bot;
using RoServer.Protocol;
using RoServer.Tooling;

var cli = new CliArgs(args);

var count = int.Parse(cli.Get("--bots", "50"));
var prefix = cli.Get("--prefix", "bot");
var first = int.Parse(cli.Get("--first", "1"));
var rampMs = int.Parse(cli.Get("--ramp-ms", "50"));
var duration = int.Parse(cli.Get("--duration", "60"));
var warp = cli.Has("--no-warp") ? null : cli.Get("--warp", "prt_fild08");
var options = new BotOptions(
    cli.Get("--host", "127.0.0.1"), int.Parse(cli.Get("--port", "7900")), cli.Get("--password", "secret"), warp,
    int.Parse(cli.Get("--action-ms", "1000")), PendingTimeoutMs: 3000, Gm: !cli.Has("--no-gm"), Seed: int.Parse(cli.Get("--seed", "1")),
    CharPort: int.Parse(cli.Get("--char-port", "0")), MapPort: int.Parse(cli.Get("--map-port", "0")),
    BgQueue: cli.Get("--bg-queue", "") is { Length: > 0 } bgName ? bgName : null, BgSetup: cli.Get("--bg-setup", ""));
var lengths = PacketLengths.Load(cli.LengthsFile());
using var metrics = ServerMetrics.FromInfoFile(cli.Get("--mcp-info", CliArgs.FindUp(Path.Combine("build", "ro_server_mcp.json"))));

var chaosSeconds = int.Parse(cli.Get("--chaos-seconds", "0"));
var chaos = new Chaos
{
    DisconnectChance = double.Parse(cli.Get("--disconnect-pct", "2"), System.Globalization.CultureInfo.InvariantCulture) / 100,
    WarpKillChance = double.Parse(cli.Get("--warpkill-pct", "2"), System.Globalization.CultureInfo.InvariantCulture) / 100,
};
var storms = int.Parse(cli.Get("--storms", "1"));
var settleSeconds = int.Parse(cli.Get("--settle-seconds", "90"));
var holdSeconds = int.Parse(cli.Get("--hold-seconds", "0")); // after "chaos done", stay in game (tools/gate/g6_load.py reads the live heap then)
var sampleSeconds = Math.Max(1, int.Parse(cli.Get("--sample-seconds", "5")));
var stats = new Latency { Recording = false };
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
Console.WriteLine($"{count} bots ({prefix}{first}..{prefix}{first + count - 1}) -> {options.Host}:{options.LoginPort}, warp {warp ?? "none"}, " +
                  $"ramp {rampMs} ms, play {duration} s, one action per {options.ActionMs} ms; server metrics: {(metrics is null ? "none (no MCP info file)" : "MCP map_loop")}");

var bots = Enumerable.Range(first, count).Select(i => new Bot(i, $"{prefix}{i}", options, lengths, stats, chaos)).ToList();
var runs = new List<Task>();
var clock = Stopwatch.StartNew();
foreach (var bot in bots)
{
    runs.Add(Task.Run(() => bot.RunAsync(stop.Token)));
    await Task.Delay(rampMs);
}
var rampDeadline = Stopwatch.StartNew();
while (bots.Any(b => b.Stage is not (BotStage.InGame or BotStage.Failed)) && rampDeadline.Elapsed < TimeSpan.FromSeconds(120) && !stop.IsCancellationRequested)
    await Task.Delay(250);
var rampSeconds = clock.Elapsed.TotalSeconds;
var inGame = bots.Count(b => b.Stage == BotStage.InGame);
Console.WriteLine($"ramp done in {rampSeconds:F1} s: {inGame}/{count} in game, {bots.Count(b => b.Stage == BotStage.Failed)} failed");

// Steady phase.
if (metrics is not null) await metrics.MapLoopAsync(reset: true);
var cpuBefore = metrics?.Process();
var memory = new List<object>(); // {t, mb} from the start of the play window
var watch = Stopwatch.StartNew();
using var sampling = new CancellationTokenSource();
var sampler = Task.Run(async () =>
{
    while (!sampling.IsCancellationRequested)
    {
        if (metrics?.Process() is { } m) lock (memory) memory.Add(new { t = Math.Round(watch.Elapsed.TotalSeconds, 1), mb = Math.Round(m.WorkingSetBytes / 1048576.0, 1) });
        try { await Task.Delay(TimeSpan.FromSeconds(sampleSeconds), sampling.Token); } catch (OperationCanceledException) { }
    }
});
stats.Recording = true;
var steady = Stopwatch.StartNew();
try { await Task.Delay(TimeSpan.FromSeconds(duration), stop.Token); }
catch (OperationCanceledException) { }
stats.Recording = false;
var steadySeconds = steady.Elapsed.TotalSeconds;
var stillIn = bots.Count(b => b.Stage == BotStage.InGame);
var (loop, loopError) = await ReadLoopAsync(metrics);
var cpuAfter = metrics?.Process();
if (holdSeconds > 0 && chaosSeconds > 0)
{
    Console.WriteLine($"load done: {stillIn}/{count} in game, holding {holdSeconds} s");
    await Task.Delay(TimeSpan.FromSeconds(holdSeconds));
}

// Chaos phase.
JsonArray? chaosLoop = null;
string? chaosLoopError = null;
int? settledIn = null, sessions = null;
double settleTook = 0;
if (chaosSeconds > 0 && !stop.IsCancellationRequested)
{
    if (metrics is not null) await ReadLoopAsync(metrics, reset: true);
    Console.WriteLine($"chaos for {chaosSeconds} s: disconnect {chaos.DisconnectChance:P1} and warpkill {chaos.WarpKillChance:P1} per action, {storms} relog storm(s)");
    chaos.On = true;
    var chaosWatch = Stopwatch.StartNew();
    for (var s = 1; s <= storms; s++)
    {
        var at = TimeSpan.FromSeconds(chaosSeconds * s / (double)(storms + 1));
        try { await Task.Delay(at - chaosWatch.Elapsed > TimeSpan.Zero ? at - chaosWatch.Elapsed : TimeSpan.Zero, stop.Token); } catch (OperationCanceledException) { }
        chaos.TriggerStorm();
        stats.Count("storms");
    }
    var rest = TimeSpan.FromSeconds(chaosSeconds) - chaosWatch.Elapsed;
    try { if (rest > TimeSpan.Zero) await Task.Delay(rest, stop.Token); } catch (OperationCanceledException) { }
    chaos.On = false;
    (chaosLoop, chaosLoopError) = await ReadLoopAsync(metrics);
    var settle = Stopwatch.StartNew();
    while (bots.Any(b => b.Stage is not (BotStage.InGame or BotStage.Failed)) && settle.Elapsed < TimeSpan.FromSeconds(settleSeconds) && !stop.IsCancellationRequested)
        await Task.Delay(250);
    settleTook = settle.Elapsed.TotalSeconds;
    settledIn = bots.Count(b => b.Stage == BotStage.InGame);
    if (metrics is not null)
    {
        await Task.Delay(2000); // the last relogs' old sessions go
        try { sessions = await metrics.SessionCountAsync(); }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or InvalidDataException or TaskCanceledException) { chaosLoopError ??= e.Message; }
    }
    Console.WriteLine($"chaos done: {bots.Sum(b => b.Drops)} drops; {settledIn}/{count} back in game after {settleTook:F1} s; server sessions {sessions?.ToString() ?? "not read"}");
    Console.Out.Flush();
    if (holdSeconds > 0) await Task.Delay(TimeSpan.FromSeconds(holdSeconds));
}
sampling.Cancel();
await sampler;
stop.Cancel();
await Task.WhenAll(runs);

// Report.
Console.WriteLine();
Console.WriteLine($"connect: {inGame}/{count} reached the map ({100.0 * inGame / count:F1}%), {stillIn} still in after {steadySeconds:F0} s");
foreach (var group in bots.Where(b => b.Error is not null).GroupBy(b => b.Error![..Math.Min(b.Error!.Length, 120)]).Take(10))
    Console.WriteLine($"  {group.Count()} x {group.Key}");
Console.WriteLine("round trips (ms)        count      p50      p95      p99      max     mean");
foreach (var s in stats.Summaries())
    Console.WriteLine($"  {s.Kind,-20} {s.Count,7} {s.P50Ms,8} {s.P95Ms,8} {s.P99Ms,8} {s.MaxMs,8} {s.MeanMs,8}");
var counters = stats.Counters;
Console.WriteLine("counters: " + string.Join(", ", counters.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key} {kv.Value}")));
if (loop is not null)
{
    Console.WriteLine("server map loop (ms)    pumps     jobs      p50      p95      p99      max");
    foreach (var m in loop)
        Console.WriteLine($"  {(string?)m!["map"],-18} {(long)m["pumps"]!,8} {(long)m["jobs"]!,8} {(double)m["p50Ms"]!,8} {(double)m["p95Ms"]!,8} {(double)m["p99Ms"]!,8} {(double)m["maxMs"]!,8}");
    var worst = loop.Select(m => (double)m!["p95Ms"]!).DefaultIfEmpty(0).Max();
    if (chaosLoop is not null)
        Console.WriteLine($"chaos phase worst map p95 {chaosLoop.Select(m => (double)m!["p95Ms"]!).DefaultIfEmpty(0).Max()} ms, p99 {chaosLoop.Select(m => (double)m!["p99Ms"]!).DefaultIfEmpty(0).Max()} ms");
    Console.WriteLine($"worst map p95 {worst} ms (target <= 50 ms): {(worst <= 50 ? "met" : "NOT met")}");
}
else Console.WriteLine($"server map loop: not read ({loopError ?? "start ro_server with --mcp"})");
if (cpuBefore is { } a && cpuAfter is { } b)
    Console.WriteLine($"server process: {(b.CpuSeconds - a.CpuSeconds) / steadySeconds * 100:F0}% of one core over the play window, working set {b.WorkingSetBytes / 1048576} MB");

if (cli.Get("--json", "") is { Length: > 0 } jsonPath)
{
    var report = new
    {
        bots = count, in_game = inGame, still_in = stillIn, ramp_seconds = Math.Round(rampSeconds, 1), play_seconds = Math.Round(steadySeconds, 1),
        action_ms = options.ActionMs, warp,
        errors = bots.Where(b => b.Error is not null).Select(b => new { bot = b.Index, error = b.Error }),
        round_trips = stats.Summaries(), counters,
        map_loop = loop, map_loop_error = loopError,
        server_cpu_percent = cpuBefore is { } c0 && cpuAfter is { } c1 ? Math.Round((c1.CpuSeconds - c0.CpuSeconds) / steadySeconds * 100, 1) : (double?)null,
        server_working_set_mb = cpuAfter?.WorkingSetBytes / 1048576,
        memory_mb = memory,
        chaos = chaosSeconds <= 0 ? null : new
        {
            seconds = chaosSeconds, disconnect_chance = chaos.DisconnectChance, warpkill_chance = chaos.WarpKillChance, storms,
            drops = bots.Sum(b => b.Drops), settled_in_game = settledIn, settle_seconds = Math.Round(settleTook, 1), sessions,
            map_loop = chaosLoop, map_loop_error = chaosLoopError,
        },
    };
    File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"report: {Path.GetFullPath(jsonPath)}");
}
return inGame == count && stillIn == count && (chaosSeconds <= 0 || settledIn == count) ? 0 : 1;

static async Task<(JsonArray? Loop, string? Error)> ReadLoopAsync(ServerMetrics? metrics, bool reset = false)
{
    if (metrics is null) return (null, null);
    try { return (await metrics.MapLoopAsync(reset), null); }
    catch (Exception e) when (e is HttpRequestException or InvalidOperationException or InvalidDataException or TaskCanceledException) { return (null, e.Message); }
}
