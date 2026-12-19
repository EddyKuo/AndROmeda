// @setquest, @erasequest, @completequest, @checkquest (Host/Gm/GmCommands.Quest.cs): the quest log of a logged-in
// character with the replies of rathena's ACMD_FUNCs (atcommand.cpp:11117-11219) and map_msg.conf 1505-1512, and the
// test tool Quest.SetProgress behind the server MCP's quest_progress (full hunting counters, an expired time limit).
// The NPC dialog crawler (tools/RoServer.Diff/Crawl.cs) seeds quest states with both.
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class GmQuestCommandTests(ServerFixture f)
{
    private const int FirstQuest = 1015;   // db/re/quest_db.yml "Your first quest", no targets
    private const int SphinxQuest = 1100;  // "Solo in the Sphinx Dungeon!": 20 ZEROM
    private const int CooldownQuest = 1119; // "Neighborhood Knight - Cooldown": TimeLimit 4h

    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private async Task<(TestClient Client, int CharId)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is { OnMap: true });
        await c.Map!.DrainAsync(0.3);
        return (c, cid);
    }

    private int State(int cid, int quest, QuestCheckType type = QuestCheckType.HaveQuest) =>
        f.Server.Api.Quest.State(new CallContext(Caller.System, cid), quest, type).Value;

    [Fact]
    public async Task SetCompleteEraseAndCheckTheLog()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;

        var set = await Gm(cid, $"@setquest {FirstQuest}");
        Assert.True(set.Ok);
        Assert.Equal(1, State(cid, FirstQuest));
        var again = await Gm(cid, $"@setquest {FirstQuest}");
        Assert.False(again.Ok);
        Assert.Equal($"Character already has quest {FirstQuest}.\n@setquest failed.", again.Message);

        Assert.True((await Gm(cid, $"@completequest {FirstQuest}")).Ok);
        Assert.Equal(2, State(cid, FirstQuest));
        Assert.Equal($"Checkquest value for quest {FirstQuest}\n>    HAVEQUEST : 2\n>    HUNTING   : 0\n>    PLAYTIME  : 2",
            (await Gm(cid, $"@checkquest {FirstQuest}")).Message);

        Assert.True((await Gm(cid, $"@erasequest {FirstQuest}")).Ok);
        Assert.Equal(-1, State(cid, FirstQuest));
        Assert.Equal($"Character doesn't have quest {FirstQuest}.\n@erasequest failed.", (await Gm(cid, $"@erasequest {FirstQuest}")).Message);

        // completequest adds a missing quest first
        Assert.True((await Gm(cid, $"@completequest {SphinxQuest}")).Ok);
        Assert.Equal(2, State(cid, SphinxQuest));
    }

    [Fact]
    public async Task RefusesUnknownQuestsAndShowsUsage()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;

        Assert.Equal("Usage: @setquest <quest ID>\n@setquest failed.", (await Gm(cid, "@setquest")).Message);
        Assert.Equal("Usage: @checkquest <quest ID>\n@checkquest failed.", (await Gm(cid, "@checkquest 0")).Message);
        Assert.Equal("Quest 99999999 not found in DB.\n@erasequest failed.", (await Gm(cid, "@erasequest 99999999")).Message);
    }

    [Fact]
    public async Task SetProgressFillsHuntingCountersAndEndsTheTimeLimitForTheMcpOnly()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;

        // GMs and scripts may not use the test tool
        Assert.Equal(ResultCode.NotPermitted,
            f.Server.Api.Quest.SetProgress(new CallContext(Caller.Gm(1, 99), cid), SphinxQuest, QuestStateValue.Active, true, false).Code);

        var mcp = new CallContext(Caller.McpTool(McpLevel.Admin), cid);
        Assert.True(f.Server.Api.Quest.SetProgress(mcp, SphinxQuest, QuestStateValue.Active, hunted: true, expired: false).Ok);
        Assert.Equal(1, State(cid, SphinxQuest));
        Assert.Equal(2, State(cid, SphinxQuest, QuestCheckType.Hunting));
        var log = f.Server.Api.Quest.Get(mcp, cid).Value!.Single(q => q.QuestId == SphinxQuest);
        Assert.Equal(20, log.Counts[0]);

        Assert.True((await Gm(cid, $"@setquest {CooldownQuest}")).Ok);
        Assert.Equal(0, State(cid, CooldownQuest, QuestCheckType.PlayTime)); // 4 hours to go
        Assert.True(f.Server.Api.Quest.SetProgress(mcp, CooldownQuest, QuestStateValue.Active, hunted: false, expired: true).Ok);
        Assert.Equal(2, State(cid, CooldownQuest, QuestCheckType.PlayTime));

        // a complete quest goes back to active
        Assert.True(f.Server.Api.Quest.SetProgress(mcp, SphinxQuest, QuestStateValue.Complete, false, false).Ok);
        Assert.Equal(2, State(cid, SphinxQuest));
        Assert.True(f.Server.Api.Quest.SetProgress(mcp, SphinxQuest, QuestStateValue.Active, false, false).Ok);
        Assert.Equal(1, State(cid, SphinxQuest));
        Assert.Equal(ResultCode.NotFound, f.Server.Api.Quest.SetProgress(mcp, 99999999, QuestStateValue.Active, false, false).Code);
    }
}
