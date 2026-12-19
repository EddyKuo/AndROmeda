// Map server requests for parties, friends and chat rooms: the clif_parse_* handlers
// of rathena src/map/clif.cpp (commit 1c33058) that only decode and call the game
// code: CreateParty2 13821, PartyInvite2 13858, ReplyPartyInvite2 13895, LeaveParty
// 13910, RemovePartyMember 13923, PartyChangeOption 13937, PartyMessage 13969,
// PartyChangeLeader 13982, PartyTick 17771, FriendsListAdd 15433, FriendsListReply
// 15486, FriendsListRemove 15555, CreateChatRoom 12368, ChatAddMember 12412,
// ChatRoomStatusChange 12428, ChangeChatOwner 12455, KickFromChat 12464, ChatLeave 12472.
// Parties and friends lock their own state (Core/Social) and run on the connection; chat rooms run on the map's queue.
// Register adds the routes to the map server's router.
//
// Leaving and expelling run on the player's map actor since local batch 31, so party_trade_bound_cancel's
// ZC_CANCEL_EXCHANGE_ITEM goes out before ZC_DELETE_MEMBER_FROM_GROUP as in rathena (party.cpp:728, 793, 827). The
// partylock messages are in Core/Social/PartyService.cs.
//
// Left out: the incorrect-name kick of clif_process_message.
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal sealed class SocialPackets(GameWorld world)
{
    private static string Text(byte[] b) => Encoding.Latin1.GetString(b).TrimEnd('\0');

    /// <summary>Adds the routes (MapServer.Routes.cs). The chat room jobs ran only while p.Map was still the map they
    /// were posted to (JobGuard.OnMap). Leaving and expelling have JobGuard.OnMap too since router3: clif_parse_LeaveParty and
    /// clif_parse_RemovePartyMember (clif.cpp:13910-13932) check nothing themselves, so only clif_parse's sd->prev check
    /// (clif.cpp:25792) stops them.</summary>
    public void Register(MapPacketRouter r)
    {
        r
            // ---- parties
            .OnConnection(CzMakeGroup2.PacketId, RouteGate.OnMap, async c =>
            {
                var x = CzMakeGroup2.Decode(c.Bytes);
                await world.Social.Parties.CreateFromClientAsync(c.Player, Text(x.Name), x.ItemPickup, x.ItemShare);
            })
            .OnConnection(CzPartyJoinReq.PacketId, RouteGate.OnMap, c => world.Social.Parties.Invite(c.Player, Text(CzPartyJoinReq.Decode(c.Bytes).Name)))
            .OnConnection(CzPartyJoinReqAck.PacketId, RouteGate.OnMap, c =>
            {
                var x = CzPartyJoinReqAck.Decode(c.Bytes);
                world.Social.Parties.ReplyInvite(c.Player, (int)x.PartyId, x.Flag);
            })
            .OnMapActor(CzReqLeaveGroup.PacketId, JobGuard.OnMap, c => _ => world.Social.Parties.Leave(c.Player, showMessage: true))
            .OnMapActor(CzReqExpelGroupMember.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqExpelGroupMember.Decode(c.Bytes);
                return _ => world.Social.Parties.Expel(c.Player, (int)x.Aid, Text(x.Name));
            })
            .OnConnection(CzChangeGroupexpoption.PacketId, RouteGate.OnMap, c => // the client cannot change the item rules with this one
                world.Social.Parties.ChangeOption(c.Player, (int)CzChangeGroupexpoption.Decode(c.Bytes).ExpOption, null))
            .OnConnection(CzGroupinfoChangeV2.PacketId, RouteGate.OnMap, c =>
            {
                var x = CzGroupinfoChangeV2.Decode(c.Bytes);
                world.Social.Parties.ChangeOption(c.Player, (int)x.ExpOption, (x.ItemPickup != 0 ? 1 : 0) | (x.ItemShare != 0 ? 2 : 0));
            })
            .OnConnection(CzRequestChatParty.PacketId, RouteGate.OnMap, c =>
            {
                // clif_process_message: the text must start with "<name> : "
                var text = CzRequestChatParty.Decode(c.Bytes).Message;
                var prefix = Encoding.Latin1.GetBytes(c.Player.Character.Name + " : ");
                if (text.Length < prefix.Length + 1 || !text.AsSpan().StartsWith(prefix)) return;
                // is_atcommand / sc.cant.chat under SC_NOCHAT (clif.cpp:10555-10559, Core/Status/Manner.cs)
                if (Core.Status.Manner.Blocks(c.Player, Core.Status.Manner.NoCommand | Core.Status.Manner.NoChat)) return;
                Core.Units.PlayerIdle.Touch(c.Player, Core.Units.PlayerIdle.Chat, world.Data.Battle); // clif.cpp:10567-10568
                world.Social.Parties.Message(c.Player, text);
            })
            .OnConnection(CzChangeGroupMaster.PacketId, RouteGate.OnMap, c =>
                world.Social.Parties.ChangeLeader(c.Player, world.OnlineByAccount((int)CzChangeGroupMaster.Decode(c.Bytes).Aid)))
            .OnConnection(CzPartyConfig.PacketId, RouteGate.OnMap, c =>
                world.Social.Parties.SetRefuseInvites(c.Player, CzPartyConfig.Decode(c.Bytes).RefuseInvite != 0))

            // ---- friends
            .OnConnection(CzAddFriends.PacketId, RouteGate.OnMap, c => world.Social.Friends.Add(c.Player, Text(CzAddFriends.Decode(c.Bytes).Name)))
            .OnConnection(CzAckReqAddFriends.PacketId, RouteGate.OnMap, c =>
            {
                var x = CzAckReqAddFriends.Decode(c.Bytes);
                world.Social.Friends.Reply(c.Player, (int)x.ReqAid, (int)x.Result);
            })
            .OnConnection(CzDeleteFriends.PacketId, RouteGate.OnMap, c =>
            {
                var x = CzDeleteFriends.Decode(c.Bytes);
                world.Social.Friends.Remove(c.Player, (int)x.Aid, (int)x.Cid);
            })

            // ---- chat rooms (map queue)
            .OnMapActor(CzCreateChatroom.PacketId, JobGuard.OnMap, c =>
            {
                if (c.Bytes.Length <= 15) return null; // no title: invalid input
                var x = CzCreateChatroom.Decode(c.Bytes);
                var bc = BattleConfigView.From(world.Data.Battle);
                return map => ChatRooms.Create(map, c.Player, x.Limit, x.Type != 0, x.Password, x.Title, world.NewUnitId(), bc);
            })
            .OnMapActor(CzReqEnterRoom.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqEnterRoom.Decode(c.Bytes);
                return map => ChatRooms.Join(map, c.Player, (int)x.ChatId, x.Password);
            })
            .OnMapActor(CzChangeChatroom.PacketId, JobGuard.OnMap, c =>
            {
                if (c.Bytes.Length <= 15) return null; // no title: invalid input
                var x = CzChangeChatroom.Decode(c.Bytes);
                return _ => ChatRooms.ChangeStatus(c.Player, x.Title, x.Password, x.Limit, x.Type != 0);
            })
            .OnMapActor(CzReqRoleChange.PacketId, JobGuard.OnMap, c =>
            {
                var name = CzReqRoleChange.Decode(c.Bytes).Name;
                return _ => ChatRooms.ChangeOwner(c.Player, name);
            })
            .OnMapActor(CzReqExpelMember.PacketId, JobGuard.OnMap, c =>
            {
                var name = CzReqExpelMember.Decode(c.Bytes).Name;
                return _ => ChatRooms.Kick(c.Player, name);
            })
            .OnMapActor(CzExitRoom.PacketId, JobGuard.OnMap, c => _ => ChatRooms.Leave(c.Player));
    }
}
