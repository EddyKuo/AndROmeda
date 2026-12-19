// trade50: a trade between two clients on two maps through the network and the database, and @trade <name>
// (rathena src/map/atcommand.cpp:7755-7775, trade.cpp:79-84 and 142-149, commit 1c33058). The races between the two
// map actors are in RoServer.GameApi.Tests/CrossMapTradeTests.cs.
using System.Buffers.Binary;
using Dapper;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class CrossMapTradeWireTests(ServerFixture f)
{
    private async Task<(TestClient Client, int CharId, Player Live)> EnterAsync(string map, int x, int y, int group)
    {
        var user = await f.NewAccountWithCharAsync(map, x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        await c.Map!.DrainAsync(0.3);
        // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        Assert.True(f.Server.Api.Skill.SetSkill(new CallContext(Caller.System, cid), 1, 1).Ok);
        return (c, cid, p!);
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private int PotionIndex(int cid) =>
        f.Server.Api.Player.GetDetail(new CallContext(Caller.System), cid).Value!.Items.First(i => i.ItemId == 501).Index;

    private async Task<long> CountAsync(string sql, object args)
    {
        await using var c = await f.Db.OpenAsync();
        return await c.ExecuteScalarAsync<long>(sql, args);
    }

    private Task<long> PotionsInDbAsync(int cid) =>
        CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @cid AND container = 0 AND nameid = 501", new { cid });

    [Fact]
    public async Task TwoAdminsOnTwoMapsTradeAndTheDatabaseHasBothSidesAtOnce()
    {
        var (a, aCid, aLive) = await EnterAsync("prontera", 156, 191, 99);
        var (b, bCid, bLive) = await EnterAsync("izlude", 128, 114, 99);
        await using var _a = a;
        await using var _b = b;
        Assert.True(f.Server.Api.Player.AddZeny(new CallContext(Caller.System, aCid), 500).Ok);
        var (aPotions, bPotions) = (await PotionsInDbAsync(aCid), await PotionsInDbAsync(bCid));

        await a.Map!.SendAsync(new CzReqExchangeItem { Aid = (uint)bLive.AccountId });
        Assert.Equal((uint)aLive.AccountId, ZcReqExchangeItem2.Decode(await b.Map!.ExpectAsync(ZcReqExchangeItem2.PacketId)).TargetId);
        await b.Map.SendAsync(new CzAckExchangeItem { Result = 3 });
        Assert.Equal(3, ZcAckExchangeItem2.Decode(await b.Map.ExpectAsync(ZcAckExchangeItem2.PacketId)).Result);
        Assert.Equal(3, ZcAckExchangeItem2.Decode(await a.Map.ExpectAsync(ZcAckExchangeItem2.PacketId)).Result);
        await a.Map.SendAsync(new CzAddExchangeItem { Index = (ushort)(PotionIndex(aCid) + 2), Amount = 2 });
        Assert.Equal(0, ZcAckAddExchangeItem.Decode(await a.Map.ExpectAsync(ZcAckAddExchangeItem.PacketId)).Result);
        Assert.Equal((501u, 2), ZcAddExchangeItem3.Decode(await b.Map.ExpectAsync(ZcAddExchangeItem3.PacketId)) is var item ? (item.ItemId, item.Amount) : default);
        await a.Map.SendAsync(new CzAddExchangeItem { Index = 0, Amount = 100 }); // zeny
        Assert.Equal(100, ZcAddExchangeItem3.Decode(await b.Map.ExpectAsync(ZcAddExchangeItem3.PacketId)).Amount);
        await b.Map.SendAsync(new CzAddExchangeItem { Index = (ushort)(PotionIndex(bCid) + 2), Amount = 1 });
        await a.Map.ExpectAsync(ZcAddExchangeItem3.PacketId);
        await a.Map.SendAsync(new CzConcludeExchangeItem());
        await b.Map.ExpectAsync(ZcConcludeExchangeItem.PacketId);
        await b.Map.SendAsync(new CzConcludeExchangeItem());
        await a.Map.ExpectAsync(ZcConcludeExchangeItem.PacketId);
        await a.Map.SendAsync(new CzExecExchangeItem());
        await b.Map.SendAsync(new CzExecExchangeItem());

        Assert.Equal(0, ZcExecExchangeItem.Decode(await a.Map.ExpectAsync(ZcExecExchangeItem.PacketId)).Result);
        Assert.Equal(0, ZcExecExchangeItem.Decode(await b.Map.ExpectAsync(ZcExecExchangeItem.PacketId)).Result);
        // one transaction wrote both before either client heard of it
        Assert.Equal(aPotions - 1, await PotionsInDbAsync(aCid));
        Assert.Equal(bPotions + 1, await PotionsInDbAsync(bCid));
        Assert.Equal(400, await CountAsync("SELECT zeny FROM \"char\" WHERE char_id = @aCid", new { aCid }));
        Assert.Equal(100, await CountAsync("SELECT zeny FROM \"char\" WHERE char_id = @bCid", new { bCid }));
    }

    [Fact]
    public async Task APartnerWhoDisconnectsCancelsTheTradeOnTheOtherMap()
    {
        var (a, aCid, aLive) = await EnterAsync("prontera", 156, 191, 99);
        var (b, bCid, bLive) = await EnterAsync("izlude", 128, 114, 99);
        await using var _a = a;
        var aPotions = await PotionsInDbAsync(aCid);
        await a.Map!.SendAsync(new CzReqExchangeItem { Aid = (uint)bLive.AccountId });
        await b.Map!.ExpectAsync(ZcReqExchangeItem2.PacketId);
        await b.Map.SendAsync(new CzAckExchangeItem { Result = 3 });
        await a.Map.ExpectAsync(ZcAckExchangeItem2.PacketId);
        await a.Map.SendAsync(new CzAddExchangeItem { Index = (ushort)(PotionIndex(aCid) + 2), Amount = 2 });
        await b.Map.ExpectAsync(ZcAddExchangeItem3.PacketId);
        await a.Map.DrainAsync(0.2);
        await b.DisposeAsync(); // unit_remove_map: trade_tradecancel (unit.cpp:3641-3642)
        var got = await a.Map.ExpectAsync(ZcCancelExchangeItem.PacketId);
        Assert.Equal(ZcCancelExchangeItem.PacketId, Id(got));
        await TestWait.Until(() => f.Server.World.OnlineByChar(bCid) is null);
        Assert.Equal(aPotions, f.Server.Api.Inventory.Count(new CallContext(Caller.System, aCid), 501).Value);
        Assert.False(RoServer.Core.Items.Trade.IsTrading(aLive));
    }

    [Fact]
    public async Task TradeCommandRequestsATradeWithAPlayerOnAnotherMap()
    {
        var (a, aCid, aLive) = await EnterAsync("prontera", 156, 191, 99);
        var (b, _, bLive) = await EnterAsync("izlude", 128, 114, 0);
        await using var _a = a;
        await using var _b = b;
        Task<GmCommandResult> Gm(string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), aCid, command);

        Assert.Equal("Please enter a player name (usage: @trade <char name>).\n@trade failed.", (await Gm("@trade")).Message); // msg 1230
        Assert.Equal("Character not found.\n@trade failed.", (await Gm("@trade nosuchplayer" + Guid.NewGuid().ToString("N")[..6])).Message); // msg 3
        var r = await Gm("@trade " + bLive.Character.Name);
        Assert.True(r.Ok, r.Message);
        var req = ZcReqExchangeItem2.Decode(await b.Map!.ExpectAsync(ZcReqExchangeItem2.PacketId));
        Assert.Equal((uint)aLive.AccountId, req.TargetId);
        // the player answers from its own map: the GM's group has the command, the player's does not (trade.cpp:141-149)
        await b.Map.SendAsync(new CzAckExchangeItem { Result = 3 });
        Assert.Equal(0, ZcAckExchangeItem2.Decode(await b.Map.ExpectAsync(ZcAckExchangeItem2.PacketId)).Result); // TRADE_ACK_TOOFAR
        await TestWait.Until(() => RoServer.Core.Items.TradeState.Of(aLive).PartnerId == 0, what: "the requester's partner cleared"); // tsd->trade_partner = {0,0}
        Assert.DoesNotContain(await a.Map!.DrainAsync(0.3), p => Id(p) == ZcAckExchangeItem2.PacketId);
    }
}
