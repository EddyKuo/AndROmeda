// ro_server: login, char and map in one process (docs/2-dev/22-server/227-csharp-server-prd.md).
//
//   ro_server [--config FILE] [--mcp]          run the three servers (and the server MCP, PRD §11.1)
//   ro_server ... --content-reload             reload the C# content and the plugins when their files change (PRD §3.2 #31)
//   ro_server --migrate                        apply db/migrations and exit
//   ro_server --add-account USER PASS M|F [GROUP]
//   ro_server --add-char USER NAME [MAP X Y]   novice like server/sql/03-test-account.sql
//   ro_server --add-accounts PREFIX COUNT PASS [GROUP] [ITERATIONS]
//                                              PREFIX1..PREFIXCOUNT for the load bot (tools/RoServer.Bot);
//                                              existing ones are skipped
//   ro_server --script-check [--script-mode dev|strict] [--json FILE]
//                                              parse every NPC file, print the V1 report (PRD §9.4) and exit;
//                                              strict exits 1 when an NPC uses a command without an adapter
//   ro_server --script-disasm OUTDIR [--rathena-log FILE] [--digest FILE]
//                                              V2 (PRD §9.4): write our disassembly of every script/function;
//                                              with a DEBUG_DISASM map-server log also compare (exit 1 on
//                                              differences) and optionally write the digest fixture
using RoServer.Bootstrap;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Modules.Gm;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;

string? Arg(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

var config = ServerConfig.Load(Arg("--config"));
if (args.Contains("--content-reload")) config.ContentHotReload = config.Plugins.HotReload = true; // PRD §3.2 #31, development only
if (args.Contains("--script-check"))
{
    var mode = GameServer.ParseScriptMode(Arg("--script-mode") ?? "dev");
    var report = RoServer.Scripting.ScriptCheck.Run(config.Resolve(config.RathenaPath), config.Resolve("data/import"), mode);
    Console.WriteLine($"script check ({report.Mode}): {(report.Passed ? "passed" : "FAILED")}");
    Console.WriteLine($"files {report.FilesParsed}/{report.FileCount} parsed, {report.ScriptErrors} script errors; parse {report.ParseSeconds}s, environment {report.EnvironmentSeconds}s");
    Console.WriteLine($"done loading: {report.DoneLoading.Npcs} NPCs ({report.DoneLoading.Warps} warps, {report.DoneLoading.Shops} shops, {report.DoneLoading.Scripts} scripts), {report.DoneLoading.SpawnSets} spawn sets");
    Console.WriteLine($"commands used {report.CommandsUsed} (adapted {report.CommandsUsedAdapted}), registered {report.CommandsRegistered} (adapted {report.CommandsAdapted})");
    Console.WriteLine($"script NPCs {report.NpcsChecked}: {report.NpcsChecked - report.NpcsDisabled} enabled, {report.NpcsDisabled} disabled");
    foreach (var c in report.Commands.Where(c => !c.Adapted).Take(20)) Console.WriteLine($"  not adapted: {c.Name} ({c.Uses} uses)");
    foreach (var f in report.Files.Where(f => !f.Parsed)) Console.WriteLine($"  not parsed: {f.Path}");
    if (Arg("--json") is { } json)
    {
        File.WriteAllText(json, report.ToJson());
        Console.WriteLine($"report: {Path.GetFullPath(json)}");
    }
    return report.Passed ? 0 : 1;
}

if (Arg("--script-disasm") is { } disasmOut)
{
    var cmp = RoServer.Scripting.ScriptDisassemblyDump.Run(config.Resolve(config.RathenaPath), disasmOut, Arg("--rathena-log"), Arg("--digest"), Console.Out);
    return cmp is null || cmp.Identical ? 0 : 1;
}

var db = new Db(config.Database);
foreach (var name in db.Migrate()) Console.WriteLine($"migration applied: {name}");
if (args.Contains("--migrate")) return 0;

var accounts = new AccountStore(db);
var add = Array.IndexOf(args, "--add-account");
if (add >= 0)
{
    if (args.Length < add + 4) { Console.Error.WriteLine("--add-account USER PASS M|F [GROUP]"); return 2; }
    var group = args.Length > add + 4 && int.TryParse(args[add + 4], out var g) ? g : 0;
    var aid = await accounts.CreateAsync(args[add + 1], args[add + 2], char.ToUpperInvariant(args[add + 3][0]), config.PasswordIterations, group);
    Console.WriteLine($"account {args[add + 1]} created: {aid}");
    return 0;
}

var addMany = Array.IndexOf(args, "--add-accounts");
if (addMany >= 0)
{
    if (args.Length < addMany + 4 || !int.TryParse(args[addMany + 2], out var count))
    {
        Console.Error.WriteLine("--add-accounts PREFIX COUNT PASS [GROUP] [ITERATIONS]");
        return 2;
    }
    var group = args.Length > addMany + 4 && int.TryParse(args[addMany + 4], out var g) ? g : 0;
    var iterations = args.Length > addMany + 5 && int.TryParse(args[addMany + 5], out var it) ? it : config.PasswordIterations;
    int made = 0, skipped = 0;
    for (var i = 1; i <= count; i++)
    {
        var user = $"{args[addMany + 1]}{i}";
        if (await accounts.FindAsync(user) is not null) { skipped++; continue; }
        await accounts.CreateAsync(user, args[addMany + 3], 'M', iterations, group);
        made++;
    }
    Console.WriteLine($"accounts {args[addMany + 1]}1..{count}: {made} created, {skipped} already there (group {group}, {iterations} iterations)");
    return 0;
}

var addChar = Array.IndexOf(args, "--add-char");
if (addChar >= 0)
{
    var account = await accounts.FindAsync(args[addChar + 1]) ?? throw new InvalidOperationException("no such account");
    var store = new CharStore(db);
    var existing = await store.ListAsync(account.AccountId);
    var map = args.Length > addChar + 5 ? args[addChar + 3] : config.StartMap;
    var x = (short)(args.Length > addChar + 5 ? int.Parse(args[addChar + 4]) : config.StartX);
    var y = (short)(args.Length > addChar + 5 ? int.Parse(args[addChar + 5]) : config.StartY);
    var row = new CharacterRow
    {
        AccountId = account.AccountId, CharNum = (short)Enumerable.Range(0, config.MaxCharacters).First(n => existing.All(c => c.CharNum != n)),
        Name = args[addChar + 2], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
        MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
        LastMap = map, LastX = x, LastY = y, SaveMap = map, SaveX = x, SaveY = y, Sex = account.Sex == "F" ? "F" : "M",
    };
    var cid = await store.CreateAsync(row, [new StartItem(1201, 1, 2), new StartItem(2301, 1, 16)]);
    Console.WriteLine($"character {row.Name} created: {cid}");
    return 0;
}

var started = System.Diagnostics.Stopwatch.StartNew();
// The map actors run on the thread pool and write the economy tables synchronously (PRD §3.2 #7, EconomyCommit), so
// a burst of logins and logouts blocks pool threads. With the default minimum (one per core) the pool then adds
// threads about one per 0.5 s and every await queues behind it: G6 with 500 bots had enter p95 of 12 s (2026-12-12).
const int MinPoolThreads = 64;
ThreadPool.GetMinThreads(out var minWorkers, out var minIo);
ThreadPool.SetMinThreads(Math.Max(minWorkers, MinPoolThreads), minIo);
var data = GameData.Load(new RathenaPaths(config.Resolve(config.RathenaPath), config.Resolve("data/import")));
Console.WriteLine($"data: {data.Items.Count} items, {data.Maps.Count} maps in {started.ElapsedMilliseconds} ms");
// L1 modules around the server (code review §5 Wave 3): the ones conf/ro_server.json (and --mcp) turn on, found by
// ModuleLoader; created before the server, so the MCP's log_tail has the console lines from the NPC load on. A build
// with -p:EnableMcp=false has no MCP module and says so.
var modules = ModuleLoader.Create(config, config.EnabledModules(args.Contains("--mcp")), Console.Error.WriteLine);
var server = await GameServer.CreateAsync(config, data, new PostgresPersistence(db), GmModule.Create, ServerNetwork.Create);
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    foreach (var module in modules) await module.StartAsync(server, stop.Token);
    await server.RunAsync(stop.Token);
}
finally
{
    foreach (var module in modules) await module.DisposeAsync();
}
return 0;

