// The load bot (tools/RoServer.Bot, PRD §3.2 #14) against the test server: a few
// bots log in, make a novice, @warp to a field and play; the server's map_loop
// tool is read over MCP the way ro_bot reads it. The real load runs (50, 100,
// 200 bots) are done by hand: docs/2-dev/22-server/227-csharp-server-prd.md §3.2 #14.
using RoServer.Bot;
using BotClient = RoServer.Bot.Bot;
using RoServer.Core.World;
using RoServer.Modules.Mcp;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class BotTests(ServerFixture f)
{
    [Fact]
    public async Task BotsEnterWarpPlayAndTheMapLoopIsReadOverMcp()
    {
        var prefix = "lb" + Guid.NewGuid().ToString("N")[..6];
        for (var i = 1; i <= 3; i++)
            await f.Server.Accounts.CreateAsync($"{prefix}{i}", "secret", 'M', f.Config.PasswordIterations, groupId: 99);

        var info = Path.Combine(Path.GetTempPath(), $"ro_server_mcp_{Guid.NewGuid():N}.json");
        using var log = new McpEventLog(f.Server.Api.Events);
        var tools = new McpTools(f.Server.Api, f.Server.Gm, log, mapLoop: reset => MapLoopStats.Report(f.Server.World.LoadedMaps, reset));
        await using var host = await McpServerHost.StartAsync(tools, 0, info);
        try
        {
            using var metrics = ServerMetrics.FromInfoFile(info)!;
            var stats = new Latency();
            // a fixed cell far from every portal: without one @warp picks a random cell, and a bot that lands beside a
            // portal walks through it, one map change too many (2026-12-20; 3 of 6 runs when started beside izlude's)
            var options = new BotOptions("127.0.0.1", f.Config.LoginPort, "secret", "prt_fild08 200 200", ActionMs: 300,
                PendingTimeoutMs: 3000, Gm: true, Seed: 7);
            var lengths = PacketLengths.Load(f.LengthsFile);
            var bots = Enumerable.Range(1, 3).Select(i => new BotClient(i, $"{prefix}{i}", options, lengths, stats)).ToList();
            using var stop = new CancellationTokenSource();
            var runs = bots.Select(b => Task.Run(() => b.RunAsync(stop.Token))).ToList();
            System.Text.Json.Nodes.JsonArray loop;
            try
            {
                await TestWait.Until(() => bots.All(b => b.Stage is BotStage.InGame or BotStage.Failed), TimeSpan.FromMilliseconds(20000));
                Assert.All(bots, b => Assert.True(b.Stage == BotStage.InGame, $"bot {b.Index}: {b.Stage} {b.Error}"));
                await metrics.MapLoopAsync(reset: true);
                await Task.Delay(3000);
                loop = await metrics.MapLoopAsync(reset: false);
            }
            finally
            {
                // also when an assert above failed: bots left playing on prt_fild08 fight the monsters CombatTests uses
                stop.Cancel();
                await Task.WhenAll(runs);
            }

            Assert.Equal(3, stats.Counter("chars_created"));
            // one @warp each; a bot whose ZC_NPCACK_MAPMOVE took longer than its 5 s wait sends @warp again and both
            // land (a loaded machine, verify-final-1 2026-12-18: 4), so each retry may add one
            var retries = stats.Counter("warp_retries");
            Assert.InRange(stats.Counter("map_changes"), 3, 3 + retries);
            Assert.True(stats.Counter("answered_move") + stats.Counter("answered_chat") > 0, string.Join(", ", stats.Counters));
            var field = Assert.Single(loop, m => (string?)m!["map"] == "prt_fild08");
            Assert.True((long)field!["pumps"]! > 0);
            Assert.True((double)field["p95Ms"]! >= 0);
        }
        finally { File.Delete(info); }
    }
}
