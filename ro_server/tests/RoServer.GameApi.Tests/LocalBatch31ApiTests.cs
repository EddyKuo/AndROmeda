// Game API 0.43 (local batch 31): World.MapReportAsync behind @mapinfo (rathena src/map/atcommand.cpp:4674-4964,
// commit 1c33058) and Guild.Break for GM-chat callers of any level (@breakguild is a groups.yml group 1 command).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class LocalBatch31ApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task MapReportAnswersWithTheCountsListsSkillDamageAndNosavePoint()
    {
        var p = _w.AddPlayer("ReportA", x: 150, y: 180);
        var q = _w.AddPlayer("ReportB", x: 151, y: 181);
        var gm = new CallContext(Caller.Gm(p.AccountId, 0), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, (await _w.Api.World.MapReportAsync(TestWorld.Npc(p), "prontera")).Code);
        Assert.Equal(ResultCode.NotPermitted, (await _w.Api.World.MapReportAsync(new CallContext(Caller.McpTool(McpLevel.Observe)), "prontera")).Code);
        Assert.Equal(ResultCode.NotFound, (await _w.Api.World.MapReportAsync(gm, "nosuchmapx")).Code);

        _w.World.MapFlags.SkillDamageBySkill[("prontera", 5)] = new SkillDamageEntry(0, 1, [10, 20, 30, 40]); // SM_BASH
        _w.World.MapFlags.NoSavePoints["prontera"] = ("izlude", 128, -1);
        AutotradeState.Of(q).Flags = Autotrade.On;
        try
        {
            var r = await _w.Api.World.MapReportAsync(new CallContext(Caller.McpTool(McpLevel.Control)), "prontera");
            Assert.Equal(ResultCode.Ok, r.Code);
            var info = r.Value!;
            var map = _w.World.Map("prontera")!;
            var (users, npcs) = await map.Actor.Ask(() => (map.Players.Count(), map.Npcs.Count));
            Assert.Equal(("prontera", users, npcs, 0, 0), (info.Name, info.Users, info.NpcCount, info.Chats, info.Vendings));
            Assert.Equal(npcs, info.Npcs.Count);
            Assert.Contains(new MapReportPlayer("ReportA", p.AccountId, 150, 180), info.Players);
            Assert.Contains(new MapReportPlayer("ReportB", 0, 151, 181), info.Players); // autotrading: fd 0
            Assert.Equal(new MapReportSkillDamage("SM_BASH", 10, 20, 30, 40, 1), Assert.Single(info.SkillDamage));
            Assert.Equal(("izlude", 128, -1), (info.NoSaveMap, info.NoSaveX, info.NoSaveY));
            Assert.Empty(info.ChatRooms);
        }
        finally
        {
            AutotradeState.Of(q).Flags = 0;
            _w.World.MapFlags.SkillDamageBySkill.TryRemove(("prontera", 5), out _);
            _w.World.MapFlags.NoSavePoints.TryRemove("prontera", out _);
        }

        // no nosave point: the character's own save point
        var none = (await _w.Api.World.MapReportAsync(gm, "prontera")).Value!;
        Assert.Null(none.NoSaveMap);
        Assert.Empty(none.SkillDamage);
    }

    [Fact]
    public async Task BreakIsAllowedForALevelZeroGmCallerButNotForMcpObserve()
    {
        _w.World.Guilds.Store = new MemoryGuildStore();
        var p = _w.AddPlayer("ApiBreakZero");
        var npc = TestWorld.Npc(p);
        Assert.Equal(ResultCode.Ok, _w.Api.Guild.Create(npc, "Zero Breakers", emperiumCheck: false).Code);
        var id = 0;
        await TestWait.Until(() => (id = _w.Api.Guild.IdOf(npc, p.CharId).Value) != 0);
        Assert.True(id > 0);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Guild.Break(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), "Zero Breakers").Code);
        var gm0 = new CallContext(Caller.Gm(p.AccountId, 0), p.CharId);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Guild.Break(gm0, "Other Name").Code); // guild_break still checks the name
        Assert.Equal(ResultCode.Ok, _w.Api.Guild.Break(gm0, "Zero Breakers").Code);
        Assert.Equal(0, _w.Api.Guild.IdOf(npc, p.CharId).Value);
    }
}
