// Party and friend groups (§5.4 Social, M4): Party.Get and the rest. Values and the interface
// only; RoServer.Core implements them (Core/Social/PartyService.cs, FriendService.cs,
// Core/Api/SocialApiService.cs). No party events: §5.5 lists none.
namespace RoServer.GameApi;

/// <summary>A party (rathena party_data / s_party): exp share 0 or 1, item flags 1 shared pickup, 2 random loot share.</summary>
public sealed record PartyInfo(int PartyId, string Name, int ExpShare, int ItemShare, IReadOnlyList<PartyMemberInfo> Members);

/// <summary>One party member (s_party_member) with the map they were last seen on.</summary>
public sealed record PartyMemberInfo(int AccountId, int CharId, string Name, int Class, int BaseLevel, string Map, bool Leader, bool Online);

/// <summary>One entry of a character's friend list (s_friend).</summary>
public sealed record FriendInfo(int AccountId, int CharId, string Name, bool Online);

public interface IPartyApi
{
    /// <summary>party_search: the party by id. NotFound when the server does not hold it (no member online since start).</summary>
    ApiResult<PartyInfo> Get(CallContext ctx, int partyId);
    /// <summary>status.party_id of an online character (getcharid(1)); 0 when not in a party. NotFound when offline.</summary>
    ApiResult<int> Of(CallContext ctx, int charId);
    /// <summary>
    /// party_create for the subject (script party_create, @party): Value = the new party id. Unavailable when the
    /// subject is in a party already or the name is empty or taken. NoSubject without an online subject.
    /// </summary>
    Task<ApiResult<int>> Create(CallContext ctx, string name, bool sharedPickup, bool randomShare);
    /// <summary>party_leave for the subject (a leaving leader breaks the party). Unavailable when not in a party.</summary>
    ApiResult Leave(CallContext ctx);
    /// <summary>party_changeleader: the subject (the leader) hands the party to an online member. Unavailable when refused.</summary>
    ApiResult ChangeLeader(CallContext ctx, int newLeaderCharId);
    /// <summary>party_changeoption: the subject (the leader) sets exp share and the item flags. Unavailable when refused.</summary>
    ApiResult SetOptions(CallContext ctx, bool expShare, bool sharedPickup, bool randomShare);

    // The script commands of rathena (script.cpp). Their Value is the number the command returns.

    /// <summary>party_searchname: the id of the loaded party with this name, compared without case (strncmpi; exact
    /// before 0.39). NotFound otherwise.</summary>
    ApiResult<int> Find(CallContext ctx, string name);
    /// <summary>is_party_leader: the subject leads the party (partyId 0: the subject's own). NoSubject when offline.</summary>
    ApiResult<bool> IsLeader(CallContext ctx, int partyId);
    /// <summary>
    /// party_addmember: the online character joins the party. Value 1 joined, 0 refused, -1 character not online,
    /// -2 already in a party, -3 no such party, -4 full, -5 another character of the account is a member.
    /// </summary>
    ApiResult<int> AddMember(CallContext ctx, int partyId, int charId);
    /// <summary>
    /// party_delmember (party_removemember2): an online character leaves its party (-3 when in none); an offline one
    /// is removed from partyId (-2 no such party, -1 not a member). Value 1 when done.
    /// </summary>
    ApiResult<int> RemoveMember(CallContext ctx, int charId, int partyId);
    /// <summary>
    /// party_changeleader: the online character leads partyId. Value 1 changed, 0 no leader found, -1 no such party,
    /// -2 character not online, -3 not in the party, -4 already the leader.
    /// </summary>
    ApiResult<int> SetLeader(CallContext ctx, int partyId, int charId);
    /// <summary>party_changeoption: option 0 exp share, 1 shared pickup, 2 random share. Value 1 done, 0 bad option, -1 no party.</summary>
    ApiResult<int> ChangeOption(CallContext ctx, int partyId, int option, int flag);
    /// <summary>party_destroy: breaks the party (an online leader leaves). Value 1 done, 0 not (no party, instance block).</summary>
    ApiResult<int> Destroy(CallContext ctx, int partyId);
}

public interface IFriendApi
{
    /// <summary>The friend list of an online character. NotFound when offline.</summary>
    ApiResult<IReadOnlyList<FriendInfo>> List(CallContext ctx, int charId);
}

/// <summary>
/// Parties and friend lists as one group (IGameApi.Social, since 0.45; PRD §5.4 Social). The operations keep the
/// permission names of the interface that declares them (Party.Get, Friend.List). IGameApi.Party and Friend are
/// obsolete aliases of this group, removed in 1.0.
/// </summary>
public interface ISocialApi : IPartyApi, IFriendApi
{
}
