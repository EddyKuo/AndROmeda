// gm49: @disguiseall, @undisguiseall, @disguiseguild, @undisguiseguild (rathena src/map/atcommand.cpp:5778-5925), @commands /
// @charcommands (10032-10128) and the script commands disguise / undisguise (script.cpp:15113-15151), commit 1c33058.
using System.Text;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Bootstrap;
using RoServer.Modules.Gm;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class GmGm49CommandTests(ServerFixture f)
{
    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private async Task<(TestClient Client, int CharId, Player P)> EnterAsync(int x = 156, int group = 99)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, 191, group: group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        await c.Map!.DrainAsync(0.3);
        return (c, cid, p!);
    }

    [Fact]
    public async Task DisguiseAllAndUndisguiseAll()
    {
        var (a, aCid, pa) = await EnterAsync(156);
        await using var _a = a;
        var (b, _, pb) = await EnterAsync(158);
        await using var _b = b;
        Assert.Equal("Please enter a Monster/NPC name/ID (usage: @disguiseall <name/ID>).\n@disguiseall failed.", (await Gm(aCid, "@disguiseall")).Message);
        Assert.StartsWith("Invalid Monster/NPC name/ID specified.", (await Gm(aCid, "@disguiseall 200")).Message);
        Assert.Equal("Disguise applied.", (await Gm(aCid, "@disguiseall 1002")).Message);
        await TestWait.Until(() => pa.Disguise != 0 && pb.Disguise != 0, what: $"disguise {pa.Disguise} {pb.Disguise}");
        Assert.Equal((1002, 1002), (pa.Disguise, pb.Disguise));
        Assert.Equal("Undisguise applied.", (await Gm(aCid, "@undisguiseall")).Message);
        await TestWait.Until(() => pa.Disguise == 0 && pb.Disguise == 0);
    }

    [Fact]
    public async Task DisguiseGuildTakesTheOnlineMembers()
    {
        var (a, aCid, pa) = await EnterAsync(150);
        await using var _a = a;
        var (b, _, pb) = await EnterAsync(152);
        await using var _b = b;
        var name = "G49" + Guid.NewGuid().ToString("N")[..10];
        Assert.True(f.Server.Api.Guild.Create(new CallContext(Caller.System, aCid), name, emperiumCheck: false).Ok);
        await TestWait.Until(() => f.Server.Api.Guild.IdOf(new CallContext(Caller.System), aCid).Value != 0);
        Assert.StartsWith("Please enter a mob name/ID and guild name/ID", (await Gm(aCid, "@disguiseguild poring")).Message);
        Assert.StartsWith("Incorrect name/ID, or no one from the specified guild is online.", (await Gm(aCid, "@disguiseguild 1002, nosuchguild")).Message);
        Assert.Equal("Disguise applied.", (await Gm(aCid, $"@disguiseguild 1002, {name}")).Message);
        await TestWait.Until(() => pa.Disguise == 1002);
        Assert.Equal(0, pb.Disguise); // not in the guild
        Assert.StartsWith("Please enter guild name/ID (usage: @undisguiseguild <guild name/ID>).", (await Gm(aCid, "@undisguiseguild")).Message);
        Assert.Equal("Undisguise applied.", (await Gm(aCid, $"@undisguiseguild {name}")).Message);
        await TestWait.Until(() => pa.Disguise == 0);
    }

    [Fact]
    public async Task CommandsListsTheGroupsCommandsInAtcommandDbOrder()
    {
        var (a, aCid, _) = await EnterAsync(154, group: 1);
        await using var _a = a;
        var lines = (await Gm(aCid, "@commands")).Message.Split('\n');
        Assert.Equal("Commands available:", lines[0]);
        Assert.Matches(@"^\d+ commands found\.$", lines[^1]);
        Assert.All(lines[1..^1], l => Assert.Equal(70, l.Length)); // CHATBOX_SIZE - 1, spaces after the last name
        var names = string.Join(" ", lines[1..^1]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var groups = f.Server.World.Data.Groups;
        var expected = Core.Data.AtCommandList.DbOrder(Core.Data.AtCommandNames.All).Where(n => groups.CanUseCommand(1, n, false)).ToArray();
        Assert.Equal(expected, names);
        Assert.Equal($"{expected.Length} commands found.", lines[^1]);
        Assert.Contains("commands", names); // conf/groups.yml: Super Player (1) has commands and charcommands

        // no # command for group 1: the empty line buffer still goes out
        Assert.Equal(["Commands available:", new string(' ', 70), "0 commands found."], (await Gm(aCid, "@charcommands")).Message.Split('\n'));
    }
}
