// @set (Host/Gm/GmCommands.Set.cs): sets and shows a script variable of a logged-in character with the replies of
// rathena's ACMD_FUNC(set) (atcommand.cpp:10168-10272) and map_msg.conf 1367-1375; the value is the one the Variables
// API (and so the NPC scripts) read. The NPC dialog crawler (tools/RoServer.Diff/Crawl.cs) seeds quest variables with it.
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class GmSetCommandTests(ServerFixture f)
{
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

    private long Num(int cid, string name, int index = 0) =>
        f.Server.Api.Variables.Get(new CallContext(Caller.System, cid), name, index).Value;

    [Fact]
    public async Task SetsNumberTextArrayAndAccountVariables()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;

        var set = await Gm(cid, "@set crawl_quest 5");
        Assert.True(set.Ok);
        Assert.Equal("crawl_quest value is now: 5", set.Message);
        Assert.Equal(5, Num(cid, "crawl_quest"));

        Assert.Equal("crawl_quest value is now: 5", (await Gm(cid, "@set crawl_quest")).Message); // no value: shows it
        Assert.Equal("crawl_quest value is now: -12", (await Gm(cid, "@set crawl_quest -12abc")).Message); // strtoll stops at 'a'

        Assert.Equal("crawl_arr[2] value is now: 7", (await Gm(cid, "@set crawl_arr[2] 7")).Message);
        Assert.Equal(7, Num(cid, "crawl_arr", 2));
        Assert.Equal(0, Num(cid, "crawl_arr", 0));

        Assert.Equal("#crawl_acc value is now: 3", (await Gm(cid, "@set #crawl_acc 3")).Message);
        Assert.Equal(3, Num(cid, "#crawl_acc"));

        Assert.Equal("crawl_name$ is blank.", (await Gm(cid, "@set crawl_name$")).Message);
        Assert.Equal("crawl_name$ value is now: Super Duper", (await Gm(cid, "@set crawl_name$ \"Super Duper\"")).Message);
        var text = f.Server.Api.Variables.GetText(new CallContext(Caller.System, cid), "crawl_name$").Value!;
        Assert.Equal("Super Duper", text.ToString());
    }

    [Fact]
    public async Task RefusesNpcAndInstanceVariablesAndShowsUsage()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;

        var usage = await Gm(cid, "@set");
        Assert.False(usage.Ok);
        Assert.StartsWith("Usage: @set <variable name> <value>\nUsage: ex. \"@set PoringCharVar 50\"", usage.Message);

        var npc = await Gm(cid, "@set .npcvar 1");
        Assert.False(npc.Ok);
        Assert.StartsWith("NPC variables may not be used with @set.", npc.Message);
        Assert.StartsWith("Instance variables may not be used with @set.", (await Gm(cid, "@set 'inst 1")).Message);
    }
}
