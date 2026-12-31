// The Unit service of the Game API (IUnitApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Units.cs:
// Game API: the Unit group (Units.cs), what the unit script commands of rathena script.cpp need (getexp, setpcblock,
// progressbar, unittalk, unitkill, getunitdata / setunitdata, playBGM, getgmlevel, logmes, rentalcountitem, pushpc,
// setcell, npcskill, navigateto, makeitem). The rules are in Units/ScriptUnits.cs; this file checks the caller, finds
// the unit (map_id2bl) and runs the rule on the unit's map queue (P3).
//
// From GameApiImpl.Async.cs:
// Game API reads that run on another map's queue without blocking the caller (PRD §5.12). The job runs on the
// map's actor (MapActor.Request); the caller gets a ValueTask and continues on its own queue when the answer comes
// (scripts: NpcCommand.Wait). Same answers as the blocking members; those stay for callers outside any actor.
// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: buildin_mobcount_sub / BUILDIN_FUNC(mobcount)
// 14369-14405, buildin_getareausers_sub / BUILDIN_FUNC(getareausers) 12160-12188, BUILDIN_FUNC(getunitdata)
// 19065-19397 (through ScriptUnits.MobData / NpcData).
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using NpcUnit = RoServer.Core.Units.Npc;

namespace RoServer.Core.Api;

internal sealed partial class UnitApiService : ApiServiceBase, IUnitApi
{
    internal UnitApiService(GameApiFacade api) : base(api) { }

    /// <summary>
    /// map_id2bl: a player (account id), an NPC, or a monster / companion on a loaded map (the map whose queue this
    /// is first). Null when nothing has the id.
    /// </summary>
    private (Units.Unit Unit, MapInstance Map)? FindUnit(int id)
    {
        if (_world.OnlineByAccount(id) is { Map: { } pm } p) return (p, pm);
        if (_world.Npcs.Get(id) is { Map: { } nm } nd) return (nd, nm);
        return _world.UnitAt(id); // no wait on another map's actor (review I1)
    }

    private ApiResult OnSubjectMap(CallContext ctx, string op, Func<Units.Player, MapInstance, ApiResult> job)
    {
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => p.Map is { } map ? job(p, map) : ResultCode.Unavailable);
    }

    ApiResult IUnitApi.GainExp(CallContext ctx, long baseExp, long jobExp)
    {
        if (baseExp < 0 || jobExp < 0 || (baseExp == 0 && jobExp == 0)) return Denied(ctx, "Unit.GainExp") ? ResultCode.NotPermitted : ResultCode.InvalidArgument;
        return OnSubjectMap(ctx, "Unit.GainExp", (p, map) =>
        {
            ScriptUnits.GainExp(map, p, _world.Data, baseExp, jobExp);
            return ApiResult.Success;
        });
    }

    ApiResult IUnitApi.SetPcBlock(CallContext ctx, int flags, bool on)
    {
        if (Denied(ctx, "Unit.SetPcBlock")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        ScriptUnits.SetBlock(p, flags, on);
        return ApiResult.Success;
    }

    ApiResult<int> IUnitApi.GetPcBlock(CallContext ctx)
    {
        if (Denied(ctx, "Unit.GetPcBlock")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(ScriptUnits.BlockOf(p));
    }

    async ValueTask<ApiResult<bool>> IUnitApi.ProgressBar(CallContext ctx, int color, int seconds)
    {
        if (Denied(ctx, "Unit.ProgressBar")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var npcId = ctx.Caller.NpcId;
        var wait = await OnMap(p, () => ScriptUnits.StartProgress(p, npcId, color, seconds, _world.Clock.NowMs));
        return ApiResult<bool>.Success(await wait.ConfigureAwait(false));
    }

    ApiResult IUnitApi.NpcProgressBar(CallContext ctx, int npcId, int color, int seconds)
    {
        if (Denied(ctx, "Unit.NpcProgressBar")) return ResultCode.NotPermitted;
        if (seconds < 0) return ResultCode.InvalidArgument;
        var id = npcId != 0 ? npcId : ctx.Caller.NpcId;
        if (_world.Npcs.Get(id) is not { } nd) return ResultCode.NotFound;
        var sd = Subject(ctx);
        if (nd.Map is not { } map)
        {
            ScriptUnits.EndNpcProgress(nd, null);
            return ApiResult.Success;
        }
        return Apply(map, () => { ScriptUnits.StartNpcProgress(map, nd, sd, color, seconds); return ApiResult.Success; });
    }

    ApiResult IUnitApi.NpcProgressBarEnd(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "Unit.NpcProgressBarEnd")) return ResultCode.NotPermitted;
        var id = npcId != 0 ? npcId : ctx.Caller.NpcId;
        if (_world.Npcs.Get(id) is not { } nd) return ResultCode.NotFound;
        ScriptUnits.EndNpcProgress(nd, Subject(ctx));
        return ApiResult.Success;
    }

    ApiResult IUnitApi.Talk(CallContext ctx, int unitId, TextBytes message, bool selfOnly)
    {
        if (Denied(ctx, "Unit.Talk")) return ResultCode.NotPermitted;
        if (FindUnit(unitId) is not var (u, map)) return ResultCode.NotFound;
        if (selfOnly && u is not Units.Player) return ResultCode.InvalidArgument; // bc_self can't be used for non-players objects
        return Apply(map, () => { if (u.Map == map) ScriptUnits.Talk(map, u, message.Bytes, selfOnly); return ApiResult.Success; });
    }

    ApiResult IUnitApi.Kill(CallContext ctx, int unitId)
    {
        if (Denied(ctx, "Unit.Kill")) return ResultCode.NotPermitted;
        if (FindUnit(unitId) is not var (u, map)) return ResultCode.NotFound;
        return Apply(map, () => { if (u.Map == map) ScriptUnits.Kill(map, u); return ApiResult.Success; });
    }

    /// <summary>
    /// An NPC no map actor owns: a floating one ("-") or one of a map not loaded yet (ro_server loads maps on first
    /// use), and not in the world's unit index. Npc.Map alone is not enough: it is set by the map's queue, so an NPC
    /// just added to a loaded map still reads null for a moment (UnitApiTests.ConsumeOptionsTitleAndUnitWarp).
    /// </summary>
    private Units.Npc? Unplaced(int unitId)
    {
        if (_world.Npcs.Get(unitId) is not { Map: null } nd || _world.UnitAt(unitId) is not null) return null;
        var mapName = nd.Spawn.Map;
        return mapName == "-" || !_world.LoadedMaps.Any(m => string.Equals(m.Name, mapName, StringComparison.OrdinalIgnoreCase)) ? nd : null;
    }

    ApiResult<UnitData> IUnitApi.GetData(CallContext ctx, int unitId)
    {
        if (Denied(ctx, "Unit.GetData")) return ResultCode.NotPermitted;
        if (Unplaced(unitId) is { } loose) // map not loaded yet: nobody else touches it (see SetData)
            return ApiResult<UnitData>.Success(new UnitData(UnitKind.Npc, [.. ScriptUnits.NpcData(loose, _world.Data).Select(f => new UnitField(f.Index, f.Value))]));
        if (FindUnit(unitId) is not var (u, map)) return ResultCode.NotFound;
        // From another actor this reads only scalar fields, the immutable db entries and the NPC's concurrent look
        // table (no recalculation, no map collections); a stale value is acceptable at that point (review I1).
        return ReadOn(map, () => u switch
        {
            Mob md => ApiResult<UnitData>.Success(new UnitData(UnitKind.Monster, [.. ScriptUnits.MobData(md).Select(f => new UnitField(f.Index, f.Value))])),
            Units.Npc nd => ApiResult<UnitData>.Success(new UnitData(UnitKind.Npc, [.. ScriptUnits.NpcData(nd, _world.Data).Select(f => new UnitField(f.Index, f.Value))])),
            _ => (ApiResult<UnitData>)ResultCode.Unavailable, // Unknown object type
        });
    }

    ApiResult IUnitApi.SetData(CallContext ctx, int unitId, int type, int value, string? mapName)
    {
        if (Denied(ctx, "Unit.SetData")) return ResultCode.NotPermitted;
        // An NPC of a map not loaded yet (ro_server loads maps on first use) or a floating one: rathena finds it
        // with map_id2bl and sets the field; its clif updates reach nobody (G6 boot log: OnInit setunitdata on own NPC).
        if (Unplaced(unitId) is { } loose)
            return mapName is not null ? ResultCode.Unavailable
                : ScriptUnits.SetNpc(null, loose, _world.Data, type, value) ? ApiResult.Success : ResultCode.Unavailable;
        // The spawns still posted are read before the maps: an id leaves them only after its unit is on the map, so one of
        // the two has it. The other way round a spawn that ended between the two looks was found in neither (R9-3).
        _pendingSpawns.TryGetValue(unitId, out var pm);
        if (FindUnit(unitId) is not var (u, map))
        {
            // A bg_monster whose spawn is still posted: the change goes behind it on the same actor
            if (mapName is not null || pm is null) return ResultCode.NotFound;
            pm.Actor.Post(() => { if (pm.Find(unitId) is Mob pmd) ScriptUnits.SetMob(pm, pmd, type, value); });
            return ApiResult.Success;
        }
        if (mapName is not null) return ResultCode.Unavailable; // *_MAPID (unit_warp) is not supported
        return Apply(map, () => u switch
        {
            Mob md => ScriptUnits.SetMob(map, md, type, value) ? ApiResult.Success : ResultCode.Unavailable,
            Units.Npc nd => ScriptUnits.SetNpc(map, nd, _world.Data, type, value) ? ApiResult.Success : ResultCode.Unavailable,
            _ => (ApiResult)ResultCode.Unavailable,
        });
    }

    ApiResult IUnitApi.PlayBgm(CallContext ctx, string bgm)
    {
        if (Denied(ctx, "Unit.PlayBgm")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        p.Send(ScriptUnits.BgmPacket(System.Text.Encoding.Latin1.GetBytes(bgm)));
        return ApiResult.Success;
    }

    ApiResult IUnitApi.PlayBgmAll(CallContext ctx, string bgm, string? mapName, int x0, int y0, int x1, int y1)
    {
        if (Denied(ctx, "Unit.PlayBgmAll")) return ResultCode.NotPermitted;
        var packet = ScriptUnits.BgmPacket(System.Text.Encoding.Latin1.GetBytes(bgm));
        if (mapName is null)
        {
            foreach (var p in _world.Online) p.Send(packet); // map_foreachpc
            return ApiResult.Success;
        }
        if (_world.Map(mapName) is not { } map) return ApiResult.Success; // map_mapname2mapid fails: nobody hears it
        return Apply(map, () =>
        {
            foreach (var p in map.Players)
                if (p.OnMap && (x1 < 0 || (p.X >= Math.Min(x0, x1) && p.X <= Math.Max(x0, x1) && p.Y >= Math.Min(y0, y1) && p.Y <= Math.Max(y0, y1))))
                    p.Send(packet);
            return ApiResult.Success;
        });
    }

    ApiResult<int> IUnitApi.GroupLevel(CallContext ctx)
    {
        if (Denied(ctx, "Unit.GroupLevel")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(_world.Data.Groups.Level(p.GroupId)); // pc_get_group_level
    }

    ApiResult IUnitApi.LogNpc(CallContext ctx, TextBytes message)
    {
        if (Denied(ctx, "Unit.LogNpc")) return ResultCode.NotPermitted;
        var text = System.Text.Encoding.Latin1.GetString(message.Bytes.Length > 255 ? message.Bytes[..255] : message.Bytes);
        if (Subject(ctx) is { } p) // log_npc(sd): char_name, map
        {
            ScriptUnits.NpcLog($"{p.Character.Name} {p.Map?.Name ?? p.Character.LastMap}: {text}");
            return ApiResult.Success;
        }
        if (_world.Npcs.Get(ctx.Caller.NpcId) is not { } nd) return ResultCode.NoSubject; // Invalid usage without player or npc
        ScriptUnits.NpcLog($"{nd.DisplayName} {nd.MapName}: {text}"); // log_npc(nd)
        return ApiResult.Success;
    }

    ApiResult<int> IUnitApi.CountRental(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "Unit.CountRental")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Items.Get(itemId) is null) return ResultCode.NotFound;
        return ApiResult<int>.Success(OnMapSync(p, () => ScriptUnits.CountRental(p, itemId)));
    }

    ApiResult IUnitApi.Push(CallContext ctx, int dir, int cells) =>
        OnSubjectMap(ctx, "Unit.Push", (p, map) => { ScriptUnits.Push(map, p, dir, cells); return ApiResult.Success; });

    ApiResult IUnitApi.SetCell(CallContext ctx, string mapName, int x1, int y1, int x2, int y2, int cell, bool flag)
    {
        if (Denied(ctx, "Unit.SetCell")) return ResultCode.NotPermitted;
        if (cell is < 0 or > Data.MapCells.CellNoBuyingStore) return ResultCode.InvalidArgument; // map_setcell: invalid cell type
        if (_world.Map(mapName) is not { } map) return ResultCode.NotFound;
        return Apply(map, () => { ScriptUnits.SetCell(map.Cells, x1, y1, x2, y2, cell, flag); return ApiResult.Success; });
    }

    ApiResult IUnitApi.NpcSkill(CallContext ctx, string skill, int level, int statPoint, int npcLevel)
    {
        if (Denied(ctx, "Unit.NpcSkill")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var id = int.TryParse(skill, out var n) ? n : _world.Data.Skills.IdOf(skill);
        if (_world.Data.Skills.Get(id) is null) return ResultCode.NotFound;
        if (statPoint < 0 || statPoint > _world.Data.Battle.Get("max_third_parameter", 130)) return ResultCode.InvalidArgument; // stat point exceeded maximum
        if (npcLevel < 0 || npcLevel > 275) return ResultCode.InvalidArgument; // MAX_LEVEL
        if (_world.Npcs.Get(ctx.Caller.NpcId) is not { } nd) return ResultCode.NotFound; // map_id2bl(sd->npc_id)
        return OnMapSync(p, () =>
        {
            if (p.Map is not { } map || nd.Map != map) return ResultCode.Unavailable;
            return ScriptUnits.NpcSkill(map, nd, p, _world.Data, id, level, statPoint, npcLevel) ? ApiResult.Success : ResultCode.NotFound;
        });
    }

    ApiResult IUnitApi.NavigateTo(CallContext ctx, string mapName, int x, int y, int flag, bool hideWindow, int mobId)
    {
        if (Denied(ctx, "Unit.NavigateTo")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        ScriptUnits.NavigateTo(p, System.Text.Encoding.Latin1.GetBytes(mapName), x, y, flag, hideWindow, mobId);
        return ApiResult.Success;
    }

    ApiResult IUnitApi.MakeItem(CallContext ctx, FloorItemSpec spec)
    {
        if (Denied(ctx, "Unit.MakeItem")) return ResultCode.NotPermitted;
        if (_world.Data.Items.Get(spec.ItemId) is not { } d) return ResultCode.NotFound;
        MapInstance? map;
        if (spec.Map == "this")
        {
            if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
            map = p.Map;
        }
        else map = _world.Map(spec.Map);
        if (map is null) return ResultCode.NotFound;
        var item = ScriptUnits.MakeItem(d, spec.AppraiseByType, spec.Details);
        return Apply(map, () => { ScriptUnits.DropItem(map, _world.Data, item, spec.Amount, spec.X, spec.Y, spec.CanShowEffect); return ApiResult.Success; });
    }

    ValueTask<ApiResult<UnitData>> IUnitApi.GetDataAsync(CallContext ctx, int unitId)
    {
        if (Denied(ctx, "Unit.GetData")) return new(ResultCode.NotPermitted);
        if (Unplaced(unitId) is { } loose) // map not loaded yet: nobody else touches it (see SetData)
            return new(ApiResult<UnitData>.Success(new UnitData(UnitKind.Npc, [.. ScriptUnits.NpcData(loose, _world.Data).Select(f => new UnitField(f.Index, f.Value))])));
        if (FindUnit(unitId) is not var (u, map)) return new(ResultCode.NotFound);
        // on the unit's own queue: the full fields, recalculated, never a stale copy
        return OnMapAsync(map, () => u switch
        {
            Mob md => ApiResult<UnitData>.Success(new UnitData(UnitKind.Monster, [.. ScriptUnits.MobData(md).Select(f => new UnitField(f.Index, f.Value))])),
            NpcUnit nd => ApiResult<UnitData>.Success(new UnitData(UnitKind.Npc, [.. ScriptUnits.NpcData(nd, _world.Data).Select(f => new UnitField(f.Index, f.Value))])),
            _ => (ApiResult<UnitData>)ResultCode.Unavailable, // Unknown object type
        });
    }
}
