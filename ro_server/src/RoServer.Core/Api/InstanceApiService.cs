// The Instance service of the Game API (IInstanceApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Instance.cs:
// The Instance group of the Game API (PRD §5.4, M5). The work is done by Instances/InstanceManager.cs; this file
// checks permissions and arguments, picks the subject and copies the map flags of instance maps.
// Ported from rathena src/map/script.cpp:21702-22382 (the BUILDIN_FUNC(instance_*) checks that are not about the
// script stack) and src/map/map.cpp:2882-2883 (map_data_copy, here: the script map flag table) (commit 1c33058), GPL-3.0.
using RoServer.Core.Instances;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class InstanceApiService : ApiServiceBase, IInstanceApi
{
    internal InstanceApiService(GameApiFacade api) : base(api) { }

    /// <summary>MAX_PARTY (mmo.hpp) and MAX_LEVEL (Renewal, mmo.hpp).</summary>
    private const int MaxParty = 12, MaxLevel = 275;

    private InstanceManager Instances => _world.Instances;

    /// <summary>Called by the constructor: instance maps copy and drop the map flags of the flag table.</summary>
    internal void InitInstances()
    {
        var mgr = _world.Instances;
        mgr.MapFlagsCopied += (src, dst) =>
        {
            var s = GameWorld.MapName(src).ToLowerInvariant();
            var d = GameWorld.MapName(dst).ToLowerInvariant();
            foreach (var (key, value) in _mapFlags.ToArray())
                if (key.Map == s) _mapFlags[(d, key.Flag)] = value;
        };
        mgr.MapRemoved += name =>
        {
            var d = GameWorld.MapName(name).ToLowerInvariant();
            foreach (var key in _mapFlags.Keys.ToArray())
                if (key.Map == d) _mapFlags.TryRemove(key, out _);
        };
    }

    ApiResult<int> IInstanceApi.Create(CallContext ctx, string name, InstanceMode mode, int ownerId)
    {
        if (Denied(ctx, "Instance.Create")) return ResultCode.NotPermitted;
        if (mode < InstanceMode.None || mode > InstanceMode.Clan) return new ApiResult<int>(ResultCode.InvalidArgument, -1);
        // owner 0: the subject's character / party / guild / clan id (buildin_instance_create without an owner argument)
        if (ownerId == 0 && mode != InstanceMode.None && Subject(ctx) is { } p) ownerId = Instances.Owners.OwnerOf(p, mode);
        var id = Instances.Create(ownerId, name, mode);
        return id switch
        {
            > 0 => ApiResult<int>.Success(id),
            -1 => new ApiResult<int>(ResultCode.InvalidArgument, -1),
            -2 => new ApiResult<int>(ResultCode.NotFound, -2),
            _ => new ApiResult<int>(ResultCode.Unavailable, id),
        };
    }

    ApiResult IInstanceApi.Destroy(CallContext ctx, int instanceId)
    {
        if (Denied(ctx, "Instance.Destroy")) return ResultCode.NotPermitted;
        return Instances.Destroy(instanceId) ? ApiResult.Success : ResultCode.NotFound;
    }

    ApiResult<InstanceEnterResult> IInstanceApi.Enter(CallContext ctx, string name, int x, int y, int instanceId)
    {
        if (Denied(ctx, "Instance.Enter")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var r = Instances.Enter(p, instanceId, name, x, y);
        // As Warp: rathena instance_enter (instance.cpp, pc_setpos) leaves the script of the player who warps himself
        // running, so the script's own close still sends ZC_CLOSE_DIALOG after ZC_NPCACK_MAPMOVE (Orc's Memory
        // "L_Enter: ... close;", recorded on rAthena 2026-12-14). Other callers cancel the dialog.
        if (r == InstanceEnterResult.Ok
            && !(ctx.Caller.Kind == CallerKind.NpcScript && Dialogs.Current(p.CharId) is { Step: DialogStep.Running } own && own.NpcId == ctx.Caller.NpcId))
            Dialogs.Cancel(p.CharId, CancelReason.Warped, clear: false);
        return ApiResult<InstanceEnterResult>.Success(r);
    }

    ApiResult<int> IInstanceApi.OfNpc(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "Instance.OfNpc")) return ResultCode.NotPermitted;
        if (npcId == 0) npcId = ctx.Caller.NpcId;
        return ApiResult<int>.Success(Instances.OfNpc(npcId));
    }

    ApiResult<int> IInstanceApi.OfSubject(CallContext ctx, InstanceMode mode)
    {
        if (Denied(ctx, "Instance.OfSubject")) return ResultCode.NotPermitted;
        if (mode is <= InstanceMode.None or > InstanceMode.Clan) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ApiResult<int>.Success(0);
        return ApiResult<int>.Success(Instances.OfPlayer(p, mode));
    }

    ApiResult<string> IInstanceApi.MapName(CallContext ctx, string map, int instanceId)
    {
        if (Denied(ctx, "Instance.MapName")) return ResultCode.NotPermitted;
        if (instanceId <= 0) return ResultCode.NotFound;
        return Instances.MapOf(map, instanceId) is { } name ? ApiResult<string>.Success(name) : ResultCode.NotFound;
    }

    ApiResult<string> IInstanceApi.NpcName(CallContext ctx, string npcName, int instanceId)
    {
        if (Denied(ctx, "Instance.NpcName")) return ResultCode.NotPermitted;
        return Instances.NpcName(npcName, instanceId) is { } name ? ApiResult<string>.Success(name) : ResultCode.NotFound;
    }

    ApiResult<int> IInstanceApi.WarpAll(CallContext ctx, string map, int x, int y, int instanceId, bool skipDead)
    {
        if (Denied(ctx, "Instance.WarpAll")) return ResultCode.NotPermitted;
        if (instanceId <= 0 && Subject(ctx) is { } p) instanceId = Instances.OfPlayer(p, InstanceMode.Party);
        return Instances.WarpAll(instanceId, map, x, y, skipDead) is { } n ? ApiResult<int>.Success(n) : ResultCode.NotFound;
    }

    /// <summary>The level and amount rule of instance_check_party / _guild / _clan over the online members.</summary>
    private static bool CheckMembers(IReadOnlyList<Units.Player> members, int amount, int min, int max)
    {
        var count = 0;
        foreach (var sd in members)
        {
            var lv = sd.Character.BaseLevel;
            if (lv < min || lv > max) return false;
            count++;
        }
        return count >= amount;
    }

    ApiResult<bool> IInstanceApi.CheckParty(CallContext ctx, int partyId, int amount, int minLevel, int maxLevel)
    {
        if (Denied(ctx, "Instance.CheckParty")) return ResultCode.NotPermitted;
        if (amount < 1 || amount > MaxParty || minLevel < 1 || minLevel > MaxLevel || maxLevel < 1 || maxLevel > MaxLevel)
            return ResultCode.InvalidArgument;
        if (!Instances.Owners.Exists(InstanceMode.Party, partyId)) return ApiResult<bool>.Success(false);
        return ApiResult<bool>.Success(CheckMembers(Instances.Owners.Members(InstanceMode.Party, partyId), amount, minLevel, maxLevel));
    }

    ApiResult<bool> IInstanceApi.CheckGuild(CallContext ctx, int guildId, int amount, int minLevel, int maxLevel)
    {
        if (Denied(ctx, "Instance.CheckGuild")) return ResultCode.NotPermitted;
        if (minLevel < 1 || minLevel > MaxLevel || maxLevel < 1 || maxLevel > MaxLevel) return ResultCode.InvalidArgument;
        if (!Instances.Owners.Exists(InstanceMode.Guild, guildId)) return ResultCode.NotFound;
        return ApiResult<bool>.Success(CheckMembers(Instances.Owners.Members(InstanceMode.Guild, guildId), amount, minLevel, maxLevel));
    }

    ApiResult<bool> IInstanceApi.CheckClan(CallContext ctx, int clanId, int amount, int minLevel, int maxLevel)
    {
        if (Denied(ctx, "Instance.CheckClan")) return ResultCode.NotPermitted;
        if (minLevel < 1 || minLevel > MaxLevel || maxLevel < 1 || maxLevel > MaxLevel) return ResultCode.InvalidArgument;
        if (!Instances.Owners.Exists(InstanceMode.Clan, clanId)) return ResultCode.NotFound;
        return ApiResult<bool>.Success(CheckMembers(Instances.Owners.Members(InstanceMode.Clan, clanId), amount, minLevel, maxLevel));
    }

    ApiResult<InstanceDbInfo> IInstanceApi.Info(CallContext ctx, string name)
    {
        if (Denied(ctx, "Instance.Info")) return ResultCode.NotPermitted;
        if (Instances.Db.ByName(name) is not { } db) return ResultCode.NotFound;
        return ApiResult<InstanceDbInfo>.Success(new InstanceDbInfo(db.Id, db.Name, db.Limit, db.Timeout, db.Destroyable,
            db.EnterMap, db.EnterX, db.EnterY, [.. db.MapList]));
    }

    internal static InstanceLiveInfo LiveSnapshot(InstanceRun r) => new(r.InstanceId, r.Db.Name, r.Db.Id, r.Mode, r.OwnerId, r.Busy,
        r.KeepLimit, r.IdleLimit, [.. r.Maps.Select(m => new InstanceMapName(m.Map.Name, m.Source))], r.Users.Count);

    ApiResult<InstanceLiveInfo> IInstanceApi.LiveInfo(CallContext ctx, int instanceId)
    {
        if (Denied(ctx, "Instance.LiveInfo")) return ResultCode.NotPermitted;
        if (instanceId <= 0 || Instances.Get(instanceId) is not { Destroyed: false } run) return ResultCode.NotFound;
        return ApiResult<InstanceLiveInfo>.Success(LiveSnapshot(run));
    }

    ApiResult<IReadOnlyList<int>> IInstanceApi.List(CallContext ctx, string? map, InstanceMode? mode)
    {
        if (Denied(ctx, "Instance.List")) return ResultCode.NotPermitted;
        if (map is not null && !_world.HasMap(map)) return ResultCode.NotFound;
        if (mode is { } m && (m < InstanceMode.None || m > InstanceMode.Clan)) return ResultCode.InvalidArgument;
        return ApiResult<IReadOnlyList<int>>.Success(Instances.List(map, mode));
    }
}
