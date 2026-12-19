// The Clan service of the Game API (IClanApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.M5.cs:
// Game API of the smaller M5 systems (GameApi/M5Systems.cs): achievements, cash points and the cash shop,
// the bank, clans, marriage and adoption. The work is in Core/Achievements, Core/Economy and Core/Social;
// this file checks permissions, finds the players and runs each change on the player's map queue.
using RoServer.Core.Achievements;
using RoServer.Core.Economy;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class ClanApiService : ApiServiceBase, IClanApi
{
    internal ClanApiService(GameApiFacade api) : base(api) { }

    // ---------------------------------------------------------------- Clan

    private ClanInfo Info(Social.Clan c) => new(c.Id, c.Name, c.Master, c.Map, c.MaxMember, _world.Clans.OnlineCount(c.Id),
        c.Alliances.Where(a => a.Opposition == 0).Select(a => a.Name).ToList(), c.Alliances.Where(a => a.Opposition == 1).Select(a => a.Name).ToList());

    ApiResult<ClanInfo> IClanApi.Get(CallContext ctx, int clanId)
    {
        if (Denied(ctx, "Clan.Get")) return ResultCode.NotPermitted;
        return _world.Clans.Search(clanId) is { } c ? ApiResult<ClanInfo>.Success(Info(c)) : ResultCode.NotFound;
    }

    ApiResult<int> IClanApi.Of(CallContext ctx)
    {
        if (Denied(ctx, "Clan.Of")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(p.Character.ClanId ?? 0);
    }

    ApiResult IClanApi.Join(CallContext ctx, int clanId)
    {
        if (Denied(ctx, "Clan.Join")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Clans.Search(clanId) is null) return ResultCode.NotFound;
        return OnMapSync(p, () => _world.Clans.Join(p, clanId) ? ApiResult.Success : ResultCode.Unavailable);
    }

    ApiResult IClanApi.Leave(CallContext ctx)
    {
        if (Denied(ctx, "Clan.Leave")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => _world.Clans.Leave(p) ? ApiResult.Success : ResultCode.Unavailable);
    }
}
