// Parties, friends and chat rooms over real sockets with three clients (Core/Social,
// Host/Network/SocialPackets.cs, Host/Persistence/SocialStore.cs).
using System.Buffers.Binary;
using RoServer.Core.Items;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class SocialTests(ServerFixture f)
{
    private static byte[] Str(string s) => TestClient.Str(s);

    private async Task<TestClient> Enter(int x, int y)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, y);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var p = f.Server.World.OnlineByAccount((int)c.Aid)!;
        await TestWait.Until(() => p.OnMap); // LoadEnd runs on the map queue
        Assert.True(p.OnMap);
        await p.Map!.Actor.Ask(() => p.Skills[1] = 9); // NV_BASIC 9: parties and chat rooms
        return c;
    }

    [Fact]
    public async Task PartyCreateInviteChatAndEvenShare()
    {
        await using var a = await Enter(150, 180);
        await using var b = await Enter(151, 180);
        var name = "S" + Guid.NewGuid().ToString("N")[..10];

        await a.Map!.SendAsync(new CzMakeGroup2 { Name = Str(name), ItemPickup = 0, ItemShare = 0 });
        Assert.Equal(0, ZcAckMakeGroup.Decode(await a.Map.ExpectAsync(ZcAckMakeGroup.PacketId)).Result);
        var pa = f.Server.World.OnlineByAccount((int)a.Aid)!;
        var pid = pa.Character.PartyId!.Value;

        await a.Map.SendAsync(new CzPartyJoinReq { Name = Str(b.Name!) });
        var req = ZcPartyJoinReq.Decode(await b.Map!.ExpectAsync(ZcPartyJoinReq.PacketId));
        Assert.Equal(pid, req.Grid);
        await b.Map.SendAsync(new CzPartyJoinReqAck { PartyId = (uint)req.Grid, Flag = 1 });
        Assert.Equal((int)Core.Social.PartyReply.Accepted, ZcPartyJoinReqAck.Decode(await a.Map.ExpectAsync(ZcPartyJoinReqAck.PacketId)).Result);
        ZcGroupList list;
        do list = ZcGroupList.Decode(await b.Map.ExpectAsync(ZcGroupList.PacketId));
        while (list.Members.Count < 2);
        Assert.Equal([a.Aid, b.Aid], list.Members.Select(m => m.Aid).Order());

        // party chat reaches both, the sender included
        await a.Map.SendAsync(new CzRequestChatParty { Message = Str($"{a.Name} : hello party") });
        Assert.Equal($"{a.Name} : hello party", System.Text.Encoding.Latin1.GetString(ZcNotifyChatParty.Decode(await b.Map.ExpectAsync(ZcNotifyChatParty.PacketId)).Message).TrimEnd('\0'));
        await a.Map.ExpectAsync(ZcNotifyChatParty.PacketId);

        // even share on, then A alone kills a Poring: 150 base split by two members alive on the map
        await a.Map.SendAsync(new CzGroupinfoChangeV2 { ExpOption = 1, ItemPickup = 0, ItemShare = 0 });
        Assert.Equal(1u, ZcReqGroupinfoChangeV2.Decode(await b.Map.ExpectAsync(ZcReqGroupinfoChangeV2.PacketId)).ExpOption);
        var map = pa.Map!;
        var poring = f.Server.World.Data.Mobs.Get(1002)!;
        await map.Actor.Ask(() =>
        {
            MobRewards.Distribute(map, poring, poring.Level, pa.X, pa.Y, [(pa, 55)], f.Server.World.Data, pa, new NoDropRandom());
            return true;
        });
        foreach (var c in new[] { a, b })
        {
            ZcNotifyExp2 exp;
            do exp = ZcNotifyExp2.Decode(await c.Map!.ExpectAsync(ZcNotifyExp2.PacketId));
            while (exp.VarId != Core.World.Sp.BaseExp);
            Assert.Equal(75, exp.Amount);
        }

        // stored: the party row and both members' party_id
        await f.Server.World.Social.Flush();
        var stored = await new SocialStore(f.Db).LoadPartyAsync(pid);
        Assert.NotNull(stored);
        Assert.Equal(name, stored!.Name);
        Assert.Equal(1, stored.Exp);
        Assert.Equal(2, stored.Members.Count);
    }

    [Fact]
    public async Task FriendRequestAndChatRoom()
    {
        await using var a = await Enter(150, 184);
        await using var c = await Enter(152, 184);

        await a.Map!.SendAsync(new CzAddFriends { Name = Str(c.Name!) });
        var req = ZcReqAddFriends.Decode(await c.Map!.ExpectAsync(ZcReqAddFriends.PacketId));
        Assert.Equal(a.Aid, req.ReqAid);
        await c.Map.SendAsync(new CzAckReqAddFriends { ReqAid = req.ReqAid, ReqGid = req.ReqGid, Result = 1 });
        var added = ZcAddFriendsList.Decode(await a.Map.ExpectAsync(ZcAddFriendsList.PacketId));
        Assert.Equal(0, added.Result);
        Assert.Equal(c.Name, System.Text.Encoding.Latin1.GetString(added.Name).TrimEnd('\0'));
        await f.Server.World.Social.Flush();

        // C opens a public room; A sees it on the board, joins and leaves
        await c.Map.SendAsync(new CzCreateChatroom { Limit = 5, Type = 1, Password = [], Title = Str("room") });
        Assert.Equal(0, ZcAckCreateChatroom.Decode(await c.Map.ExpectAsync(ZcAckCreateChatroom.PacketId)).Flag);
        var board = ZcRoomNewentry.Decode(await a.Map.ExpectAsync(ZcRoomNewentry.PacketId));
        Assert.Equal("room", System.Text.Encoding.Latin1.GetString(board.Title.Select(t => t.C).ToArray()));
        await a.Map.SendAsync(new CzReqEnterRoom { ChatId = (uint)board.Id, Password = [] });
        var enter = ZcEnterRoom.Decode(await a.Map.ExpectAsync(ZcEnterRoom.PacketId));
        Assert.Equal(2, enter.Members.Count);
        Assert.Equal(2, ZcMemberNewentry.Decode(await c.Map.ExpectAsync(ZcMemberNewentry.PacketId)).Count);
        await a.Map.SendAsync(new CzExitRoom());
        Assert.Equal(1, ZcMemberExit.Decode(await c.Map.ExpectAsync(ZcMemberExit.PacketId)).Count);
    }

    private sealed class NoDropRandom : Core.Battle.IBattleRandom
    {
        public int Next(int n) => n - 1;
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);
}
