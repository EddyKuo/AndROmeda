// The Castle service of the Game API (ICastleApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Castle.cs:
// Game API: the Castle group (PRD §5.4 Social, M4). Castle state lives in GuildService (Social/GuildService.Castles.cs).
// Ported from rathena src/map/script.cpp:13899-13992 BUILDIN_FUNC(agitstart..agitcheck3), 13994-14018 flagemblem,
// 14020-14090 getcastlename / getcastledata / setcastledata (commit 1c33058), GPL-3.0.
//
// From GameApiImpl.Woe.cs:
// Game API for the siege scripts: guardians, maprespawnguildid, getguildalliance, mapwarp and jobcanentermap.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:13840-13893 buildin_maprespawnguildid_sub_pc / _sub_mob / BUILDIN_FUNC(maprespawnguildid),
//    14311-14360 BUILDIN_FUNC(mapwarp), 14597-14631 BUILDIN_FUNC(guardian), 14681-14715 BUILDIN_FUNC(guardianinfo),
//    25007-25036 BUILDIN_FUNC(jobcanentermap), 25048-25090 BUILDIN_FUNC(getguildalliance)
//  - src/map/pc.cpp:15455-15484 pc_job_can_entermap; src/map/map.cpp:4872-4890 (MF_RESTRICTED zone bits)
// Clones are killed only with guild_maprespawn_clones (script.cpp:13861).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class CastleApiService : ApiServiceBase, ICastleApi
{
    internal CastleApiService(GameApiFacade api) : base(api) { }

    ApiResult<CastleSummary> ICastleApi.Get(CallContext ctx, string map)
    {
        if (Denied(ctx, "Castle.Get")) return ResultCode.NotPermitted;
        if (_world.Data.Castles.ByMap(map) is not { } info || _world.Guilds.FindCastle(info.Id) is not { } gc) return ResultCode.NotFound;
        return _world.Guilds.Read(() => ApiResult<CastleSummary>.Success(new CastleSummary(info.Id, info.Map, info.Name, info.Event,
            (int)info.Type, gc.GuildId, gc.Economy, gc.Defense, gc.VisibleC != 0)));
    }

    ApiResult<string> ICastleApi.Name(CallContext ctx, string map)
    {
        if (Denied(ctx, "Castle.Name")) return ResultCode.NotPermitted;
        return ApiResult<string>.Success(_world.Guilds.CastleName(map));
    }

    ApiResult<int> ICastleApi.GetData(CallContext ctx, string map, int index)
    {
        if (Denied(ctx, "Castle.GetData")) return ResultCode.NotPermitted;
        return _world.Guilds.GetCastleData(map, index) switch
        {
            null => ResultCode.NotFound,
            { Ok: false } => ResultCode.InvalidArgument,
            { Value: var v } => ApiResult<int>.Success(v),
        };
    }

    ApiResult ICastleApi.SetData(CallContext ctx, string map, int index, int value)
    {
        if (Denied(ctx, "Castle.SetData")) return ResultCode.NotPermitted;
        return _world.Guilds.SetCastleData(map, index, value) switch
        {
            null => ResultCode.NotFound,
            false => ResultCode.InvalidArgument,
            true => ApiResult.Success,
        };
    }

    private static WoeType? Edition(int edition) => edition is >= 1 and <= 3 ? (WoeType)edition : null;

    ApiResult<bool> ICastleApi.AgitStart(CallContext ctx, int edition)
    {
        if (Denied(ctx, "Castle.AgitStart")) return ResultCode.NotPermitted;
        if (Edition(edition) is not { } e) return ResultCode.InvalidArgument;
        return ApiResult<bool>.Success(_world.Guilds.AgitStart(e));
    }

    ApiResult<bool> ICastleApi.AgitEnd(CallContext ctx, int edition)
    {
        if (Denied(ctx, "Castle.AgitEnd")) return ResultCode.NotPermitted;
        if (Edition(edition) is not { } e) return ResultCode.InvalidArgument;
        return ApiResult<bool>.Success(_world.Guilds.AgitEnd(e));
    }

    ApiResult<bool> ICastleApi.AgitActive(CallContext ctx, int edition)
    {
        if (Denied(ctx, "Castle.AgitActive")) return ResultCode.NotPermitted;
        if (Edition(edition) is not { } e) return ResultCode.InvalidArgument;
        return ApiResult<bool>.Success(_world.Guilds.AgitActive(e));
    }

    ApiResult ICastleApi.FlagEmblem(CallContext ctx, int npcId, int guildId)
    {
        if (Denied(ctx, "Castle.FlagEmblem")) return ResultCode.NotPermitted;
        if (_world.Npcs.Get(npcId) is not { } nd) return ResultCode.NotFound;
        if (nd.Subtype != Units.NpcSubtype.Script) return ResultCode.InvalidArgument; // "unexpected subtype"
        _world.Guilds.FlagEmblem(nd, guildId);
        return ApiResult.Success;
    }

    ApiResult<int> ICastleApi.SpawnGuardian(CallContext ctx, string map, int x, int y, string name, int mobId, string eventLabel, int? index)
    {
        if (Denied(ctx, "Castle.SpawnGuardian")) return ResultCode.NotPermitted;
        if (_world.Map(map) is not { } m) return ResultCode.NotFound; // "mob_spawn_guardian: Map [%s] not found."
        return ApiResult<int>.Success(RunOn(m, () =>
            _world.Guilds.SpawnGuardian(m, x, y, name, mobId, eventLabel, index ?? 0, index is not null)));
    }

    ApiResult<int> ICastleApi.GuardianInfo(CallContext ctx, string map, int index, int type)
    {
        if (Denied(ctx, "Castle.GuardianInfo")) return ResultCode.NotPermitted;
        if (_world.Map(map) is not { } m) return ApiResult<int>.Success(-1); // castle_db.mapname2gc finds nothing
        return ApiResult<int>.Success(RunOn(m, () => _world.Guilds.GuardianInfo(m, index, type)));
    }

    ApiResult ICastleApi.RespawnGuild(CallContext ctx, string map, int guildId, int flag)
    {
        if (Denied(ctx, "Castle.RespawnGuild")) return ResultCode.NotPermitted;
        if (_world.Map(map) is not { } m) return ResultCode.NotFound;
        RunOn(m, () =>
        {
            // Catch ALL players (in case some are 'between maps' on execution time)
            foreach (var sd in m.Players.ToList())
            {
                var gid = sd.Character.GuildId ?? 0;
                if ((gid == guildId && (flag & 1) != 0) // warp out owners
                    || (gid != guildId && (flag & 2) != 0) // warp out outsiders
                    || (gid == 0 && (flag & 2) != 0)) // warp out players not in guild
                {
                    var c = sd.Character;
                    _ = _world.WarpAsync(sd, c.SaveMap, c.SaveX, c.SaveY, m.Random); // pc_setpos CLR_TELEPORT
                }
            }
            if ((flag & 4) != 0) // remove script mobs
                foreach (var md in m.Units.OfType<Mob>().Where(md => !md.IsDead && md.Hp > 0).ToList())
                    if (md.Guardian is null && md.Data.Id != Social.GuardianData.EmperiumId
                        && (!md.Data.IsClone || _world.Data.Battle.Get("guild_maprespawn_clones", 0) != 0))
                        Combat.StatusDamage(m, null, md, md.Hp, 0, 3); // status_kill
            return 0;
        });
        return ApiResult.Success;
    }
}
