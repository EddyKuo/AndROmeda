// Server MCP tools of PRD §11.1 added after M1-8: get_actor, player_skills, packet_stream, trace_mark, trace_export, log_tail.
using System.Text.Json;
using RoServer.GameApi;
using RoServer.Modules.Mcp;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class McpTraceTests(ServerFixture f)
{
    private static readonly string TraceDir = Path.Combine(Path.GetTempPath(), "ro-mcp-traces-" + Guid.NewGuid().ToString("N"));

    private McpTools Tools(McpEventLog log, LogRing? logs = null) =>
        new(f.Server.Api, f.Server.Gm, log, packets: f.Server.Packets, logs: logs, traceDir: TraceDir);

    private static JsonElement Value(ToolResult r) => JsonSerializer.SerializeToElement(r.Value, McpTools.Json);

    private async Task<(TestClient Client, int CharId, string Name, int AccountId)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync();
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var aid = f.Server.Api.Player.Get(new CallContext(Caller.System), cid).Value!.AccountId;
        return (c, cid, c.Name!, aid);
    }

    [Fact]
    public void MapLoopResetNeedsControl()
    {
        using var log = new McpEventLog(f.Server.Api.Events);
        var resets = 0;
        var tools = new McpTools(f.Server.Api, f.Server.Gm, log, mapLoop: reset => { if (reset) resets++; return new { }; });
        Assert.Equal(ResultCode.Ok, tools.MapLoop(McpLevel.Observe, reset: false).Code);
        Assert.Equal(ResultCode.NotPermitted, tools.MapLoop(McpLevel.Observe, reset: true).Code);
        Assert.Equal(0, resets);
        Assert.Equal(ResultCode.Ok, tools.MapLoop(McpLevel.Control, reset: true).Code);
        Assert.Equal(1, resets);
    }

    [Fact]
    public async Task GetActorReadsPlayersMonstersAndNothingElse()
    {
        using var log = new McpEventLog(f.Server.Api.Events);
        var tools = Tools(log);
        var (c, cid, _, aid) = await EnterAsync();
        await using var __ = c;

        var pc = Value(await tools.GetActorAsync(McpLevel.Observe, aid));
        Assert.Equal("Player", pc.GetProperty("kind").GetString());
        Assert.Equal(cid, pc.GetProperty("player").GetProperty("info").GetProperty("charId").GetInt32());

        var spawned = tools.SpawnMonster(McpLevel.Control, "prontera", "PORING", 150, 150, 1, null, null);
        Assert.Equal(ResultCode.Ok, spawned.Code);
        var mobId = Value(spawned)[0].GetInt32();
        var mob = Value(await tools.GetActorAsync(McpLevel.Observe, mobId));
        Assert.Equal("Monster", mob.GetProperty("kind").GetString());
        Assert.True(mob.GetProperty("fields").GetArrayLength() > 10);
        tools.ClearMonsters(McpLevel.Control, "prontera", drops: false);

        Assert.Equal(ResultCode.NotFound, (await tools.GetActorAsync(McpLevel.Observe, 1)).Code);
    }

    [Fact]
    public async Task PlayerSkillsListsAndSetsOnlyWithControl()
    {
        using var log = new McpEventLog(f.Server.Api.Events);
        var tools = Tools(log);
        var (c, _, name, _) = await EnterAsync();
        await using var __ = c;

        Assert.Equal(ResultCode.NotPermitted, tools.PlayerSkills(McpLevel.Observe, name, "1", 9).Code);
        var set = tools.PlayerSkills(McpLevel.Control, name, "NV_BASIC", 9);
        Assert.Equal(ResultCode.Ok, set.Code);
        var basic = Value(set).EnumerateArray().Single(s => s.GetProperty("skillId").GetInt32() == 1);
        Assert.Equal(9, basic.GetProperty("level").GetInt32());
        Assert.Equal(ResultCode.Ok, tools.PlayerSkills(McpLevel.Observe, name, null, 0).Code); // reading is open
    }

    [Fact]
    public async Task PacketStreamSeesAnEnterAndTraceExportKeepsTheMarks()
    {
        using var log = new McpEventLog(f.Server.Api.Events);
        var tools = Tools(log);
        // marking, turning the trace on and off and resetting map_loop are writes: control and up (Wave 0 P0-9 ③)
        Assert.Equal(ResultCode.NotPermitted, tools.TraceMark(McpLevel.Observe, "observe").Code);
        var start = Value(tools.TraceMark(McpLevel.Control, "before enter")).GetInt64();

        var (c, _, name, aid) = await EnterAsync();
        await using var __ = c;
        var stream = await tools.PacketStreamAsync(McpLevel.Observe, start, null, ["0x0436"], "c2s", 50, 2000, stop: false);
        Assert.Equal(ResultCode.Ok, stream.Code);
        var entries = Value(stream).GetProperty("packets").EnumerateArray().Where(e => e.TryGetProperty("id", out _)).ToList();
        var enter = Assert.Single(entries, e => e.GetProperty("aid").GetInt32() == aid);
        Assert.Equal("CZ_ENTER2", enter.GetProperty("name").GetString());
        Assert.Equal((uint)aid, enter.GetProperty("fields").GetProperty("aid").GetUInt32());

        // the player's own connections only; both directions
        var own = Value(await tools.PacketStreamAsync(McpLevel.Observe, start, name, null, null, 500, 0, stop: false));
        Assert.All(own.GetProperty("packets").EnumerateArray().Where(e => e.TryGetProperty("aid", out _)),
            e => Assert.Equal(aid, e.GetProperty("aid").GetInt32()));
        Assert.Contains(own.GetProperty("packets").EnumerateArray(), e => e.TryGetProperty("dir", out var d) && d.GetString() == "s2c");

        var end = Value(tools.TraceMark(McpLevel.Control, "after enter")).GetInt64();
        var export = Value(await tools.TraceExportAsync(McpLevel.Observe, start - 1, end, name, null));
        var lines = export.GetProperty("lines").EnumerateArray().Select(l => JsonDocument.Parse(l.GetString()!).RootElement).ToList();
        Assert.Equal("before enter", lines[0].GetProperty("label").GetString());
        Assert.Equal("after enter", lines[^1].GetProperty("label").GetString());
        Assert.Contains(lines, l => l.TryGetProperty("name", out var n) && n.GetString() == "CZ_ENTER2");
        Assert.Equal(ResultCode.NotPermitted, (await tools.TraceExportAsync(McpLevel.Control, start, end, null, "x.jsonl")).Code);
        // admin writes only inside the trace folder
        var outside = Path.Combine(Path.GetTempPath(), "ro-mcp-outside-" + Guid.NewGuid().ToString("N") + ".jsonl");
        Assert.Equal(ResultCode.InvalidArgument, (await tools.TraceExportAsync(McpLevel.Admin, start - 1, end, name, outside)).Code);
        Assert.Equal(ResultCode.InvalidArgument, (await tools.TraceExportAsync(McpLevel.Admin, start - 1, end, name, "../escape.jsonl")).Code);
        Assert.False(File.Exists(outside));
        var written = Value(await tools.TraceExportAsync(McpLevel.Admin, start - 1, end, name, "sub/enter.jsonl"));
        Assert.Equal(Path.Combine(TraceDir, "sub", "enter.jsonl"), written.GetProperty("path").GetString());
        Assert.Equal(lines.Count, File.ReadAllLines(Path.Combine(TraceDir, "sub", "enter.jsonl")).Length);
        Directory.Delete(TraceDir, true);

        Assert.Equal(ResultCode.NotPermitted, (await tools.PacketStreamAsync(McpLevel.Observe, 0, null, null, null, 1, 0, stop: true)).Code);
        Assert.True(f.Server.Packets.Enabled);
        var off = Value(await tools.PacketStreamAsync(McpLevel.Control, 0, null, null, null, 1, 0, stop: true));
        Assert.False(off.GetProperty("enabled").GetBoolean());
        Assert.False(f.Server.Packets.Enabled);
    }

    [Fact]
    public void LogTailFiltersTheNewestLines()
    {
        using var log = new McpEventLog(f.Server.Api.Events);
        var ring = new LogRing(capacity: 16);
        for (var i = 0; i < 20; i++) ring.Add(i % 2 == 0 ? "out" : "err", $"line {i}");
        var tools = Tools(log, ring);

        var all = Value(tools.LogTail(McpLevel.Observe, 0, 100, null, null));
        Assert.True(all.GetProperty("evicted").GetBoolean()); // 20 lines into a ring of 16
        Assert.Equal(16, all.GetProperty("lines").GetArrayLength());
        var errs = Value(tools.LogTail(McpLevel.Observe, 0, 3, "err", null)).GetProperty("lines").EnumerateArray()
            .Select(l => l.GetProperty("text").GetString()).ToList();
        Assert.Equal(["line 15", "line 17", "line 19"], errs);
        var found = Value(tools.LogTail(McpLevel.Observe, 0, 20, null, "LINE 1")).GetProperty("lines").EnumerateArray().Count();
        Assert.Equal(10, found); // lines 4..19 are kept; "line 1" itself is gone, 10..19 match

        Assert.Equal(ResultCode.Unavailable, Tools(log).LogTail(McpLevel.Observe, 0, 10, null, null).Code);
    }

    [Fact]
    public async Task InjectPacketIsAdminOnlyAndChecksPacketsYaml()
    {
        using var log = new McpEventLog(f.Server.Api.Events);
        var tools = new McpTools(f.Server.Api, f.Server.Gm, log, inject: f.Server.Map);
        var (c, _, name, _) = await EnterAsync();
        await using var __ = c;
        await c.Map!.DrainAsync(0.3);
        var chat = Convert.ToHexString(new CzRequestChat { Message = System.Text.Encoding.Latin1.GetBytes($"{name} : injected hello") }.Encode());

        Assert.Equal(ResultCode.NotPermitted, (await tools.InjectPacketAsync(McpLevel.Control, name, chat)).Code);
        Assert.Equal(ResultCode.InvalidArgument, (await tools.InjectPacketAsync(McpLevel.Admin, name, "ffff")).Code);   // not in packets.yaml
        Assert.Equal(ResultCode.InvalidArgument, (await tools.InjectPacketAsync(McpLevel.Admin, name, "8a01")).Code);   // CZ_REQ_DISCONNECT is 4 bytes
        Assert.Equal(ResultCode.InvalidArgument, (await tools.InjectPacketAsync(McpLevel.Admin, name,
            Convert.ToHexString(new ZcNotifyPlayerchat { Message = [65] }.Encode()))).Code); // server to client
        var bad = chat[..4] + "FF00" + chat[8..]; // the length field does not match
        Assert.Equal(ResultCode.InvalidArgument, (await tools.InjectPacketAsync(McpLevel.Admin, name, bad)).Code);

        var r = await tools.InjectPacketAsync(McpLevel.Admin, name, chat);
        Assert.Equal(ResultCode.Ok, r.Code);
        var said = ZcNotifyPlayerchat.Decode(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId));
        Assert.Contains("injected hello", System.Text.Encoding.Latin1.GetString(said.Message));
    }
}
