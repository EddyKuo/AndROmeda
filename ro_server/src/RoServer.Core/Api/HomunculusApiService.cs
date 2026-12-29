// The Homunculus service of the Game API (IHomunculusApi), composed by GameApiFacade. Split out of the GameApiImpl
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

internal sealed partial class HomunculusApiService : ApiServiceBase, IHomunculusApi
{
    internal HomunculusApiService(GameApiFacade api) : base(api) { }

    private static HomunculusInfo Info(Units.Homunculus hd) => new(hd.Id, hd.HomunId, hd.Class, hd.HomName, hd.HomLevel, hd.Exp,
        hd.ExpNext, hd.Intimacy, hd.Hunger, hd.Hp, hd.MaxHp, hd.Sp, hd.MaxSp, (HomunculusState)(int)hd.Vaporize, hd.Hp > 0,
        hd.RenameFlag, hd.Map is { } m ? new MapPosition(m.Name, hd.X, hd.Y) : null);

    // ---- Homunculus ----

    ApiResult<HomunculusInfo> IHomunculusApi.Get(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Homunculus.Get")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMapSync(p, () => p.Homun is { } hd ? ApiResult<HomunculusInfo>.Success(Info(hd)) : ResultCode.NotFound);
    }

    ApiResult<HomunculusInfo> IHomunculusApi.Create(CallContext ctx, int classId)
    {
        if (Denied(ctx, "Homunculus.Create")) return ResultCode.NotPermitted;
        if (classId < HomunculusDb.ClassBase || classId > HomunculusDb.ClassMax) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Homunculi.Search(classId) is null) return ResultCode.NotFound;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not null) return ResultCode.Unavailable; // "You already have a homunculus"
            var hd = HomunculusPort.Create(p.Map, p, classId, _world.Data, _world.NewUnitId());
            return hd is null ? ResultCode.NotFound : ApiResult<HomunculusInfo>.Success(Info(hd));
        });
    }

    ApiResult<HomunculusInfo> IHomunculusApi.Call(CallContext ctx)
    {
        if (Denied(ctx, "Homunculus.Call")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Map is not { } map) return ResultCode.Unavailable;
            if (!HomunculusPort.Call(map, p, _world.Data, _world.NewUnitId, map.Random) || p.Homun is not { } hd) return ResultCode.Unavailable;
            return ApiResult<HomunculusInfo>.Success(Info(hd));
        });
    }

    ApiResult IHomunculusApi.Vaporize(CallContext ctx)
    {
        if (Denied(ctx, "Homunculus.Vaporize")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not { IsActive: true }) return ResultCode.NotFound;
            return HomunculusPort.Vaporize(p.Map, p, HomState.Rest, _world.Data) ? ApiResult.Success : ResultCode.Unavailable;
        });
    }

    ApiResult IHomunculusApi.Resurrect(CallContext ctx, int hpPercent)
    {
        if (Denied(ctx, "Homunculus.Resurrect")) return ResultCode.NotPermitted;
        if (hpPercent is < 1 or > 100) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is null) return ResultCode.NotFound;
            if (p.Map is not { } map) return ResultCode.Unavailable;
            return HomunculusPort.Ressurect(map, p, hpPercent, p.X, p.Y, _world.Data) ? ApiResult.Success : ResultCode.Unavailable;
        });
    }

    ApiResult<int> IHomunculusApi.LevelUp(CallContext ctx, int levels)
    {
        if (Denied(ctx, "Homunculus.LevelUp")) return ResultCode.NotPermitted;
        if (levels < 1) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not { IsActive: true } hd) return ResultCode.NotFound;
            var map = p.Map;
            var rnd = map?.Random ?? _random;
            var gained = 0;
            for (var i = 1; i <= levels && hd.ExpNext != 0; i++)
            {
                hd.Exp += hd.ExpNext;
                if (!HomunculusPort.LevelUp(map, hd, _world.Data, rnd)) break;
                gained++;
            }
            HomunculusPort.Calc(hd, _world.Data.Battle, first: false);
            HomunculusPort.PercentHeal(hd, 100, 100);
            if (map is not null && hd.Map == map)
                map.SendArea(hd.X, hd.Y, new Protocol.ZcNotifyEffect2 { Aid = (uint)hd.Id, EffectId = HomunculusPort.EfHoUp });
            return ApiResult<int>.Success(gained);
        });
    }

    ApiResult IHomunculusApi.Evolve(CallContext ctx, bool checkIntimacy)
    {
        if (Denied(ctx, "Homunculus.Evolve")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not { IsActive: true } hd) return ResultCode.NotFound;
            var map = p.Map;
            if (checkIntimacy && hd.Intimacy < _world.Data.Battle.Get("homunculus_evo_intimacy_need", 91100))
            {
                if (map is not null && hd.Map == map) map.SendArea(hd.X, hd.Y, new Protocol.ZcEmotion { Gid = hd.Id, Type = HomunculusPort.EtSweat });
                return ResultCode.Unavailable;
            }
            if (!HomunculusPort.Evolution(map, hd, _world.Data, map?.Random ?? _random)) return ResultCode.Unavailable;
            HomunculusPort.SendSkillList(hd);
            return ApiResult.Success;
        });
    }

    ApiResult IHomunculusApi.GainExp(CallContext ctx, long exp)
    {
        if (Denied(ctx, "Homunculus.GainExp")) return ResultCode.NotPermitted;
        if (exp < 0) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not { } hd) return ResultCode.NotFound;
            HomunculusPort.GainExp(p.Map, hd, exp, _world.Data, p.Map?.Random ?? _random);
            return ApiResult.Success;
        });
    }

    ApiResult IHomunculusApi.SetIntimacy(CallContext ctx, int value)
    {
        if (Denied(ctx, "Homunculus.SetIntimacy")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not { IsActive: true } hd) return ResultCode.NotFound;
            hd.Intimacy = Math.Clamp(value, 0, 1000) * 100;
            HomunculusPort.SendData(hd, HomunculusPort.StateIntimate);
            return ApiResult.Success;
        });
    }

    // Ported from rathena src/map/script.cpp:16028-16050 (BUILDIN_FUNC(addhomintimacy)) (commit 1c33058), GPL-3.0
    ApiResult IHomunculusApi.AddIntimacy(CallContext ctx, int delta)
    {
        if (Denied(ctx, "Homunculus.AddIntimacy")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not { } hd) return ResultCode.NotFound;
            if (delta == 0) return ApiResult.Success;
            if (delta > 0) HomunculusPort.IncreaseIntimacy(hd, delta, _world.Data.Battle);
            else HomunculusPort.DecreaseIntimacy(hd, -delta);
            HomunculusPort.SendData(hd, HomunculusPort.StateIntimate);
            return ApiResult.Success;
        });
    }

    ApiResult IHomunculusApi.SetHunger(CallContext ctx, int value)
    {
        if (Denied(ctx, "Homunculus.SetHunger")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Homun is not { IsActive: true } hd) return ResultCode.NotFound;
            hd.Hunger = Math.Clamp(value, 0, 100);
            HomunculusPort.SendData(hd, HomunculusPort.StateHungry);
            return ApiResult.Success;
        });
    }
}
