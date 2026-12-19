// The Party and Friend groups (PRD §5.4 Social): permissions, result codes and a create / read / leave round.
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class SocialApiTests
{
    // One letter per caller of PermissionTests.Callers (Y allowed, . denied).
    [Theory]
    [InlineData("Party.Get",          "YYYYYYYYY")]
    [InlineData("Party.Of",           "YYYYYYYYY")]
    [InlineData("Party.Create",       "YYY.YY.YY")]
    [InlineData("Party.Leave",        "YYY.YY.YY")]
    [InlineData("Party.ChangeLeader", "YYY.YY.YY")]
    [InlineData("Party.SetOptions",   "YYY.YY.YY")]
    [InlineData("Party.Find",         "YYYYYYYYY")]
    [InlineData("Party.IsLeader",     "YYYYYYYYY")]
    [InlineData("Party.AddMember",    "YYY.YY.YY")]
    [InlineData("Party.RemoveMember", "YYY.YY.YY")]
    [InlineData("Party.SetLeader",    "YYY.YY.YY")]
    [InlineData("Party.ChangeOption", "YYY.YY.YY")]
    [InlineData("Party.Destroy",      "YYY.YY.YY")]
    [InlineData("Friend.List",        "YYYYYYYYY")]
    public void Permissions_(string op, string expected)
    {
        var actual = new string(PermissionTests.Callers.Select(c => Permissions.Allowed(c, op) ? 'Y' : '.').ToArray());
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ResultCodes()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("PartyCodes");
        var observer = new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, (await w.Api.Social.Create(observer, "x", false, false)).Code);
        Assert.Equal(ResultCode.NoSubject, (await w.Api.Social.Create(new CallContext(Caller.Npc(1)), "x", false, false)).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Social.Get(observer, 999_999).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Social.Of(observer, 1).Code);
        Assert.Equal(0, w.Api.Social.Of(observer, p.CharId).Value);
        Assert.Equal(ResultCode.Unavailable, w.Api.Social.Leave(TestWorld.Npc(p)).Code);
        Assert.Equal(ResultCode.Unavailable, (await w.Api.Social.Create(TestWorld.Npc(p), "  ", false, false)).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Social.List(observer, 1).Code);
        Assert.Empty(w.Api.Social.List(observer, p.CharId).Value!);
    }

    [Fact]
    public async Task CreateReadOptionsAndLeave()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("PartyApiLeader");
        var ctx = TestWorld.Npc(p);
        var r = await w.Api.Social.Create(ctx, "ApiParty", true, false);
        Assert.True(r.Ok);
        Assert.Equal(r.Value, w.Api.Social.Of(ctx, p.CharId).Value);
        var info = w.Api.Social.Get(ctx, r.Value).Value!;
        Assert.Equal(("ApiParty", 0, 1), (info.Name, info.ExpShare, info.ItemShare));
        var m = Assert.Single(info.Members);
        Assert.Equal((p.CharId, true, true), (m.CharId, m.Leader, m.Online));
        Assert.Equal(ResultCode.Unavailable, (await w.Api.Social.Create(ctx, "Another", false, false)).Code); // already in one

        Assert.True(w.Api.Social.SetOptions(ctx, true, false, true).Ok);
        Assert.Equal((1, 2), (w.Api.Social.Get(ctx, r.Value).Value!.ExpShare, w.Api.Social.Get(ctx, r.Value).Value!.ItemShare));
        Assert.Equal(ResultCode.Unavailable, w.Api.Social.ChangeLeader(ctx, p.CharId + 12345).Code);

        Assert.True(w.Api.Social.Leave(ctx).Ok);
        Assert.Equal(ResultCode.NotFound, w.Api.Social.Get(ctx, r.Value).Code); // the leader left: broken
        Assert.Equal(0, w.Api.Social.Of(ctx, p.CharId).Value);
    }

    [Fact]
    public async Task ScriptCommandOperations()
    {
        // script.cpp party_addmember / party_changeleader / party_changeoption / party_delmember / party_destroy
        using var w = new TestWorld();
        var a = w.AddPlayer("PartyScriptA");
        var b = w.AddPlayer("PartyScriptB");
        var ctx = TestWorld.Npc(a);
        var id = (await w.Api.Social.Create(ctx, "ScriptParty", false, false)).Value;
        Assert.Equal(id, w.Api.Social.Find(ctx, "ScriptParty").Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Social.Find(ctx, "NoSuchParty").Code);
        Assert.True(w.Api.Social.IsLeader(ctx, 0).Value);
        Assert.Equal(ResultCode.NoSubject, w.Api.Social.IsLeader(new CallContext(Caller.Npc(1)), id).Code);

        Assert.Equal(-1, w.Api.Social.AddMember(ctx, id, 999_999).Value);
        Assert.Equal(-3, w.Api.Social.AddMember(ctx, id + 1000, b.CharId).Value);
        Assert.Equal(1, w.Api.Social.AddMember(ctx, id, b.CharId).Value);
        Assert.Equal(-2, w.Api.Social.AddMember(ctx, id, b.CharId).Value);

        Assert.Equal(-1, w.Api.Social.SetLeader(ctx, id + 1000, b.CharId).Value);
        Assert.Equal(-2, w.Api.Social.SetLeader(ctx, id, 999_999).Value);
        Assert.Equal(-4, w.Api.Social.SetLeader(ctx, id, a.CharId).Value);
        Assert.Equal(1, w.Api.Social.SetLeader(ctx, id, b.CharId).Value);
        Assert.False(w.Api.Social.IsLeader(ctx, id).Value);

        Assert.Equal(1, w.Api.Social.ChangeOption(ctx, id, 1, 1).Value);
        Assert.Equal(0, w.Api.Social.ChangeOption(ctx, id, 9, 1).Value);
        Assert.Equal(-1, w.Api.Social.ChangeOption(ctx, id + 1000, 0, 1).Value);
        Assert.Equal(1, w.Api.Social.Get(ctx, id).Value!.ItemShare);

        Assert.Equal(1, w.Api.Social.RemoveMember(ctx, a.CharId, 0).Value);
        Assert.Equal(0, w.Api.Social.Of(ctx, a.CharId).Value);
        Assert.Equal(-3, w.Api.Social.RemoveMember(ctx, a.CharId, 0).Value);
        Assert.Equal(1, w.Api.Social.Destroy(ctx, id).Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Social.Get(ctx, id).Code);
        Assert.Equal(0, w.Api.Social.Destroy(ctx, id).Value);
    }
}
