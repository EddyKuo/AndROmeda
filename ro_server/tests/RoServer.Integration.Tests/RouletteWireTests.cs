// The roulette window over a real socket (Host/Network/ItemUiPackets.Roulette.cs -> Core/Items/Roulette.cs):
// open, info, spin, claim and close, with the points kept in the character variables (RouletteBronze ...).
using RoServer.Core.Items;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class RouletteWireTests(ServerFixture f)
{
    [Fact]
    public async Task OpenSpinClaimAndClose()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191, 0);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = f.Server.World.OnlineByChar(cid)!;
        var ctx = new CallContext(Caller.System, cid);
        Assert.Equal(new RoulettePoints(0, 0, 2), f.Server.Api.ItemUi.AddRoulettePoints(ctx, 0, 0, 2).Value);
        Assert.Equal(2, f.Server.ScriptVars.Vars.GetNum(cid, Roulette.BronzeVar)); // pc_setreg2

        await c.Map!.SendAsync(new CzReqOpenRoulette());
        var open = ZcAckOpenRoulette.Decode(await c.Map.ExpectAsync(ZcAckOpenRoulette.PacketId));
        Assert.Equal((0, 0, 2, -1), ((int)open.Result, open.GoldPoint, open.BronzePoint, (int)open.Idx));

        await c.Map.SendAsync(new CzReqRouletteInfo());
        var info = ZcAckRouletteInfo.Decode(await c.Map.ExpectAsync(ZcAckRouletteInfo.PacketId));
        Assert.Equal(42, info.ItemInfo.Count);

        await c.Map.SendAsync(new CzReqGenerateRoulette());
        var gen = ZcAckGenerateRoulette.Decode(await c.Map.ExpectAsync(ZcAckGenerateRoulette.PacketId));
        Assert.Contains(gen.Result, new byte[] { (byte)RouletteGenerate.Success, (byte)RouletteGenerate.Losing });
        Assert.Equal((0, 1), ((int)gen.Step, gen.RemainBronze));
        var prize = info.ItemInfo.Single(i => i.Row == 0 && i.Position == gen.Idx);

        // the wheel turns for 6 s (clif_parse_roulette_generate); let it stop instead of waiting
        var map = f.Server.World.Map("prontera")!;
        await map.Actor.Ask(() => { ItemUiState.Of(live).RouletteTick = 0; return 0; });
        await c.Map.SendAsync(new CzRecvRouletteItem { Condition = 0 });
        var recv = ZcRecvRouletteItem.Decode(await c.Map.ExpectAsync(ZcRecvRouletteItem.PacketId));
        Assert.Equal((byte)RouletteRecv.Success, recv.Result);
        var detail = f.Server.Api.Player.GetDetail(ctx, cid).Value!;
        Assert.Contains(detail.Items, i => i.ItemId == prize.ItemId);

        await c.Map.SendAsync(new CzReqCloseRoulette());
        await TestWait.Until(() => !ItemUiState.Of(live).RouletteOpen);
        Assert.False(ItemUiState.Of(live).RouletteOpen);
    }
}
