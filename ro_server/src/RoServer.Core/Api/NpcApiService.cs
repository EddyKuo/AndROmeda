// The Npc service of the Game API (INpcApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Script.cs:
// Game API operations the S3 script commands need (PRD §6.4, M3-7): NPC lookup and view, special effects,
// scripted monster kills and counts, area users, map flags and broadcasts.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:1035-1116 npc_enable_target (MapInstance.Npcs.cs SetNpcView), 1122-1125 npc_name2id
//  - src/map/clif.cpp:9703-9721 clif_specialeffect (ZC_NOTIFY_EFFECT2 0x01f3)
//  - src/map/script.cpp:11446-11519 buildin_killmonster_sub(_strip), 11521-11550 killmonsterall_sub(_strip)
//  - src/map/script.cpp:14353-14400 buildin_mobcount_sub / BUILDIN_FUNC(mobcount)
//  - src/map/script.cpp:12160-12188 BUILDIN_FUNC(getareausers) (map_foreachinallarea, BL_PC)
//  - src/map/clif.cpp:6712-6749 clif_broadcast ("blue"/"ssss" prefixes), 6777-6797 clif_broadcast2
//  - src/map/script.cpp:11957-12062 announce / buildin_announce_sub / mapannounce / areaannounce targets
//
// Left out: the map flags' effects (only the values are kept,
// later systems read them), mapflag-specific setmapflag side effects (pvp, gvg, battleground, noexp...).
//
// From GameApiImpl.Npc.cs:
// Game API: the Npc group and the dialog steps NPC scripts need beyond the M0 set.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:16193-16230 BUILDIN_FUNC(npctalk) (targets and message length),
//    13818-13836 BUILDIN_FUNC(emotion) (the range check)
//  - src/map/clif.cpp:9779-9802 clif_messagecolor_target (ZC_NPC_CHAT, RGB to BGR),
//    9411-9419 clif_emotion (AREA)
// ro_server loads maps when first used (GameWorld.Map); an NPC of a map not loaded yet has no Map. rathena loads every
// map, so map_id2bl finds such an NPC and clif_send AREA/ALL_SAME_MAP reaches nobody: the command succeeds and sends
// nothing (found by the G6 load run: timers of NPCs on unloaded maps logged "Unknown game ID" / npctalk failures).
// The area sends run on the NPC's map actor through Apply (GameApiImpl.Script.cs): a script on another map's actor
// posts them instead of waiting (map actors never wait on each other, review I1).
//
// From GameApiImpl.Units3.cs:
// Game API: the third part of the Unit group (consumeitem, the option checks, setunittitle, unitwarp, getitem2, the
// mount setters, getequiprefinecost, nude, delequip, the invisible walls, openauction, classchange). The rules are in
// Units/ScriptUnits.Player.cs; this file checks the caller, finds the unit and runs the rule on the unit's map queue (P3).
//
// From GameApiImpl.Async.cs:
// Game API reads that run on another map's queue without blocking the caller (PRD §5.12). The job runs on the
// map's actor (MapActor.Request); the caller gets a ValueTask and continues on its own queue when the answer comes
// (scripts: NpcCommand.Wait). Same answers as the blocking members; those stay for callers outside any actor.
// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: buildin_mobcount_sub / BUILDIN_FUNC(mobcount)
// 14369-14405, buildin_getareausers_sub / BUILDIN_FUNC(getareausers) 12160-12188, BUILDIN_FUNC(getunitdata)
// 19065-19397 (through ScriptUnits.MobData / NpcData).
using System.Collections.Concurrent;
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Primitives;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using NpcUnit = RoServer.Core.Units.Npc;

namespace RoServer.Core.Api;

internal sealed partial class NpcApiService : ApiServiceBase, INpcApi
{
    internal NpcApiService(GameApiFacade api) : base(api) { }

    // ---------------------------------------------------------------- Npc

    private static NpcInfo NpcSnapshot(NpcUnit nd) => new(nd.Id, new TextBytes(nd.Spawn.Name), nd.ExName,
        nd.MapName == "-" ? null : GameWorld.MapName(nd.MapName), nd.X, nd.Y, (int)nd.Dir, nd.Class,
        !nd.IsInvisible, (nd.Option & UnitOption.OptionHide) != 0, (nd.Option & UnitOption.OptionCloak) != 0, nd.Spawn.TouchXs, nd.Spawn.TouchYs);

    ApiResult<NpcInfo> INpcApi.Get(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "Npc.Get")) return ResultCode.NotPermitted;
        if (_world.Npcs.Get(npcId != 0 ? npcId : ctx.Caller.NpcId) is not { } nd) return ResultCode.NotFound;
        // On a map actor other than the NPC's (npc_event for OnPCLoginEvent/OnPCLogoutEvent runs on the player's map)
        // the fields are read without waiting: map actors never wait on each other (review I1). Found by the G6 load
        // run (relogs on prt_fild08 asked poring_w01).
        return ApiResult<NpcInfo>.Success(nd.Map is { } map && (map.Actor.IsCurrent || MayWait(map)) ? OnMapOf(map, () => NpcSnapshot(nd)) : NpcSnapshot(nd));
    }

    ApiResult<int> INpcApi.Find(CallContext ctx, string exName)
    {
        if (Denied(ctx, "Npc.Find")) return ResultCode.NotPermitted;
        return _world.Npcs.ByExName(exName) is { } nd ? ApiResult<int>.Success(nd.Id) : ResultCode.NotFound;
    }

    ApiResult INpcApi.SetView(CallContext ctx, int npcId, NpcView view, int charId)
    {
        if (Denied(ctx, "Npc.SetView")) return ResultCode.NotPermitted;
        if (_world.Npcs.Get(npcId != 0 ? npcId : ctx.Caller.NpcId) is not { } nd) return ResultCode.NotFound;
        Units.Player? target = null;
        if (charId > 0 && view is NpcView.CloakOn or NpcView.CloakOff)
        {
            target = _world.OnlineByChar(charId);
            if (target is null) return ResultCode.Unavailable; // npc_enable: invalid target
        }
        // The map's actor owns the NPC once it is placed; before that only the flags change (PlaceNpc reads them).
        var map = nd.Map ?? (nd.MapName == "-" ? null : _world.LoadedMaps.FirstOrDefault(m => m.Name.Equals(GameWorld.MapName(nd.MapName), StringComparison.OrdinalIgnoreCase)));
        if (map is null)
        {
            lock (nd) ApplyUnplaced(nd, view, target);
            return ApiResult.Success;
        }
        return Apply(map, () =>
        {
            if (nd.Map == map) map.SetNpcView(nd, view, target);
            else ApplyUnplaced(nd, view, target);
            return ApiResult.Success;
        });
    }

    /// <summary>npc_enable_target for an NPC no map shows (floating, or its map not loaded yet).</summary>
    private static void ApplyUnplaced(NpcUnit nd, NpcView view, Units.Player? target)
    {
        if (target is not null)
        {
            var changed = view == NpcView.CloakOff ? nd.Option & ~UnitOption.OptionCloak : nd.Option | UnitOption.OptionCloak;
            var listed = nd.CloakListed(target);
            if (!listed && changed != nd.Option) nd.SetCloakListed(target, true);
            else if (listed && changed == nd.Option) nd.SetCloakListed(target, false);
            return;
        }
        switch (view)
        {
            case NpcView.Enable: nd.IsInvisible = false; nd.Option &= ~UnitOption.OptionHide; break;
            case NpcView.HideOff: nd.Option &= ~UnitOption.OptionHide; break;
            case NpcView.HideOn: nd.Option |= UnitOption.OptionHide; break;
            case NpcView.CloakOff: nd.Option &= ~UnitOption.OptionCloak; break;
            case NpcView.CloakOn: nd.Option |= UnitOption.OptionCloak; break;
            default: nd.Option |= UnitOption.OptionHide; nd.IsInvisible = true; break;
        }
        // npc_cloaked_sub runs over the players on nd->m (npc.cpp:1097): none for a map that is not loaded or no map.
    }

    ApiResult INpcApi.Effect(CallContext ctx, int unitId, int type, NpcTalkTarget target)
    {
        if (Denied(ctx, "Npc.Effect")) return ResultCode.NotPermitted;
        var id = unitId != 0 ? unitId : ctx.Caller.NpcId;
        Unit? unit = _world.Npcs.Get(id) is NpcUnit nd ? nd : _world.OnlineByAccount(id);
        MapInstance? map = unit?.Map;
        if (unit is null)
        {
            // a monster or another unit: the world's unit index, no wait on each loaded map's actor (PRD §5.12)
            if (_world.UnitAt(id) is var (u, m)) { unit = u; map = m; }
        }
        if (unit is null || map is null) return ResultCode.NotFound;
        var packet = new ZcNotifyEffect2 { Aid = (uint)unit.Id, EffectId = (uint)type };
        switch (target)
        {
            case NpcTalkTarget.Self:
                if (Subject(ctx) is not { } self) return ResultCode.NoSubject;
                self.Send(packet);
                return ApiResult.Success;
            // clif_specialeffect: after the target, a disguised player gets its copy (clif.cpp:9717-9720)
            case NpcTalkTarget.All:
                foreach (var p in _world.Online) p.Send(packet);
                Disguise.SendCopy(unit, packet, c => c.Aid = Disguise.SelfId(unit));
                return ApiResult.Success;
            case NpcTalkTarget.Map:
                return Apply(map, () =>
                {
                    foreach (var p in map.Players) if (p.OnMap) p.Send(packet);
                    Disguise.SendCopy(unit, packet, c => c.Aid = Disguise.SelfId(unit));
                    return ApiResult.Success;
                });
            default:
                return Apply(map, () =>
                {
                    if (unit.Map == map) map.SendArea(unit.X, unit.Y, packet, unit as NpcUnit); // a dynamic NPC: its owner only
                    Disguise.SendCopy(unit, packet, c => c.Aid = Disguise.SelfId(unit));
                    return ApiResult.Success;
                });
        }
    }

    /// <summary>CHAT_SIZE_MAX (src/map/map.hpp:286) minus the terminating zero.</summary>
    private const int ChatSizeMax = 255;

    /// <summary>ET_MAX (src/map/clif.hpp:263-353).</summary>
    private const int EmotionMax = 88;

    ApiResult INpcApi.Talk(CallContext ctx, int npcId, TextBytes message, NpcTalkTarget target, int color)
    {
        if (Denied(ctx, "Npc.Talk")) return ResultCode.NotPermitted;
        var id = npcId != 0 ? npcId : ctx.Caller.NpcId;
        if (_world.Npcs.Get(id) is not { } nd) return ResultCode.NotFound;
        var map = nd.Map;
        var text = message.Bytes.Length > ChatSizeMax ? message.Bytes[..ChatSizeMax] : message.Bytes;
        var bgr = (uint)(((color & 0x0000FF) << 16) | (color & 0x00FF00) | ((color & 0xFF0000) >> 16)); // RGB to BGR
        var packet = new ZcNpcChat { Gid = (uint)nd.Id, Color = bgr, Message = text };
        switch (target)
        {
            case NpcTalkTarget.Self:
                if (Subject(ctx) is not { } self) return ResultCode.NoSubject;
                self.Send(packet);
                return ApiResult.Success;
            case NpcTalkTarget.All:
                foreach (var p in _world.Online) p.Send(packet);
                return ApiResult.Success;
            case NpcTalkTarget.Map:
                if (map is null) return ApiResult.Success; // map not loaded: nobody on it
                return Apply(map, () =>
                {
                    foreach (var p in map.Players) if (p.OnMap) p.Send(packet);
                    return ApiResult.Success;
                });
            default:
                if (map is null) return ApiResult.Success; // map not loaded: nobody near
                return Apply(map, () =>
                {
                    if (nd.Map == map) map.SendArea(nd.X, nd.Y, packet, nd); // a dynamic NPC talks to its owner only (clif.cpp:445-448)
                    return ApiResult.Success;
                });
        }
    }

    ApiResult INpcApi.Emotion(CallContext ctx, int unitId, int type)
    {
        if (Denied(ctx, "Npc.Emotion")) return ResultCode.NotPermitted;
        if (type < 0 || type >= EmotionMax) return ResultCode.InvalidArgument;
        var id = unitId != 0 ? unitId : ctx.Caller.NpcId;
        // script_rid2bl / map_id2bl: any unit, so a monster attached to OnTouchNPC (getattachedrid()) shows it too
        Unit? unit = _world.Npcs.Get(id) is Npc nd ? nd : _world.OnlineByAccount(id) ?? _world.UnitAt(id)?.Unit;
        if (unit is null) return ResultCode.NotFound;
        if (unit.Map is not { } map) return ApiResult.Success; // NPC of a map not loaded (or a player between maps): nobody to see it
        return Apply(map, () =>
        {
            if (unit.Map != map) return ResultCode.NotFound;
            map.SendArea(unit.X, unit.Y, new ZcEmotion { Gid = unit.Id, Type = (byte)type }, unit as Npc); // a dynamic NPC: its owner only
            return ApiResult.Success;
        });
    }

    ApiResult INpcApi.ClassChange(CallContext ctx, int npcId, int classId, bool self)
    {
        if (Denied(ctx, "Npc.ClassChange")) return ResultCode.NotPermitted;
        var id = npcId != 0 ? npcId : ctx.Caller.NpcId;
        if (_world.Npcs.Get(id) is not { Map: { } map } nd) return ResultCode.NotFound;
        Player? to = null;
        if (self && (to = Subject(ctx)) is null) return ResultCode.NoSubject;
        var r = AskOrPost(map, () =>
        {
            ScriptUnits.ClassChange(map, _world.Data, nd, classId, to);
            return ApiResult<bool>.Success(true);
        }, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ValueTask<ApiResult<NpcInfo>> INpcApi.GetAsync(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "Npc.Get")) return new(ResultCode.NotPermitted);
        if (_world.Npcs.Get(npcId != 0 ? npcId : ctx.Caller.NpcId) is not { } nd) return new(ResultCode.NotFound);
        return nd.Map is { } map ? Succeed(OnMapAsync(map, () => NpcSnapshot(nd))) : new(ApiResult<NpcInfo>.Success(NpcSnapshot(nd)));
    }
}
