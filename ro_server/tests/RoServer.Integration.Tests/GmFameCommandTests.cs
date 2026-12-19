// @addfame (aliases @famepoint, @famepoints) with the replies of rathena src/map/atcommand.cpp:11277-11301 and
// conf/msg_conf/map_msg.conf 1516-1518 (commit 1c33058).
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class GmFameCommandTests(ServerFixture f)
{
    private const int SpFame = 59;

    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private long Fame(int cid) => f.Server.Api.Player.ReadParam(new CallContext(Caller.System), cid, SpFame).Value;

    [Fact]
    public async Task AddFameNeedsAnAmountAndAFameClass()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is { OnMap: true });
        var name = f.Server.Api.Player.Get(new CallContext(Caller.System), cid).Value!.Name;

        Assert.Equal("Usage: @addfame <fame points>.\n@addfame failed.", (await Gm(cid, "@addfame")).Message);
        Assert.StartsWith("Usage: @addfame <fame points>.", (await Gm(cid, "@addfame 0")).Message);
        Assert.StartsWith("Cannot add fame to class 'Novice'.", (await Gm(cid, "@addfame 10")).Message);
        Assert.Equal(0, Fame(cid));

        Assert.True((await Gm(cid, "@jobchange 10")).Ok); // Blacksmith
        var r = await Gm(cid, "@addfame 10");
        Assert.True(r.Ok);
        Assert.Equal($"10 points were added to '{name}'.", r.Message);
        Assert.Equal($"-3 points were added to '{name}'.", (await Gm(cid, "@famepoints -3")).Message);
        Assert.Equal(7, Fame(cid));
    }
}
