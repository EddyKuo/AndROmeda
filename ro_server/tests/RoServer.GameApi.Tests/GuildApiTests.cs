// A1 contract tests for the Guild group (Guilds.cs): every result code each operation can return.
using RoServer.Core.Social;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class GuildApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    /// <summary>A guild in a memory store with the player as master, loaded the way pc_authok does it.</summary>
    private async Task<int> GuildOf(Core.Units.Player master, int skillPoints = 0)
    {
        var store = new MemoryGuildStore
        {
            CharLookup = cid => cid == master.CharId ? new GuildLoad.MemberChar(cid, master.Character.Name, 0, 0, 0, 0, 1, 0) : null,
        };
        _w.World.Guilds.Store = store;
        var g = new Guild { Name = "Api Guild", Master = master.Character.Name, SkillPoint = skillPoints, Mes1 = "Hi", Mes2 = "All" };
        g.Members[0].AccountId = master.AccountId;
        g.Members[0].CharId = master.CharId;
        g.Positions[0].Name = "Boss";
        var id = await store.CreateAsync(GuildSnapshot.Of(g));
        master.Character.GuildId = id;
        await _w.World.Guilds.MemberJoinedAsync(master);
        return id;
    }

    [Fact]
    public async Task ReadsReturnTheGuildAndNotFoundForUnknownOnes()
    {
        var p = _w.AddPlayer("GuildBoss");
        var other = _w.AddPlayer("Loner");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.Get(ctx, 1).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.Find(ctx, "Api Guild").Code);
        var id = await GuildOf(p);

        var info = _w.Api.Guild.Get(ctx, id).Value!;
        Assert.Equal(("Api Guild", "GuildBoss", p.CharId, 1, 1, 16), (info.Name, info.Master, info.MasterCharId, info.Level, info.Members, info.MaxMembers));
        Assert.Equal(("Hi", "All", 1), (info.NoticeSubject, info.Notice, info.OnlineMembers));
        Assert.Equal(id, _w.Api.Guild.Find(ctx, "Api Guild").Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.Find(ctx, "api guild").Code); // guild_searchname: exact name
        Assert.Equal(id, _w.Api.Guild.IdOf(ctx, p.CharId).Value);
        Assert.Equal(0, _w.Api.Guild.IdOf(ctx, other.CharId).Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.IdOf(ctx, 999_999).Code);
        var m = Assert.Single(_w.Api.Guild.Members(ctx, id).Value!);
        Assert.Equal((p.CharId, "Boss", true), (m.CharId, m.PositionName, m.Online));
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.Members(ctx, id + 100).Code);
        Assert.Equal(0, _w.Api.Guild.SkillLevel(ctx, id, 10000).Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.SkillLevel(ctx, id + 100, 10000).Code);
    }

    [Fact]
    public async Task SkillUpNeedsASubjectThePermissionAndSkillPoints()
    {
        var p = _w.AddPlayer("SkillBoss");
        var id = await GuildOf(p, skillPoints: 1);
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Guild.SkillUp(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), 10000, 1).Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Guild.SkillUp(ctx with { Subject = 0 }, 10000, 1).Code);
        Assert.Equal(1, _w.Api.Guild.SkillUp(ctx, 10000, 3).Value); // GD_APPROVAL max 1, one point
        Assert.Equal(1, _w.Api.Guild.SkillLevel(ctx, id, 10000).Value);
        Assert.Equal(0, _w.Api.Guild.Get(ctx, id).Value!.SkillPoints);
        Assert.Equal(0, _w.Api.Guild.SkillUp(ctx, 10001, 1).Value); // no points left
    }

    [Fact]
    public async Task ChangeLevelClampsLikeGuildLevelUpAndAddsSkillPoints()
    {
        // ACMD_FUNC(guildlevelup) (atcommand.cpp:3185-3189) and int_guild.cpp:1487-1496 GBI_GUILDLV (live batch 22)
        var p = _w.AddPlayer("LevelBoss");
        var loner = _w.AddPlayer("NoGuild");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.ChangeLevel(TestWorld.Npc(loner), 5).Code);
        var id = await GuildOf(p);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Guild.ChangeLevel(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), 1).Code);
        Assert.Equal(20, _w.Api.Guild.ChangeLevel(ctx, 20).Value);
        var info = _w.Api.Guild.Get(ctx, id).Value!;
        Assert.Equal((21, 20), (info.Level, info.SkillPoints));
        Assert.Equal(29, _w.Api.Guild.ChangeLevel(ctx, 1000).Value); // up to MAX_GUILDLEVEL 50
        Assert.Equal(0, _w.Api.Guild.ChangeLevel(ctx, 1).Value); // "Guild level change failed."
        Assert.Equal(-49, _w.Api.Guild.ChangeLevel(ctx, -100).Value); // down to 1; points stay
        info = _w.Api.Guild.Get(ctx, id).Value!;
        Assert.Equal((1, 49), (info.Level, info.SkillPoints));
    }

    [Fact]
    public async Task CreateAndBreakAnswerLikeGuildCreateAndGuildBreak()
    {
        // guild_create / guild_break (guild.cpp:689-718, 2289-2364) behind @guild / @breakguild (0.41, local batch 28)
        _w.World.Guilds.Store = new MemoryGuildStore();
        var p = _w.AddPlayer("ApiFounder");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Guild.Create(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), "X").Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Guild.Create(ctx with { Subject = 0 }, "X").Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.Break(ctx, "X").Code); // not in a guild
        Assert.Equal(ResultCode.Unavailable, _w.Api.Guild.Create(ctx, "   ").Code); // trim(tname): empty
        Assert.Equal(ResultCode.Unavailable, _w.Api.Guild.Create(ctx, "Api Founders").Code); // no Emperium
        Assert.Equal(ResultCode.Ok, _w.Api.Guild.Create(ctx, "Api Founders", emperiumCheck: false).Code);
        var id = 0;
        await TestWait.Until(() => (id = _w.Api.Guild.IdOf(ctx, p.CharId).Value) != 0);
        Assert.True(id > 0);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Guild.Create(ctx, "Second", emperiumCheck: false).Code); // already in one
        Assert.Equal(ResultCode.Unavailable, _w.Api.Guild.Break(ctx, "Wrong Name").Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Guild.Break(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), "Api Founders").Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Guild.Break(ctx, "Api Founders").Code);
        Assert.Equal(0, _w.Api.Guild.IdOf(ctx, p.CharId).Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Guild.Get(ctx, id).Code);
    }

    [Fact]
    public async Task ChangeGmAndToggleNoAskAnswerLikeTheirCommands()
    {
        // ACMD_FUNC(changegm) / ACMD_FUNC(noask) (atcommand.cpp:6870-6917, 9518-9529) behind @changegm / @noask (0.42)
        _w.World.Guilds.Store = new MemoryGuildStore();
        var p = _w.AddPlayer("ApiGmOld");
        var q = _w.AddPlayer("ApiGmNew");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Guild.ChangeGm(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), "X").Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Guild.ChangeGm(ctx with { Subject = 0 }, "X").Code);
        var r = _w.Api.Guild.ChangeGm(ctx, q.Character.Name);
        Assert.Equal((ResultCode.Unavailable, 1181), (r.Code, r.Value)); // not a guild master
        Assert.Equal(ResultCode.Ok, _w.Api.Guild.Create(ctx, "Api GmChange", emperiumCheck: false).Code);
        var id = 0;
        await TestWait.Until(() => (id = _w.Api.Guild.IdOf(ctx, p.CharId).Value) != 0);
        Assert.True(id > 0);
        r = _w.Api.Guild.ChangeGm(ctx, null);
        Assert.Equal((ResultCode.Unavailable, 1183), (r.Code, r.Value));
        r = _w.Api.Guild.ChangeGm(ctx, q.Character.Name);
        Assert.Equal((ResultCode.Unavailable, 1184), (r.Code, r.Value)); // not in the guild
        _w.World.Guilds.Invite(p, q);
        _w.World.Guilds.ReplyInvite(q, id, 1);
        Assert.Equal(id, _w.Api.Guild.IdOf(ctx, q.CharId).Value);
        Assert.Equal(ResultCode.Ok, _w.Api.Guild.ChangeGm(ctx, q.Character.Name).Code);
        Assert.Equal(q.CharId, _w.Api.Guild.Get(ctx, id).Value!.MasterCharId);
        r = _w.Api.Guild.ChangeGm(TestWorld.Npc(q), p.Character.Name);
        Assert.Equal((ResultCode.Unavailable, 0), (r.Code, r.Value)); // guild_leaderchange_delay: ZC_MSG 2964

        var gm = new CallContext(Caller.Gm(p.AccountId, 0), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.ToggleNoAsk(TestWorld.Npc(p)).Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Player.ToggleNoAsk(gm with { Subject = 0 }).Code);
        Assert.True(_w.Api.Player.ToggleNoAsk(gm).Value);
        Assert.True(p.NoAsk);
        Assert.False(_w.Api.Player.ToggleNoAsk(gm).Value);
        Assert.False(p.NoAsk);
    }
}
