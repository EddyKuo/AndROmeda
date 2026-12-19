// What map_session_data keeps for parties, friends and chat rooms: party_invite,
// party_invite_account, party_creating, party_joining, status.friends[],
// friend_req, chatID and status.disable_partyinvite (rathena src/map/pc.hpp,
// src/common/mmo.hpp; commit 1c33058). Kept beside the Player like the other
// systems do (Storage.cs, Trade.cs) so Player.cs stays as it is.
//
// Ownership: the party fields belong to PartyService (its lock), the friend
// fields to FriendService (its lock), ChatId and the party dot position to the
// player's map actor.
using System.Runtime.CompilerServices;
using RoServer.Core.Units;

namespace RoServer.Core.Social;

/// <summary>s_friend (mmo.hpp): an entry of a friend list.</summary>
public sealed record FriendEntry(int AccountId, int CharId, string Name);

public sealed class SocialState
{
    private static readonly ConditionalWeakTable<Player, SocialState> States = new();
    public static SocialState Of(Player p) => States.GetValue(p, _ => new SocialState());

    // ---- party (PartyService lock)
    /// <summary>sd->party_invite: the party that invited this player, 0 for none.</summary>
    internal int PartyInvite;
    /// <summary>sd->party_invite_account: the account that sent the invite.</summary>
    internal int PartyInviteAccount;
    internal bool PartyCreating;
    internal bool PartyJoining;
    /// <summary>sd->status.disable_partyinvite (CZ_PARTY_CONFIG, /refuse); saved by the social store.</summary>
    public bool DisablePartyInvite { get; internal set; }

    // ---- friends (FriendService lock)
    internal readonly List<FriendEntry> Friends = [];
    /// <summary>sd->friend_req: the character a friend request is open with.</summary>
    internal int FriendReq;

    // ---- the player's map actor
    /// <summary>sd->chatID: the chat room the player is in, 0 for none (pc_cant_act).</summary>
    public int ChatId { get; internal set; }
    /// <summary>party_data.data[i].x / y: the last position sent by the party position timer.</summary>
    internal int DotX, DotY;
}
