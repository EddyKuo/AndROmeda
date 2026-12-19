// Local batch 31 over real sockets, rathena commit 1c33058:
//  - party_leave's party_trade_bound_cancel (src/map/party.cpp:793) and party_member_withdraw's BOUND_PARTY removal
//    (823-831): ZC_CANCEL_EXCHANGE_ITEM, then ZC_DELETE_MEMBER_FROM_GROUP, then ZC_DELETE_ITEM_FROM_BODY;
//  - MF_PARTYLOCK in clif_parse_CreateParty2 (src/map/clif.cpp:13826-13829);
//  - @mapinfo (src/map/atcommand.cpp:4674-4964) with its partylock / guildlock line (4900-4903);
//  - @breakguild for a groups.yml group 1 player (level 0), which Game API 0.42 refused.
using System.Buffers.Binary;
using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class PartyBoundMapInfoTests(ServerFixture f)
{
    private const int MfPartyLock = 14, MfGuildLock = 45; // e_mapflag
    private static readonly CallContext System = new(Caller.System);

    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);
    private static byte[] Str(string s) => TestClient.Str(s);

    private async Task<(TestClient Client, int CharId)> EnterAsync(int x, int y, int group)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var p = f.Server.World.OnlineByAccount((int)c.Aid)!;
        await TestWait.Until(() => p.OnMap); // LoadEnd runs on the map queue
        Assert.True(p.OnMap);
        await p.Map!.Actor.Ask(() => p.Skills[1] = 9); // NV_BASIC 9: parties, trades and chat rooms
        await c.Map!.DrainAsync(0.5);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    private static List<string> Lines(List<byte[]> packets) => packets.Where(b => Id(b) == ZcNotifyPlayerchat.PacketId)
        .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();

    private static async Task<(List<string> Lines, List<byte[]> Packets)> SayAsync(TestClient c, string text)
    {
        await c.SayAsync(text);
        var all = await c.Map!.DrainAsync(1);
        return (Lines(all), all);
    }

    [Fact]
    public async Task LeavingThePartyCancelsAPartyBoundTradeFirstThenWithdrawsAndDeletesTheItems()
    {
        var (a, _) = await EnterAsync(150, 186, 99);
        await using var _a = a;
        var (b, _) = await EnterAsync(151, 186, 99);
        await using var _b = b;
        var (c, _) = await EnterAsync(152, 186, 0);
        await using var _c = c;

        await a.Map!.SendAsync(new CzMakeGroup2 { Name = Str("PB" + Guid.NewGuid().ToString("N")[..10]), ItemPickup = 0, ItemShare = 0 });
        Assert.Equal(0, ZcAckMakeGroup.Decode(await a.Map.ExpectAsync(ZcAckMakeGroup.PacketId)).Result);
        await a.Map.SendAsync(new CzPartyJoinReq { Name = Str(b.Name!) });
        var req = ZcPartyJoinReq.Decode(await b.Map!.ExpectAsync(ZcPartyJoinReq.PacketId));
        await b.Map.SendAsync(new CzPartyJoinReqAck { PartyId = (uint)req.Grid, Flag = 1 });
        await a.Map.ExpectAsync(ZcPartyJoinReqAck.PacketId);
        await b.Map.DrainAsync(0.5);

        // a party-bound stack (@itembound <item> <amount> 3: BOUND_PARTY needs a party)
        Assert.DoesNotContain((await SayAsync(b, "@itembound 501 3 3")).Lines, l => l.Contains("failed"));
        var pb = f.Server.World.OnlineByAccount((int)b.Aid)!;
        var index = await pb.Map!.Actor.Ask(() => pb.Inventory.First(i => i.Bound == 3).Index);

        await b.Map.SendAsync(new CzReqExchangeItem { Aid = c.Aid });
        await c.Map!.ExpectAsync(ZcReqExchangeItem2.PacketId);
        await c.Map.SendAsync(new CzAckExchangeItem { Result = 3 });
        await b.Map.ExpectAsync(ZcAckExchangeItem2.PacketId);
        await b.Map.SendAsync(new CzAddExchangeItem { Index = (ushort)(index + 2), Amount = 1 });
        Assert.Equal(0, ZcAckAddExchangeItem.Decode(await b.Map.ExpectAsync(ZcAckAddExchangeItem.PacketId)).Result);
        await b.Map.DrainAsync(0.3);
        await c.Map.DrainAsync(0.3);

        await b.Map.SendAsync(new CzReqLeaveGroup());
        var got = await b.Map.DrainAsync(1);
        int At(ushort id) => got.FindIndex(p => Id(p) == id);
        Assert.True(At(ZcCancelExchangeItem.PacketId) >= 0);
        Assert.True(At(ZcCancelExchangeItem.PacketId) < At(ZcDeleteMemberFromGroup.PacketId));
        Assert.True(At(ZcDeleteMemberFromGroup.PacketId) < At(ZcDeleteItemFromBody.PacketId));
        var del = ZcDeleteItemFromBody.Decode(got[At(ZcDeleteItemFromBody.PacketId)]);
        Assert.Equal((1, index + 2, 3), ((int)del.DeleteType, (int)del.Index, (int)del.Count));
        Assert.Contains(await c.Map.DrainAsync(0.5), p => Id(p) == ZcCancelExchangeItem.PacketId);
        Assert.Equal(0, pb.Character.PartyId ?? 0);
    }

    [Fact]
    public async Task PartylockRefusesCreatingAPartyWithMsg227()
    {
        var (a, _) = await EnterAsync(150, 188, 0);
        await using var _a = a;
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfPartyLock, 1).Ok);
            await a.Map!.SendAsync(new CzMakeGroup2 { Name = Str("PL" + Guid.NewGuid().ToString("N")[..10]), ItemPickup = 0, ItemShare = 0 });
            var got = await a.Map.DrainAsync(1);
            Assert.Equal(["Party modification is disabled on this map."], Lines(got));
            Assert.DoesNotContain(got, p => Id(p) == ZcAckMakeGroup.PacketId);
        }
        finally
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfPartyLock, 0).Ok);
        }
    }

    [Fact]
    public async Task MapInfoShowsTheCountsTheFlagLinesAndEachList()
    {
        var (a, _) = await EnterAsync(150, 190, 99);
        await using var _a = a;
        var (b, _) = await EnterAsync(152, 190, 0);
        await using var _b = b;
        await b.Map!.SendAsync(new CzCreateChatroom { Limit = 5, Type = 1, Password = [], Title = Str("mapinfo room") });
        Assert.Equal(0, ZcAckCreateChatroom.Decode(await b.Map.ExpectAsync(ZcAckCreateChatroom.PacketId)).Flag);

        var r = await SayAsync(a, "@mapinfo 4");
        Assert.Equal(["Please enter at least one valid list number (usage: @mapinfo <0-3> <map>).", "@mapinfo failed."], r.Lines);
        r = await SayAsync(a, "@mapinfo 0 nosuchmapx");
        Assert.Equal(["Map not found.", "@mapinfo failed."], r.Lines);

        var report = (await f.Server.Api.World.MapReportAsync(new CallContext(Caller.Gm(1, 99)), "prontera")).Value!;
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfPartyLock, 1).Ok);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 1).Ok);
            r = await SayAsync(a, "@mapinfo");
            Assert.Equal("------ Map Info ------", r.Lines[0]);
            Assert.StartsWith("Map: prontera | Players: ", r.Lines[1]);
            Assert.EndsWith($"| NPCs: {report.NpcCount} | Chats: {report.Chats} | Vendings: {report.Vendings}", r.Lines[1]);
            Assert.True(report.Chats >= 1);
            Assert.Equal("------ Map Flags ------", r.Lines[2]);
            Assert.Contains(r.Lines, l => l.StartsWith("PvP Flags:"));
            Assert.Contains(r.Lines, l => l.StartsWith("GvG Flags:"));
            Assert.Contains(r.Lines, l => l.StartsWith("Teleport Flags:"));
            Assert.Contains(r.Lines, l => l.StartsWith("Weather Flags:"));
            var other = Assert.Single(r.Lines, l => l.StartsWith("Other Flags:"));
            Assert.Contains(" PartyLock | GuildLock |", other);
            Assert.Equal(other, r.Lines[^1]); // list 0: nothing after the flags
        }
        finally
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfPartyLock, 0).Ok);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 0).Ok);
        }
        r = await SayAsync(a, "@mapinfo");
        Assert.DoesNotContain("PartyLock", Assert.Single(r.Lines, l => l.StartsWith("Other Flags:")));

        // 1: players, with the account id standing in for the session number
        r = await SayAsync(a, "@mapinfo 1");
        Assert.Contains("----- Players in Map -----", r.Lines);
        Assert.Contains($"Player '{a.Name}' (session #{a.Aid}) | Location: 150,190", r.Lines);
        Assert.Contains($"Player '{b.Name}' (session #{b.Aid}) | Location: 152,190", r.Lines);

        // 2: every NPC of mapdata->npc[], numbered from 1
        r = await SayAsync(a, "@mapinfo 2 prontera");
        var npcLines = r.Lines.SkipWhile(l => l != "----- NPCs in Map -----").Skip(1).ToList();
        Assert.Equal(report.NpcCount, npcLines.Count);
        Assert.StartsWith("NPC 1: ", npcLines[0]);
        Assert.Contains(" | Direction: ", npcLines[0]);

        // 3: the chat rooms owned by players on the map
        r = await SayAsync(a, "@mapinfo 3");
        var at = r.Lines.IndexOf("----- Chats in Map -----");
        Assert.True(at >= 0);
        var chat = r.Lines.IndexOf($"Chat: mapinfo room | Player: {b.Name} | Location: 152 190");
        Assert.True(chat > at);
        // map_msg.conf reads "%d: %[^\r\n]", so the leading spaces of msg 485 are gone as in rathena
        Assert.Equal("Users: 1/5 | Password:  | Public: Yes", r.Lines[chat + 1]);
    }

    [Fact]
    public async Task BreakGuildWorksForAGroupOnePlayer()
    {
        var (a, aCid) = await EnterAsync(150, 192, 1); // groups.yml "Super Player": level 0, breakguild: true
        await using var _a = a;
        var ctx = new CallContext(Caller.System, aCid);
        Assert.True(f.Server.Api.Guild.Create(ctx, "G1" + Guid.NewGuid().ToString("N")[..10], emperiumCheck: false).Ok);
        var id = 0;
        await TestWait.Until(() => (id = f.Server.Api.Guild.IdOf(System, aCid).Value) != 0);
        Assert.True(id > 0);
        await a.Map!.DrainAsync(0.5);
        var r = await SayAsync(a, "@breakguild");
        Assert.Empty(r.Lines); // 0.42 answered NotPermitted here ("@breakguild failed.")
        Assert.Equal(0, ZcAckDisorganizeGuildResult.Decode(Assert.Single(r.Packets, b => Id(b) == ZcAckDisorganizeGuildResult.PacketId)).Result);
        Assert.Equal(0, f.Server.Api.Guild.IdOf(System, aCid).Value);
    }
}
