// The Mercenary service of the Game API (IMercenaryApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Companion.cs:
// Game API: the Homunculus and Mercenary groups (PRD §5.4). The rules live in Units/HomunculusPort.cs and
// Units/MercenaryPort.cs; this file checks the caller, finds the subject and runs the rule on its map queue (P3).
// Ported from rathena (commit 1c33058), GPL-3.0, for the argument checks:
//  - atcommand.cpp:8304-8333 ACMD_FUNC(homlevel), 8388-8410 ACMD_FUNC(makehomun), 8417-8438 ACMD_FUNC(homfriendly),
//    8444-8465 ACMD_FUNC(homhungry)
//  - script.cpp:12700-12715 BUILDIN_FUNC(homunculus_evolution), 20729-20746 BUILDIN_FUNC(mercenary_create)
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class MercenaryApiService : ApiServiceBase, IMercenaryApi
{
    internal MercenaryApiService(GameApiFacade api) : base(api) { }

    private static MercenaryInfo Info(Units.Mercenary md, long now) => new(md.Id, md.MercId, md.Db.Id, md.Db.Name, md.Db.Level,
        md.Hp, md.MaxHp, md.Sp, md.MaxSp, md.KillCount, md.Lifetime(now), MercenaryPort.Faith(md), MercenaryPort.Calls(md),
        md.Map is { } m ? new MapPosition(m.Name, md.X, md.Y) : null);

    // ---- Mercenary ----

    ApiResult<MercenaryInfo> IMercenaryApi.Get(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Mercenary.Get")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMapSync(p, () => p.Merc is { } md ? ApiResult<MercenaryInfo>.Success(Info(md, p.Map?.Now ?? _world.Clock.NowMs)) : ResultCode.NotFound);
    }

    ApiResult<MercenaryInfo> IMercenaryApi.Create(CallContext ctx, int classId, int lifetimeMs)
    {
        if (Denied(ctx, "Mercenary.Create")) return ResultCode.NotPermitted;
        if (lifetimeMs <= 0) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Mercenaries.Get(classId) is null) return ResultCode.NotFound;
        return OnMapSync(p, () =>
        {
            if (p.Merc is not null) return ResultCode.Unavailable;
            var now = p.Map?.Now ?? _world.Clock.NowMs;
            var md = MercenaryPort.Create(p.Map, p, classId, lifetimeMs, _world.Data, _world.NewUnitId(), now);
            return md is null ? ResultCode.NotFound : ApiResult<MercenaryInfo>.Success(Info(md, now));
        });
    }

    // Ported from rathena src/map/script.cpp:20774-20786 (BUILDIN_FUNC(mercenary_heal)) (commit 1c33058), GPL-3.0
    ApiResult IMercenaryApi.Heal(CallContext ctx, int hp, int sp)
    {
        if (Denied(ctx, "Mercenary.Heal")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Merc is not { Map: { } map } md) return ResultCode.NotFound;
            Skills.SkillHelpers.Heal(map, md, hp, sp);
            return ApiResult.Success;
        });
    }

    ApiResult IMercenaryApi.Dismiss(CallContext ctx, int reply)
    {
        if (Denied(ctx, "Mercenary.Dismiss")) return ResultCode.NotPermitted;
        if (reply is < 0 or > 3) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Merc is not { } md) return ResultCode.NotFound;
            MercenaryPort.Delete(p.Map, md, reply, _world.Data);
            return ApiResult.Success;
        });
    }
}
