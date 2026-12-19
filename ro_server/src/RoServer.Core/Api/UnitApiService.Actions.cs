// Part of the Unit service of the Game API (UnitApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.Units2.cs:
// Game API: the second part of the Unit group (status changes on any unit, sounds, the minimap, warps of parties,
// guilds and areas, NPC display and walking). The rules are in Units/ScriptUnits.Actions.cs; this file checks the
// caller, finds the unit and runs the rule on the unit's map queue (P3).
using RoServer.Core.Primitives;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Api;

internal sealed partial class UnitApiService
{
    /// <summary>
    /// A read of the unit's map: waited for, except from another actor where it runs at once (rathena reads it on its
    /// one thread; no actor waits on another, review I1). From another actor <paramref name="job"/> may only read
    /// thread-safe state (scalar fields, immutable data, concurrent collections), never the map's own collections; a
    /// value one step old is acceptable there.
    /// </summary>
    private static T ReadOn<T>(MapInstance map, Func<T> job) =>
        map.Actor.IsCurrent || !MayWait(map) ? job() : map.Actor.Ask(job).GetAwaiter().GetResult();

    /// <summary>unitId 0 is the subject (a player's account id otherwise, or a monster / NPC).</summary>
    private (Units.Unit Unit, MapInstance Map)? UnitOrSubject(CallContext ctx, int unitId) =>
        unitId != 0 ? FindUnit(unitId) : Subject(ctx) is { Map: { } m } p ? (p, m) : null;

    /// <summary>
    /// UnitOrSubject for sc_start / sc_end: a player still loading a map is found on the map it is headed to
    /// (PendingMap). rathena's map_id2bl finds the player whatever sd->prev is, and status_change_start sends the icon to
    /// the area of sd->m (script.cpp:12401-12466, clif.cpp:516-524; live batch 43, wl).
    /// </summary>
    private (Units.Unit Unit, MapInstance Map)? StatusTarget(CallContext ctx, int unitId)
    {
        var p = unitId != 0 ? _world.OnlineByAccount(unitId) : Subject(ctx);
        if (p is not null && (p.Map ?? p.PendingMap) is { } m) return (p, m);
        return unitId != 0 ? FindUnit(unitId) : null;
    }

    ApiResult<bool> IUnitApi.StartStatus(CallContext ctx, int unitId, int type, int durationMs, int val1, int val2, int val3, int val4,
        int rate, int flag)
    {
        if (Denied(ctx, "Unit.StartStatus")) return ResultCode.NotPermitted;
        if (_world.Data.StatusChanges.Get(type) is null) return ResultCode.InvalidArgument;
        if (StatusTarget(ctx, unitId) is not var (u, map)) return ResultCode.NotFound;
        return AskOrPost(map, () => Battle.Combat.MapOf(u) == map
            ? ApiResult<bool>.Success(ScriptUnits.StartStatus(map, u, _world.Data, type, durationMs, val1, val2, val3, val4, rate, flag))
            : ApiResult<bool>.Success(false), true);
    }

    ApiResult IUnitApi.EndStatus(CallContext ctx, int unitId, int type)
    {
        if (Denied(ctx, "Unit.EndStatus")) return ResultCode.NotPermitted;
        if (StatusTarget(ctx, unitId) is not var (u, map)) return ResultCode.NotFound;
        return Apply(map, () => ScriptUnits.EndStatus(map, u, _world.Data, type) switch
        {
            ScriptUnits.EndResult.Unknown => (ApiResult)ResultCode.InvalidArgument,
            ScriptUnits.EndResult.CannotClear => ResultCode.Unavailable,
            _ => ApiResult.Success,
        });
    }

    ApiResult IUnitApi.EndClassStatuses(CallContext ctx, int job) =>
        Denied(ctx, "Unit.EndClassStatuses") ? ResultCode.NotPermitted
        : job > 0 && _world.Data.Jobs.Get(job) is null ? ResultCode.InvalidArgument // pcdb_checkid
        : OnSubjectMap(ctx, "Unit.EndClassStatuses", (p, map) => { ScriptUnits.EndClassStatuses(map, p, _world.Data, job); return ApiResult.Success; });

    ApiResult IUnitApi.Transform(CallContext ctx, int mobId, int durationMs, int type, int val1, int val2, int val3, int val4, bool active)
    {
        if (Denied(ctx, "Unit.Transform")) return ResultCode.NotPermitted;
        if (_world.Data.Mobs.Get(mobId) is null) return ResultCode.NotFound;
        if (mobId == GameConstants.MobIdEmperium) return ResultCode.InvalidArgument; // Monster 'Emperium' cannot be used
        if (type < -1 || (type >= 0 && _world.Data.StatusChanges.Get(type) is null)) return ResultCode.InvalidArgument;
        return OnSubjectMap(ctx, "Unit.Transform", (p, map) =>
            ScriptUnits.Transform(map, _world, p, mobId, durationMs, type, val1, val2, val3, val4, active) ? ApiResult.Success : ResultCode.Unavailable);
    }

    ApiResult IUnitApi.Sound(CallContext ctx, string file, int type)
    {
        if (Denied(ctx, "Unit.Sound")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        p.Send(ScriptUnits.SoundPacket(p, file, type)); // clif_soundeffect(*sd, name, type, SELF)
        return ApiResult.Success;
    }

    ApiResult IUnitApi.SoundAll(CallContext ctx, string file, int type, string? mapName, int x0, int y0, int x1, int y1)
    {
        if (Denied(ctx, "Unit.SoundAll")) return ResultCode.NotPermitted;
        if (mapName is null)
        {
            // area around the attached player, else the NPC
            (Units.Unit Unit, MapInstance Map)? at = Subject(ctx) is { Map: { } pm } p ? (p, pm)
                : _world.Npcs.Get(ctx.Caller.NpcId) is { Map: { } nm } nd ? (nd, nm) : null;
            if (at is not var (bl, m)) return ApiResult.Success;
            return Apply(m, () => { m.SendArea(bl.X, bl.Y, ScriptUnits.SoundPacket(bl, file, type), bl as Units.Npc); return ApiResult.Success; });
        }
        if (_world.Map(mapName) is not { } map) return ApiResult.Success;
        return Apply(map, () => { ScriptUnits.SoundMap(map, file, type, x0, y0, x1, y1); return ApiResult.Success; });
    }

    ApiResult IUnitApi.ViewPoint(CallContext ctx, string? mapName, int type, int x, int y, int id, int color)
    {
        if (Denied(ctx, "Unit.ViewPoint")) return ResultCode.NotPermitted;
        var packet = ScriptUnits.ViewPointPacket(ctx.Caller.NpcId, type, x, y, id, color);
        if (mapName is null)
        {
            if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
            p.Send(packet);
            return ApiResult.Success;
        }
        if (_world.Map(mapName) is not { } map) return ResultCode.NotFound;
        return Apply(map, () =>
        {
            foreach (var pl in map.Players) pl.Send(packet); // map_foreachinmap(BL_PC)
            return ApiResult.Success;
        });
    }

    ApiResult IUnitApi.ShowMessage(CallContext ctx, TextBytes message, bool colored, int color)
    {
        if (Denied(ctx, "Unit.ShowMessage")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        p.Send(ScriptUnits.MessagePacket(p, message.Bytes, colored, color));
        return ApiResult.Success;
    }

    ApiResult IUnitApi.ShowDigit(CallContext ctx, int type, int value)
    {
        if (Denied(ctx, "Unit.ShowDigit")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        p.Send(new ZcShowdigit { Type = (byte)type, Value = value });
        return ApiResult.Success;
    }

    ApiResult IUnitApi.RemoveEffect(CallContext ctx, int unitId, int effect, NpcTalkTarget target)
    {
        if (Denied(ctx, "Unit.RemoveEffect")) return ResultCode.NotPermitted;
        if (FindUnit(unitId != 0 ? unitId : ctx.Caller.NpcId) is not var (u, map)) return ResultCode.NotFound;
        var packet = new ZcRemoveEffect { Aid = (uint)u.Id, EffectId = (uint)effect };
        switch (target)
        {
            // clif_specialeffect_remove: after the target, a disguised source gets its copy (clif.cpp:9771-9775)
            case NpcTalkTarget.Self:
                if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
                p.Send(packet);
                Disguise.SendCopy(u, packet, c => c.Aid = Disguise.SelfId(u));
                return ApiResult.Success;
            case NpcTalkTarget.All:
                foreach (var pl in _world.Online) pl.Send(packet);
                Disguise.SendCopy(u, packet, c => c.Aid = Disguise.SelfId(u));
                return ApiResult.Success;
            default:
                return Apply(map, () =>
                {
                    if (target == NpcTalkTarget.Map) foreach (var pl in map.Players) pl.Send(packet);
                    else map.SendArea(u.X, u.Y, packet);
                    Disguise.SendCopy(u, packet, c => c.Aid = Disguise.SelfId(u));
                    return ApiResult.Success;
                });
        }
    }

    ApiResult<bool> IUnitApi.IsNpcCloaked(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "Unit.IsNpcCloaked")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Npcs.Get(npcId != 0 ? npcId : ctx.Caller.NpcId) is not { } nd) return ResultCode.NotFound;
        return ApiResult<bool>.Success(nd.IsCloakedFor(p));
    }

    ApiResult IUnitApi.SetItemUse(CallContext ctx, bool enabled)
    {
        if (Denied(ctx, "Unit.SetItemUse")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        ScriptUnits.SetItemUse(p, enabled);
        return ApiResult.Success;
    }

    ApiResult<int> IUnitApi.EquippedCount(CallContext ctx, IReadOnlyList<int> itemIds)
    {
        if (Denied(ctx, "Unit.EquippedCount")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(OnMapSync(p, () => ScriptUnits.EquippedCount(p, _world.Data, itemIds)));
    }

    ApiResult IUnitApi.WarpParty(CallContext ctx, int partyId, string target, int x, int y, string? fromMap, int rx, int ry)
    {
        if (Denied(ctx, "Unit.WarpParty")) return ResultCode.NotPermitted;
        if (_world.Social.Parties.Get(partyId) is not { } party) return ResultCode.NotFound;
        return ScriptUnits.WarpParty(_world, party, target, x, y, fromMap, rx, ry, Subject(ctx), _random) ? ApiResult.Success : ResultCode.Unavailable;
    }

    ApiResult IUnitApi.WarpGuild(CallContext ctx, int guildId, string target, int x, int y)
    {
        if (Denied(ctx, "Unit.WarpGuild")) return ResultCode.NotPermitted;
        if (_world.Guilds.Find(guildId) is null) return ResultCode.NotFound;
        return ScriptUnits.WarpGuild(_world, guildId, target, x, y, Subject(ctx)) ? ApiResult.Success : ResultCode.InvalidArgument;
    }

    ApiResult IUnitApi.AreaWarp(CallContext ctx, string mapName, int x0, int y0, int x1, int y1, string target, int x2, int y2, int x3, int y3)
    {
        if (Denied(ctx, "Unit.AreaWarp")) return ResultCode.NotPermitted;
        if (_world.Map(mapName) is not { } map) return ResultCode.NotFound;
        string? to = null;
        if (target != "Random")
        {
            if (_world.Map(target) is null) return ResultCode.NotFound;
            to = target;
        }
        bool Inside(Player p) => p.OnMap && p.X >= Math.Min(x0, x1) && p.X <= Math.Max(x0, x1)
            && p.Y >= Math.Min(y0, y1) && p.Y <= Math.Max(y0, y1);
        // map_foreachinallarea(BL_PC). From another actor the list comes from the world's concurrent unit index, not
        // the map's own collections (review I1); a position one step old is acceptable for picking who is warped.
        var players = map.Actor.IsCurrent || MayWait(map)
            ? ReadOn(map, () => map.Players.Where(Inside).ToList())
            : [.. _world.UnitsOn(map).OfType<Player>().Where(Inside)];
        foreach (var p in players) ScriptUnits.AreaWarpOne(_world, p, to, x2, y2, x3, y3, _random);
        return ApiResult.Success;
    }

    ApiResult IUnitApi.NpcDisplay(CallContext ctx, int npcId, string? name, int classId, int size)
    {
        if (Denied(ctx, "Unit.NpcDisplay")) return ResultCode.NotPermitted;
        if (_world.Npcs.Get(npcId) is not { } nd) return ResultCode.NotFound;
        var bytes = name is null ? null : System.Text.Encoding.Latin1.GetBytes(name);
        if (nd.Map is not { } map)
        {
            if (bytes is not null) nd.NameOverride = bytes;
            if (classId != -1) nd.ClassOverride = classId;
            if (size != -1) nd.Size = size;
            return ApiResult.Success;
        }
        return Apply(map, () => { ScriptUnits.NpcDisplay(map, nd, bytes, classId, size); return ApiResult.Success; });
    }

    ApiResult IUnitApi.NpcSpeed(CallContext ctx, int npcId, int speed)
    {
        if (Denied(ctx, "Unit.NpcSpeed")) return ResultCode.NotPermitted;
        if (speed is < GameConstants.MinWalkSpeed or > GameConstants.MaxWalkSpeed) return ResultCode.InvalidArgument;
        if (_world.Npcs.Get(npcId) is not { } nd) return ResultCode.NotFound;
        nd.Speed = speed;
        return ApiResult.Success;
    }

    ApiResult IUnitApi.NpcWalkTo(CallContext ctx, int npcId, int x, int y)
    {
        if (Denied(ctx, "Unit.NpcWalkTo")) return ResultCode.NotPermitted;
        if (_world.Npcs.Get(npcId) is not { } nd) return ResultCode.NotFound;
        if (nd.Map is not { } map) return ResultCode.Unavailable; // NPC is not on a map
        if (x < 0 || x >= map.Cells.Width || y < 0 || y >= map.Cells.Height) return ResultCode.InvalidArgument;
        return Apply(map, () =>
        {
            ScriptUnits.CalcNpc(nd, _world.Data); // status_calc_npc
            map.WalkTo(nd, x, y);
            return ApiResult.Success;
        });
    }

    ApiResult IUnitApi.NpcStop(CallContext ctx, int npcId, int flag)
    {
        if (Denied(ctx, "Unit.NpcStop")) return ResultCode.NotPermitted;
        if (_world.Npcs.Get(npcId) is not { } nd) return ResultCode.NotFound;
        if (nd.Map is not { } map) return ApiResult.Success;
        return Apply(map, () => { ScriptUnits.NpcStop(map, nd, flag); return ApiResult.Success; });
    }

    ApiResult<bool> IUnitApi.Walk(CallContext ctx, int unitId, int x, int y, int targetId, string? doneEvent)
    {
        if (Denied(ctx, "Unit.Walk")) return ResultCode.NotPermitted;
        if (FindUnit(unitId) is not var (u, map)) return ResultCode.NotFound;
        if (u.ForceWalk) return ResultCode.Unavailable; // already forced to walk
        return AskOrPost(map, () =>
        {
            Units.Unit? target = null;
            if (targetId != 0 && (target = map.Find(targetId)) is null) return (ApiResult<bool>)ResultCode.NotFound; // bad target destination
            return ApiResult<bool>.Success(ScriptUnits.Walk(map, u, _world.Data, x, y, target, doneEvent));
        }, true);
    }

    /// <summary>The subject, also while its status is being calculated (item scripts in status_calc_pc).</summary>
    private Units.Player? SubjectOrCalculating(CallContext ctx) =>
        (ctx.Subject == 0 ? null : RoServer.Core.Status.StatusCalcPort.Calculating(ctx.Subject)) ?? Subject(ctx);

    ApiResult<int> IUnitApi.IsEquipped(CallContext ctx, IReadOnlyList<int> itemIds)
    {
        if (Denied(ctx, "Unit.IsEquipped")) return ResultCode.NotPermitted;
        if (ctx.Subject != 0 && RoServer.Core.Status.StatusCalcPort.Calculating(ctx.Subject) is { } calc)
            return ApiResult<int>.Success(ScriptUnits.IsEquipped(calc, _world.Data, itemIds)); // on the calculating thread
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(OnMapSync(p, () => ScriptUnits.IsEquipped(p, _world.Data, itemIds)));
    }

    ApiResult<int> IUnitApi.EquipCard(CallContext ctx, int equipSlot, int slot)
    {
        if (Denied(ctx, "Unit.EquipCard")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(ScriptUnits.EquipCard(p, equipSlot, slot));
    }

    ApiResult<ItemDetail> IUnitApi.ItemDetail(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "Unit.ItemDetail")) return ResultCode.NotPermitted;
        var data = _world.Data;
        if (data.Items.Get(itemId) is not { } d) return ResultCode.NotFound;
        return ApiResult<ItemDetail>.Success(new ItemDetail(d.Id, d.AegisName, d.Name, d.Buy, d.Sell, (int)d.Type,
            ScriptUnits.MaxChance(_world, d.Id), d.Gender, (int)d.Locations, d.Weight, d.Attack, d.Defense, d.Range, d.Slots, d.View,
            ScriptUnits.SubType(d, data), d.EquipLevelMin, d.EquipLevelMax, d.WeaponLevel, d.ArmorLevel, 0, d.MagicAttack));
    }

    ApiResult IUnitApi.ShopUpdate(CallContext ctx, string npcName, int itemId, int price, int stock)
    {
        if (Denied(ctx, "Unit.ShopUpdate")) return ResultCode.NotPermitted;
        // every NPCTYPE_*SHOP (script.cpp:24226); the stock only counts for a marketshop
        if (_world.Npcs.ByExName(npcName) is not { Subtype: NpcSubtype.Shop } nd) return ResultCode.NotFound; // Not found.
        if (nd.Shop.Count == 0) return ResultCode.Unavailable; // Attempt to update empty shop
        return ScriptUnits.ShopUpdate(nd, _world.Data, itemId, price, stock, _world) ? ApiResult.Success : ResultCode.InvalidArgument;
    }

    ApiResult<bool> IUnitApi.CallShop(CallContext ctx, string npcName, int flag)
    {
        if (Denied(ctx, "Unit.CallShop")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // NPCTYPE_*SHOP and NPCTYPE_BARTER (script.cpp:18186)
        if (_world.Npcs.ByExName(npcName) is not { Subtype: NpcSubtype.Shop or NpcSubtype.Barter } nd) return ResultCode.NotFound; // Shop not found (or NPC is not shop type)
        // sd->state.callshop = 1 only for NPCTYPE_SHOP and NPCTYPE_BARTER (script.cpp:18192-18194, 18222-18224)
        var callshop = nd.Subtype == NpcSubtype.Barter || nd.Spawn.ShopType == NpcShopType.Shop;
        return OnMapSync(p, () =>
        {
            if (p.Map is not { } map) return (ApiResult<bool>)ResultCode.Unavailable;
            // a marketshop with nothing in stock: Unavailable (script.cpp:18209-18212)
            return ScriptUnits.CallShop(map, p, nd, flag) ? ApiResult<bool>.Success(callshop) : (ApiResult<bool>)ResultCode.Unavailable;
        });
    }

    ApiResult IUnitApi.SavePoint(CallContext ctx, string mapName, int x, int y, int dx, int dy)
    {
        if (Denied(ctx, "Unit.SavePoint")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Cells(mapName) is null) return ResultCode.NotFound; // mapindex_name2id
        return OnMapSync(p, () => ScriptUnits.SavePoint(_world, p, mapName, x, y, dx, dy, _random) ? ApiResult.Success : (ApiResult)ResultCode.InvalidArgument);
    }

    ApiResult<IReadOnlyList<int>> IUnitApi.UnloadNpc(CallContext ctx, string npcName)
    {
        if (Denied(ctx, "Unit.UnloadNpc")) return ResultCode.NotPermitted;
        if (_world.Npcs.ByExName(npcName) is not { } nd) return ResultCode.NotFound;
        if (nd.Id == ctx.Caller.NpcId) return ResultCode.InvalidArgument; // You cannot self-unload NPC
        return ApiResult<IReadOnlyList<int>>.Success(ScriptUnits.UnloadNpc(_world, nd));
    }

    // Ported from rathena src/map/script.cpp:25685-25789 BUILDIN_FUNC(duplicate) (commit 1c33058), GPL-3.0
    ApiResult<NpcCopy> IUnitApi.DuplicateNpc(CallContext ctx, NpcDuplicateSpec spec)
    {
        if (Denied(ctx, "Unit.DuplicateNpc")) return ResultCode.NotPermitted;
        if (_world.Npcs.ByExName(spec.Npc) is not { } nd) return ResultCode.NotFound; // No such NPC
        if (_world.Cells(spec.Map) is not { } cells) return ResultCode.NotFound; // map not found
        if (!cells.InBounds(spec.X, 0) || !cells.InBounds(0, spec.Y)) return ResultCode.InvalidArgument; // coordinate out of bounds
        if (spec.Name is { } n && System.Text.Encoding.Latin1.GetByteCount(n) > ScriptUnits.NpcNameLength) return ResultCode.InvalidArgument; // new NPC name is too long
        var copy = ScriptUnits.DuplicateNpc(_world, nd, spec, _world.Instances.MapId(cells.Name));
        return copy is null ? ResultCode.Unavailable : ApiResult<NpcCopy>.Success(new NpcCopy(copy.Id, copy.ExName, nd.Id));
    }

    // Ported from rathena src/map/script.cpp:25790-25821 BUILDIN_FUNC(duplicate_dynamic) (commit 1c33058), GPL-3.0
    ApiResult<NpcCopy> IUnitApi.DuplicateNpcForPlayer(CallContext ctx, string npcName)
    {
        if (Denied(ctx, "Unit.DuplicateNpcForPlayer")) return ResultCode.NotPermitted;
        if (_world.Npcs.ByExName(npcName) is not { } nd) return ResultCode.NotFound; // No such NPC
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => _world.DuplicateNpcForPlayer(nd, p) is { } copy
            ? ApiResult<NpcCopy>.Success(new NpcCopy(copy.Id, copy.ExName, nd.Id))
            : (ApiResult<NpcCopy>)ResultCode.Unavailable);
    }

    private int SkillIdOf(string skill) => int.TryParse(skill, out var n) ? n : _world.Data.Skills.IdOf(skill);

    ApiResult IUnitApi.SkillUseId(CallContext ctx, int unitId, string skill, int level, int targetId, int casttime, int cancel)
    {
        if (Denied(ctx, "Unit.SkillUseId")) return ResultCode.NotPermitted;
        var id = SkillIdOf(skill);
        if (_world.Data.Skills.Get(id) is null) return ResultCode.InvalidArgument; // Invalid skill
        if (UnitOrSubject(ctx, unitId) is not var (u, map)) return ResultCode.NotFound;
        return Apply(map, () => { ScriptUnits.SkillUseId(map, u, _world.Data, id, level, targetId, casttime, cancel); return ApiResult.Success; });
    }

    ApiResult IUnitApi.SkillUsePos(CallContext ctx, int unitId, string skill, int level, int x, int y, int casttime, int cancel)
    {
        if (Denied(ctx, "Unit.SkillUsePos")) return ResultCode.NotPermitted;
        var id = SkillIdOf(skill);
        if (_world.Data.Skills.Get(id) is null) return ResultCode.InvalidArgument;
        if (UnitOrSubject(ctx, unitId) is not var (u, map)) return ResultCode.NotFound;
        return Apply(map, () => { ScriptUnits.SkillUsePos(map, u, _world.Data, id, level, x, y, casttime, cancel); return ApiResult.Success; });
    }

    ApiResult IUnitApi.ShopDelete(CallContext ctx, string npcName, IReadOnlyList<int> itemIds)
    {
        if (Denied(ctx, "Unit.ShopDelete")) return ResultCode.NotPermitted;
        if (_world.Npcs.ByExName(npcName) is not { Subtype: NpcSubtype.Shop } nd) return ResultCode.NotFound; // Not found.
        ScriptUnits.ShopDelete(nd, itemIds, _world);
        return ApiResult.Success;
    }

    ApiResult IUnitApi.MoveNpc(CallContext ctx, string npcName, int x, int y, int dir)
    {
        if (Denied(ctx, "Unit.MoveNpc")) return ResultCode.NotPermitted;
        if (_world.Npcs.ByExName(npcName) is not { } nd) return ResultCode.NotFound;
        if (nd.Map is not { } map) { ScriptUnits.MoveNpc(null, nd, x, y, dir); return ApiResult.Success; }
        return Apply(map, () => { ScriptUnits.MoveNpc(map, nd, x, y, dir); return ApiResult.Success; });
    }
}
