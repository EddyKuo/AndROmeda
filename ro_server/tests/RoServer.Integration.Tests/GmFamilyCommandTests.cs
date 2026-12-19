// @marry, @divorce and @adopt (Host/Gm/GmCommands.Family.cs) with the replies of rathena src/map/atcommand.cpp:6719-6790,
// 11034-11068 and conf/msg_conf/map_msg.conf 3, 435, 744-748, 1172-1176 (commit 1c33058).
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class GmFamilyCommandTests(ServerFixture f)
{
    private static readonly CallContext Sys = new(Caller.System);

    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private async Task<(TestClient Client, int Cid, string Name)> OnlineAsync()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is { OnMap: true });
        return (c, cid, f.Server.Api.Player.Get(Sys, cid).Value!.Name);
    }

    [Fact]
    public async Task MarryGivesBothRingsAndDivorceUndoesIt()
    {
        var (groomClient, groom, groomName) = await OnlineAsync();
        await using var _ = groomClient;
        var (brideClient, bride, brideName) = await OnlineAsync();
        await using var __ = brideClient;
        f.Server.World.OnlineByChar(bride)!.Character.Sex = "F";

        Assert.StartsWith("Usage: @marry <char name>", (await Gm(groom, "@marry")).Message);
        Assert.StartsWith("Character not found.", (await Gm(groom, "@marry NoSuchCharacterHere")).Message);
        var r = await Gm(groom, "@marry " + brideName);
        Assert.True(r.Ok, r.Message);
        Assert.Equal("They are married... wish them well.", r.Message);
        Assert.Equal(bride, f.Server.Api.Family.Get(Sys with { Subject = groom }).Value!.PartnerId);
        Assert.Equal(groom, f.Server.Api.Family.Get(Sys with { Subject = bride }).Value!.PartnerId);
        Assert.Contains(f.Server.Api.Player.GetDetail(Sys, groom).Value!.Items, i => i.ItemId == 2634); // Bridegroom_Ring
        Assert.Contains(f.Server.Api.Player.GetDetail(Sys, bride).Value!.Items, i => i.ItemId == 2635); // Bride_Ring

        Assert.StartsWith("The two cannot wed because one is either a baby or already married.", (await Gm(groom, "@marry " + brideName)).Message);
        Assert.StartsWith("Please enter a player name (usage: @adopt <char name>).", (await Gm(groom, "@adopt")).Message);

        r = await Gm(groom, "@divorce");
        Assert.True(r.Ok, r.Message);
        Assert.Equal($"'{groomName}' and his/her partner are now divorced.", r.Message);
        Assert.StartsWith($"'{groomName}' is not married.", (await Gm(groom, "@divorce")).Message);
        await TestWait.Until(() => f.Server.Api.Family.Get(Sys with { Subject = bride }).Value!.PartnerId == 0);
        Assert.Equal(0, f.Server.Api.Family.Get(Sys with { Subject = bride }).Value!.PartnerId);
    }

    [Fact]
    public async Task AdoptAnswersWithTheTryAdoptMessage()
    {
        var (parentClient, parent, _) = await OnlineAsync();
        await using var _c = parentClient;
        var (babyClient, _, babyName) = await OnlineAsync();
        await using var _b = babyClient;
        // not married: no partner online, so pc_try_adopt answers ADOPT_CHARACTER_NOT_FOUND (5) -> msg 744 + 5 - 1
        var r = await Gm(parent, "@adopt " + babyName);
        Assert.False(r.Ok);
        Assert.StartsWith("A parent or Baby was not found.", r.Message);
    }
}
