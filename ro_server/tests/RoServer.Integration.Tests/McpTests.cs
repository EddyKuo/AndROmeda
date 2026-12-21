// Server MCP (PRD §11.1, M1-8, M2-7): the tools against the running server's Game
// API, the db_* tools on the test database, and one end-to-end call through the
// official MCP client over HTTP with a bearer token.
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using RoServer.Bootstrap;
using RoServer.GameApi;
using RoServer.Modules.Mcp;
using RoServer.Modules.Persistence;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class McpTests(ServerFixture f)
{
    private McpTools Tools(out McpEventLog log)
    {
        log = new McpEventLog(f.Server.Api.Events);
        return new McpTools(f.Server.Api, f.Server.Gm, log, new DbSnapshots(f.Db));
    }

    private static JsonElement Value(ToolResult r) => JsonSerializer.SerializeToElement(r.Value, McpTools.Json);

    private async Task<(TestClient Client, int CharId, string Name)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync();
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        return (c, (int)c.CharList!.Characters[0].Gid, c.Name!);
    }

    // R7-5: when writing the info file fails, the started app is stopped and disposed: its port can be taken again
    [Fact]
    public async Task AFailedStartDoesNotKeepTheAppOrItsPort()
    {
        var log = new McpEventLog(f.Server.Api.Events);
        using var _ = log;
        var tools = new McpTools(f.Server.Api, f.Server.Gm, log);
        var notADir = Path.GetTempFileName(); // a file where the info file's folder should be
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        try
        {
            await Assert.ThrowsAnyAsync<IOException>(() => McpServerHost.StartAsync(tools, port, Path.Combine(notADir, "mcp.json")));
            var again = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
            again.Start(); // before R7-5 the app kept listening here
            again.Stop();
        }
        finally { File.Delete(notADir); }
    }

    [Fact] // clock (PRD §11.1, part): batch 11 needed OnClock0001 (castle treasure) without waiting for midnight
    public void ClockMovesTheNpcWallClockForAdminsOnATestDatabase()
    {
        var log = new McpEventLog(f.Server.Api.Events);
        using var _ = log;
        var offset = TimeSpan.Zero;
        var tools = new McpTools(f.Server.Api, f.Server.Gm, log, new DbSnapshots(f.Db),
            wallClock: o => { offset = o; return new DateTime(2026, 1, 1).Add(o); });
        Assert.Equal(ResultCode.NotPermitted, tools.Clock(McpLevel.Control, 30).Code);
        Assert.Equal(ResultCode.InvalidArgument, tools.Clock(McpLevel.Admin, 8 * 24 * 60).Code);
        var r = tools.Clock(McpLevel.Admin, 90);
        Assert.Equal(ResultCode.Ok, r.Code);
        Assert.Equal("2026-01-01 01:30:00", r.Value);
        Assert.Equal(TimeSpan.FromMinutes(90), offset);
        Assert.Equal(ResultCode.NotPermitted, new McpTools(f.Server.Api, f.Server.Gm, log).Clock(McpLevel.Admin, 0).Code); // no db tools
    }

    [Fact] // rand_next (test tooling): only for an admin with the db tools on, and only on a server started with RO_SCRIPT_RAND
    public void RandNextIsRefusedWithoutAdminDbToolsOrRoScriptRand()
    {
        var tools = Tools(out var log);
        using var _ = log;
        Assert.Equal(ResultCode.NotPermitted, tools.RandNext(McpLevel.Control, "nobody", [1]).Code);
        Assert.Equal(ResultCode.NotPermitted, new McpTools(f.Server.Api, f.Server.Gm, log).RandNext(McpLevel.Admin, "nobody", [1]).Code); // no db tools
        if (!RoServer.Scripting.Rathena.ScriptRand.On) // the test server runs rAthena's rand: nothing is queued
            Assert.Equal(ResultCode.NotPermitted, tools.RandNext(McpLevel.Admin, "nobody", [1]).Code);
    }

    [Fact] // item_option (test tooling, local batch 35): a random option on a worn item, for an admin with the db tools on
    public async Task ItemOptionPutsARandomOptionOnAWornItem()
    {
        var tools = Tools(out var log);
        using var __ = log;
        var (c, _, name) = await EnterAsync();
        await using var _ = c;
        const int Armor = 7; // EQI_ARMOR: the start armor (2301) is worn
        Assert.Equal(ResultCode.NotPermitted, tools.ItemOption(McpLevel.Control, name, Armor, 0, 1, 10, 0).Code);
        Assert.Equal(ResultCode.NotPermitted, new McpTools(f.Server.Api, f.Server.Gm, log).ItemOption(McpLevel.Admin, name, Armor, 0, 1, 10, 0).Code); // no db tools
        var r = tools.ItemOption(McpLevel.Admin, name, Armor, 0, 1, 10, 0); // option 1: VAR_MAXHPAMOUNT
        Assert.Equal(ResultCode.Ok, r.Code);
        var slots = Assert.IsAssignableFrom<IReadOnlyList<RandomOptionValue>>(r.Value);
        Assert.Equal(new RandomOptionValue(1, 10, 0), slots[0]);
        Assert.Equal(slots, f.Server.Api.ItemUi.GetEquipOptions(new CallContext(Caller.System, f.Server.World.OnlineByName(name)!.CharId), Armor).Value);
        Assert.Equal(ResultCode.NotFound, tools.ItemOption(McpLevel.Admin, name, Armor, 0, 999999, 1, 0).Code); // not in item_randomopt_db
    }

    [Fact] // G6 live heap check (tools/gate/g6_load.py): reading is open, the forced collection is admin only
    public void GcHeapReadsTheLiveHeapAndOnlyAnAdminMayCollect()
    {
        var tools = Tools(out var log);
        using var _ = log;
        var read = tools.GcHeap(McpLevel.Observe, collect: false);
        Assert.Equal(ResultCode.Ok, read.Code);
        Assert.False(Value(read).GetProperty("collected").GetBoolean());
        Assert.Equal(ResultCode.NotPermitted, tools.GcHeap(McpLevel.Control, collect: true).Code);
        var before = GC.CollectionCount(2);
        var collected = Value(tools.GcHeap(McpLevel.Admin, collect: true));
        Assert.True(collected.GetProperty("collected").GetBoolean());
        Assert.True(GC.CollectionCount(2) > before);
        Assert.True(collected.GetProperty("liveMb").GetDouble() > 0);
        Assert.True(collected.GetProperty("gen2Collections").GetInt32() > before);
    }

    [Fact]
    public async Task AChineseNameFromAddCharShowsInGameAndInMcp()
    {
        // R6-5: --add-char (ToolCharacters) stores the name as the client's UTF-8 bytes like CharServer.OnMake; MCP finds
        // the player by the name as typed and answers with it as text
        var user = await f.NewEmptyAccountAsync();
        var account = (await f.Server.Accounts.FindAsync(user))!;
        var name = "測試" + Guid.NewGuid().ToString("N")[..6];
        Assert.NotNull(await ToolCharacters.AddAsync(f.Server.Chars, account, name, "prontera", 156, 191, f.Config.MaxCharacters));
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(name), c.CharList!.Characters[0].Name.TakeWhile(b => b != 0).ToArray());

        var tools = Tools(out var log);
        using var _ = log;
        var p = tools.GetPlayer(McpLevel.Observe, name);
        Assert.Equal(ResultCode.Ok, p.Code);
        Assert.Equal(name, Value(p).GetProperty("info").GetProperty("name").GetString());
        Assert.Equal(name, JsonDocument.Parse(McpTools.ToJson(p)).RootElement.GetProperty("value").GetProperty("info").GetProperty("name").GetString());
        Assert.Equal(ResultCode.Ok, tools.GetPlayer(McpLevel.Observe, c.Name!).Code); // the stored form still works

        // every slot taken: null, not an exception
        for (var i = 1; i < f.Config.MaxCharacters; i++)
            Assert.NotNull(await ToolCharacters.AddAsync(f.Server.Chars, account, $"r65{Guid.NewGuid():N}"[..20], "prontera", 156, 191, f.Config.MaxCharacters));
        Assert.Null(await ToolCharacters.AddAsync(f.Server.Chars, account, "r65full" + Guid.NewGuid().ToString("N")[..8], "prontera", 156, 191, f.Config.MaxCharacters));
    }

    [Fact]
    public async Task QueryToolsSeeTheLoggedInPlayer()
    {
        var tools = Tools(out var log);
        using var _ = log;
        var (c, cid, name) = await EnterAsync();
        await using var __ = c;
        var p = tools.GetPlayer(McpLevel.Observe, name);
        Assert.Equal(ResultCode.Ok, p.Code);
        var v = Value(p);
        Assert.Equal(cid, v.GetProperty("info").GetProperty("charId").GetInt32());
        Assert.Equal("prontera", v.GetProperty("info").GetProperty("position").GetProperty("map").GetString());
        Assert.Equal(3, v.GetProperty("items").GetArrayLength());
        Assert.Equal(ResultCode.Ok, tools.GetPlayer(McpLevel.Observe, cid.ToString()).Code);
        Assert.Equal(ResultCode.NotFound, tools.GetPlayer(McpLevel.Observe, "nobody_here").Code);
        Assert.Contains(Value(tools.ListSessions(McpLevel.Observe)).EnumerateArray(), e => e.GetProperty("charId").GetInt32() == cid);
        Assert.True(Value(tools.ServerInfo(McpLevel.Observe)).GetProperty("online").GetInt32() >= 1);
        var map = Value(tools.GetMap(McpLevel.Observe, "prontera"));
        Assert.True(map.GetProperty("loaded").GetBoolean());
        Assert.True(map.GetProperty("players").GetInt32() >= 1);
    }

    [Fact] // M2-3 / M2-7 scenario with MCP only: spawn, kill, events, levels
    public async Task ControlToolsAndEvents()
    {
        var tools = Tools(out var log);
        using var _ = log;
        var (c, cid, name) = await EnterAsync();
        await using var __ = c;

        // observe may not control
        Assert.Equal(ResultCode.NotPermitted, tools.GiveItem(McpLevel.Observe, name, "Jellopy", 1).Code);
        Assert.Equal(ResultCode.NotPermitted, tools.SpawnMonster(McpLevel.Observe, "prontera", "PORING", 150, 180, 1, null, null).Code);
        Assert.Equal(ResultCode.NotPermitted, (await tools.DbSnapshotAsync(McpLevel.Control, "x")).Code);

        Assert.Equal(ResultCode.Ok, tools.GiveItem(McpLevel.Control, name, "Jellopy", 3).Code);
        Assert.Contains(Value(tools.GetPlayer(McpLevel.Observe, name)).GetProperty("items").EnumerateArray(), i => i.GetProperty("itemId").GetInt32() == 909);
        var lv = tools.SetLevel(McpLevel.Control, name, 15, 7);
        Assert.Equal(ResultCode.Ok, lv.Code);
        Assert.Equal((15, 7), (Value(lv).GetProperty("baseLevel").GetInt32(), Value(lv).GetProperty("jobLevel").GetInt32()));
        Assert.Equal(ResultCode.Ok, tools.Heal(McpLevel.Control, name, -5, 0).Code);

        var spawned = tools.SpawnMonster(McpLevel.Control, "prontera", "PORING", -1, -1, 2, null, name);
        Assert.Equal(2, Value(spawned).GetArrayLength());
        Assert.Equal(2, Value(tools.GetMonsters(McpLevel.Observe, "prontera")).EnumerateArray().Count(m => m.GetProperty("oneTime").GetBoolean()));
        Assert.Equal(2, Value(tools.ClearMonsters(McpLevel.Control, "prontera", false)).GetInt32());

        // wait_event: a GM command through MCP kills the player; the event arrives after the cursor
        var cursor = (long)tools.EventCursor(McpLevel.Observe).Value!;
        var waiting = tools.WaitEventAsync(McpLevel.Observe, cursor, ["Player.Died"], name, 5000);
        var gm = await tools.GmCommandAsync(McpLevel.Control, name, "@die");
        Assert.Equal(ResultCode.Ok, gm.Code);
        var ev = Value(await waiting);
        Assert.Equal("found", ev.GetProperty("status").GetString());
        Assert.Equal("Player.Died", ev.GetProperty("type").GetString());
        Assert.Equal(cid, ev.GetProperty("event").GetProperty("charId").GetInt32());
        var timeout = Value(await tools.WaitEventAsync(McpLevel.Observe, ev.GetProperty("seq").GetInt64(), ["Player.Died"], name, 50));
        Assert.Equal("timeout", timeout.GetProperty("status").GetString());
        Assert.Equal(ResultCode.InvalidArgument, (await tools.WaitEventAsync(McpLevel.Observe, 0, ["Nope"], null, 10)).Code);
        Assert.True(Value(tools.GetPlayer(McpLevel.Observe, name)).GetProperty("dead").GetBoolean());
        Assert.Equal(ResultCode.Ok, (await tools.GmCommandAsync(McpLevel.Control, name, "alive")).Code);
        Assert.False(Value(tools.GetPlayer(McpLevel.Observe, name)).GetProperty("dead").GetBoolean());
    }

    [Fact] // M1-8: snapshot, change, restore, and db_diff is empty again
    public async Task DbSnapshotDiffRestore()
    {
        var tools = Tools(out var log);
        using var _ = log;
        await WaitNobodyOnline();
        Assert.Equal(ResultCode.InvalidArgument, (await tools.DbSnapshotAsync(McpLevel.Admin, "Bad-Name")).Code);
        Assert.Equal(ResultCode.Ok, (await tools.DbSnapshotAsync(McpLevel.Admin, "m18")).Code);
        // server_var is left out here too: the $ variable autosave can land right after the snapshot (see below)
        Assert.DoesNotContain(Value(await tools.DbDiffAsync(McpLevel.Observe, "m18")).EnumerateArray(),
            t => t.GetProperty("table").GetString() != "server_var");

        var user = await f.NewAccountWithCharAsync();
        var diff = Value(await tools.DbDiffAsync(McpLevel.Observe, "m18"));
        var tables = diff.EnumerateArray().Select(t => t.GetProperty("table").GetString()).ToList();
        Assert.Contains("account", tables);
        Assert.Contains("char", tables);
        Assert.Contains("item", tables);

        // restore is refused while someone is online
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            Assert.Equal(ResultCode.Unavailable, (await tools.DbRestoreAsync(McpLevel.Admin, "m18")).Code);
        }
        await WaitNobodyOnline();
        Assert.Equal(ResultCode.NotPermitted, (await tools.DbRestoreAsync(McpLevel.Control, "m18")).Code);
        Assert.Equal(ResultCode.Ok, (await tools.DbRestoreAsync(McpLevel.Admin, "m18")).Code);
        // server_var is left out: the $ variable autosave (GameServer.MapregSaveAsync, rathena mapreg_save_timer) keeps
        // writing what running NPCs set, e.g. $DTS_Time from the dts_warper vote timer, between restore and diff
        Assert.DoesNotContain(Value(await tools.DbDiffAsync(McpLevel.Observe, "m18")).EnumerateArray(),
            t => t.GetProperty("table").GetString() != "server_var");
        Assert.Null(await f.Server.Accounts.FindAsync(user));
        Assert.Equal(ResultCode.NotFound, (await tools.DbDiffAsync(McpLevel.Observe, "never_taken")).Code);
        await new DbSnapshots(f.Db).DropAsync("m18");
    }

    private async Task WaitNobodyOnline()
    {
        await TestWait.Until(() => !f.Server.World.Online.Any());
        Assert.Empty(f.Server.World.Online);
    }

    [Fact] // one real MCP round trip: HTTP on loopback, bearer token decides the level
    public async Task EndToEndOverHttp()
    {
        var tools = Tools(out var log);
        using var _ = log;
        var info = Path.Combine(Path.GetTempPath(), $"ro_server_mcp_{Guid.NewGuid():N}.json");
        await using var host = await McpServerHost.StartAsync(tools, 0, info);
        try
        {
            using var written = JsonDocument.Parse(await File.ReadAllTextAsync(info));
            Assert.Equal(host.Url, written.RootElement.GetProperty("url").GetString());
            Assert.StartsWith("http://127.0.0.1:", host.Url);

            async Task<McpClient> Connect(string token) => await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
            {
                Endpoint = new Uri(host.Url),
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token },
            }));
            static string Text(CallToolResult r) => string.Concat(r.Content.OfType<TextContentBlock>().Select(b => b.Text));

            await using var control = await Connect(host.Tokens[McpLevel.Control]);
            var names = (await control.ListToolsAsync()).Select(t => t.Name).ToList();
            foreach (var n in new[] { "server_info", "list_sessions", "get_player", "get_map", "get_monsters", "wait_event", "gm_command",
                                      "warp", "give_item", "spawn_monster", "clear_monsters", "heal", "set_level", "db_snapshot", "db_restore", "db_diff" })
                Assert.Contains(n, names);
            using (var r = JsonDocument.Parse(Text(await control.CallToolAsync("server_info"))))
            {
                Assert.Equal("Ok", r.RootElement.GetProperty("code").GetString());
                Assert.Equal(ApiVersion.Current, r.RootElement.GetProperty("value").GetProperty("apiVersion").GetString());
            }
            using (var r = JsonDocument.Parse(Text(await control.CallToolAsync("get_map", new Dictionary<string, object?> { ["map"] = "izlude" }))))
                Assert.Equal("izlude", r.RootElement.GetProperty("value").GetProperty("name").GetString());

            // the observe token may read but not change anything
            await using var observe = await Connect(host.Tokens[McpLevel.Observe]);
            using (var r = JsonDocument.Parse(Text(await observe.CallToolAsync("clear_monsters", new Dictionary<string, object?> { ["map"] = "izlude" }))))
                Assert.Equal("NotPermitted", r.RootElement.GetProperty("code").GetString());

            // a wrong token gets 401 before any MCP traffic
            await Assert.ThrowsAnyAsync<Exception>(() => Connect("not-a-token"));
        }
        finally { File.Delete(info); }
    }

    [Fact] // Wave 1 Step 3: the module ro_server adds (Program.cs) builds the tools on a GameServer and serves them
    public async Task TheMcpModuleServesAGameServer()
    {
        var info = Path.Combine(Path.GetTempPath(), $"ro_server_mcp_{Guid.NewGuid():N}.json");
        var config = new ServerConfig { BaseDir = f.Config.BaseDir, McpInfoFile = info };
        await using var module = new McpModule(config);
        try
        {
            using var stop = new CancellationTokenSource();
            await module.StartAsync(f.Server, stop.Token);
            var host = Assert.IsType<McpServerHost>(module.Host);
            await using var client = await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
            {
                Endpoint = new Uri(host.Url),
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + host.Tokens[McpLevel.Control] },
            }));
            var r = await client.CallToolAsync("server_info");
            using var doc = JsonDocument.Parse(string.Concat(r.Content.OfType<TextContentBlock>().Select(b => b.Text)));
            Assert.Equal("Ok", doc.RootElement.GetProperty("code").GetString());
        }
        finally { File.Delete(info); }
    }
}
