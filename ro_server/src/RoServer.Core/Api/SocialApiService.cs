// The Social service of the Game API (IPartyApi, IFriendApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Social.cs:
// Game API: the Party and Friend groups (PRD §5.4 Social, M4). The work is PartyService's and
// FriendService's (Core/Social), which keep their own locks; this file checks permissions and
// maps results.
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class SocialApiService : ApiServiceBase, ISocialApi
{
    internal SocialApiService(GameApiFacade api) : base(api) { }

    private static PartyInfo Info(Social.PartyView p) => new(p.Id, p.Name, p.Exp, p.Item,
        p.Members.Select(m => new PartyMemberInfo(m.AccountId, m.CharId, m.Name, m.Class, m.Lv, m.Map, m.Leader, m.Online)).ToList());

    ApiResult<PartyInfo> IPartyApi.Get(CallContext ctx, int partyId)
    {
        if (Denied(ctx, "Party.Get")) return ResultCode.NotPermitted;
        return _world.Social.Parties.Get(partyId) is { } p ? ApiResult<PartyInfo>.Success(Info(p)) : ResultCode.NotFound;
    }

    ApiResult<int> IPartyApi.Of(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Party.Of")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return ApiResult<int>.Success(p.Character.PartyId ?? 0);
    }

    async Task<ApiResult<int>> IPartyApi.Create(CallContext ctx, string name, bool sharedPickup, bool randomShare)
    {
        if (Denied(ctx, "Party.Create")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var id = await _world.Social.Parties.CreateAsync(p, name, sharedPickup ? 1 : 0, randomShare ? 1 : 0);
        return id > 0 ? ApiResult<int>.Success(id) : ResultCode.Unavailable;
    }

    ApiResult IPartyApi.Leave(CallContext ctx)
    {
        if (Denied(ctx, "Party.Leave")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return _world.Social.Parties.Leave(p) ? ApiResult.Success : ResultCode.Unavailable;
    }

    ApiResult IPartyApi.ChangeLeader(CallContext ctx, int newLeaderCharId)
    {
        if (Denied(ctx, "Party.ChangeLeader")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return _world.Social.Parties.ChangeLeader(p, _world.OnlineByChar(newLeaderCharId)) > 0 ? ApiResult.Success : ResultCode.Unavailable;
    }

    ApiResult IPartyApi.SetOptions(CallContext ctx, bool expShare, bool sharedPickup, bool randomShare)
    {
        if (Denied(ctx, "Party.SetOptions")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return _world.Social.Parties.ChangeOption(p, expShare ? 1 : 0, (sharedPickup ? 1 : 0) | (randomShare ? 2 : 0))
            ? ApiResult.Success : ResultCode.Unavailable;
    }

    ApiResult<int> IPartyApi.Find(CallContext ctx, string name)
    {
        if (Denied(ctx, "Party.Find")) return ResultCode.NotPermitted;
        return _world.Social.Parties.FindByName(name) is var id and > 0 ? ApiResult<int>.Success(id) : ResultCode.NotFound;
    }

    ApiResult<bool> IPartyApi.IsLeader(CallContext ctx, int partyId)
    {
        if (Denied(ctx, "Party.IsLeader")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (partyId == 0) partyId = p.Character.PartyId ?? 0;
        return ApiResult<bool>.Success(_world.Social.Parties.IsLeader(p, partyId));
    }

    ApiResult<int> IPartyApi.AddMember(CallContext ctx, int partyId, int charId)
    {
        if (Denied(ctx, "Party.AddMember")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ApiResult<int>.Success(-1);
        return ApiResult<int>.Success(_world.Social.Parties.ScriptAddMember(partyId, p));
    }

    ApiResult<int> IPartyApi.RemoveMember(CallContext ctx, int charId, int partyId)
    {
        if (Denied(ctx, "Party.RemoveMember")) return ResultCode.NotPermitted;
        return ApiResult<int>.Success(_world.Social.Parties.ScriptRemove(_world.OnlineByChar(charId), charId, partyId));
    }

    ApiResult<int> IPartyApi.SetLeader(CallContext ctx, int partyId, int charId)
    {
        if (Denied(ctx, "Party.SetLeader")) return ResultCode.NotPermitted;
        if (_world.Social.Parties.Get(partyId) is null) return ApiResult<int>.Success(-1);
        if (_world.OnlineByChar(charId) is not { } p) return ApiResult<int>.Success(-2);
        return ApiResult<int>.Success(_world.Social.Parties.ScriptChangeLeader(partyId, p));
    }

    ApiResult<int> IPartyApi.ChangeOption(CallContext ctx, int partyId, int option, int flag)
    {
        if (Denied(ctx, "Party.ChangeOption")) return ResultCode.NotPermitted;
        return ApiResult<int>.Success(_world.Social.Parties.SetOption(partyId, option, flag));
    }

    ApiResult<int> IPartyApi.Destroy(CallContext ctx, int partyId)
    {
        if (Denied(ctx, "Party.Destroy")) return ResultCode.NotPermitted;
        return ApiResult<int>.Success(_world.Social.Parties.Destroy(partyId));
    }

    ApiResult<IReadOnlyList<FriendInfo>> IFriendApi.List(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Friend.List")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        IReadOnlyList<FriendInfo> list = _world.Social.Friends.List(p)
            .Select(f => new FriendInfo(f.AccountId, f.CharId, f.Name, _world.OnlineByChar(f.CharId) is not null)).ToList();
        return ApiResult<IReadOnlyList<FriendInfo>>.Success(list);
    }
}
