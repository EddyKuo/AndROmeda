// Part of the Unit service of the Game API (UnitApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.Units3.cs:
// Game API: the third part of the Unit group (consumeitem, the option checks, setunittitle, unitwarp, getitem2, the
// mount setters, getequiprefinecost, nude, delequip, the invisible walls, openauction, classchange). The rules are in
// Units/ScriptUnits.Player.cs; this file checks the caller, finds the unit and runs the rule on the unit's map queue (P3).
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class UnitApiService
{
    ApiResult IUnitApi.ConsumeItem(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "Unit.ConsumeItem")) return ResultCode.NotPermitted;
        if (_world.Data.Items.Get(itemId) is not { } item) return ResultCode.NotFound;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        // The item script runs on the player's map; from another map's actor it is posted (review I1).
        var r = AskOrPost(map, () =>
        {
            ScriptUnits.ConsumeItem(p, _world.Data, item);
            return ApiResult<bool>.Success(true);
        }, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult<PlayerOptions> IUnitApi.Options(CallContext ctx)
    {
        if (Denied(ctx, "Unit.Options")) return ResultCode.NotPermitted;
        if (SubjectOrCalculating(ctx) is not { } p) return ResultCode.NoSubject;
        if (p.Map is { } map && !map.Actor.IsCurrent && !MayWait(map))
        {
            // From another map's actor: only the scalar option and cart fields (a stale value is acceptable here, review
            // I1); the status change table is the map's, so SC_ALL_RIDING is not read there.
            return ApiResult<PlayerOptions>.Success(new PlayerOptions(p.Character.Option, Items.CartState.Of(p).On, false));
        }
        var (option, cart, mounting) = p.Map is { } m
            ? ReadOn(m, () => ScriptUnits.Options(p, _world.Data))
            : ScriptUnits.Options(p, _world.Data);
        return ApiResult<PlayerOptions>.Success(new PlayerOptions(option, cart, mounting));
    }

    ApiResult IUnitApi.SetTitle(CallContext ctx, int unitId, string title)
    {
        if (Denied(ctx, "Unit.SetTitle")) return ResultCode.NotPermitted;
        var bytes = System.Text.Encoding.Latin1.GetBytes(title);
        if (unitId != 0 && Unplaced(unitId) is { } floating)
        {
            ScriptUnits.SetUnitTitle(_world, floating, bytes); // no map shows it: nothing to send
            return ApiResult.Success;
        }
        if (UnitOrSubject(ctx, unitId) is not var (u, map)) return ResultCode.NotFound;
        var r = AskOrPost(map, () =>
        {
            ScriptUnits.SetUnitTitle(_world, u, bytes);
            return ApiResult<bool>.Success(true);
        }, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult<int> IUnitApi.Warp(CallContext ctx, int unitId, string? mapName, int x, int y)
    {
        if (Denied(ctx, "Unit.Warp")) return ResultCode.NotPermitted;
        if (UnitOrSubject(ctx, unitId) is not var (u, from)) return ResultCode.NotFound;
        var to = mapName is null ? from : _world.Map(mapName);
        if (to is null) return ResultCode.NotFound;
        ScriptUnits.WarpPlan plan;
        lock (_random) plan = ScriptUnits.PlanWarp(_world, u, from, to, x, y, _random);
        if (plan.Code != 0) return ApiResult<int>.Success(plan.Code);
        if (u is Player p)
        {
            _ = _world.WarpAsync(p, to.Name, plan.X, plan.Y); // pc_setpos; queued, never awaited on a map actor
            return ApiResult<int>.Success(0);
        }
        if (to != from && u is Mob md)
            return AskOrPost(from, () => md.Map != from
                ? ApiResult<int>.Success(1) // bl->prev == nullptr
                : ApiResult<int>.Success(MobWarp.Warp(from, md, to, plan.X, plan.Y, VanishType.Teleport)), 0); // Units/MobWarp.cs
        if (to != from) return ResultCode.Unavailable; // an NPC to another map's actor is not done yet
        return AskOrPost(from, () =>
        {
            if (u.Map != from) return ApiResult<int>.Success(1); // bl->prev == nullptr
            ScriptUnits.WarpOnMap(from, u, plan.X, plan.Y);
            return ApiResult<int>.Success(0);
        }, 0);
    }

    ApiResult IUnitApi.GiveItem(CallContext ctx, ItemGrant grant)
    {
        if (Denied(ctx, "Unit.GiveItem")) return ResultCode.NotPermitted;
        if (grant.Bound is < 0 or > 4) return ResultCode.InvalidArgument; // BOUND_NONE .. BOUND_MAX - 1
        if (_world.Data.Items.Get(grant.ItemId) is not { } d) return ResultCode.NotFound;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        var g = grant.Details;
        var item = g is null
            ? new Items.InventoryItem { NameId = d.Id, Identify = true }
            : ScriptUnits.ItemFor(d, g.Identify, g.Refine, g.Attribute, [g.Card0, g.Card1, g.Card2, g.Card3]);
        item.Bound = (byte)grant.Bound;
        var r = AskOrPost(map, () =>
        {
            var flag = grant.RentSeconds is { } secs
                ? ScriptUnits.RentItem(p, _world.Data, d, item, secs)
                : ScriptUnits.GiveItems(p, _world.Data, d, item, grant.Amount);
            return flag switch
            {
                Items.AddItemResult.Success => ApiResult<bool>.Success(true),
                Items.AddItemResult.Overweight => ResultCode.Overweight,
                Items.AddItemResult.OverItem => ResultCode.InventoryFull,
                _ => (ApiResult<bool>)ResultCode.Unavailable,
            };
        }, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult<bool> IUnitApi.SetMount(CallContext ctx, Mount mount, bool on, int variant)
    {
        if (Denied(ctx, "Unit.SetMount")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        var data = _world.Data;
        return AskOrPost(map, () =>
        {
            switch (mount)
            {
                case Mount.Falcon: ScriptUnits.SetFalcon(p, data, on); break;
                case Mount.Riding: ScriptUnits.SetRiding(p, data, on); break;
                case Mount.Madogear: ScriptUnits.SetMadogear(p, data, on, variant); break;
                default: return ApiResult<bool>.Success(ScriptUnits.SetDragon(p, data, variant, out _));
            }
            return ApiResult<bool>.Success(true);
        }, true);
    }

    ApiResult<int> IUnitApi.EquipRefineCost(CallContext ctx, int slot, int costType, int info)
    {
        if (Denied(ctx, "Unit.EquipRefineCost")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // The inventory is the player's map's and is not thread-safe: from another map's actor that may not wait it is
        // not read (Unavailable, review I1).
        if (p.Map is { } map && !map.Actor.IsCurrent && !MayWait(map)) return ResultCode.Unavailable;
        int? cost = p.Map is { } m
            ? ReadOn(m, () => ScriptUnits.EquipRefineCost(p, _world.Data, slot, costType, info))
            : ScriptUnits.EquipRefineCost(p, _world.Data, slot, costType, info);
        return cost is { } c ? ApiResult<int>.Success(c) : ResultCode.InvalidArgument;
    }

    ApiResult IUnitApi.Nude(CallContext ctx)
    {
        if (Denied(ctx, "Unit.Nude")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        var r = AskOrPost(map, () =>
        {
            ScriptUnits.Nude(p, _world.Data);
            return ApiResult<bool>.Success(true);
        }, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult<bool> IUnitApi.DeleteEquip(CallContext ctx, int slot)
    {
        if (Denied(ctx, "Unit.DeleteEquip")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        return AskOrPost(map, () => ScriptUnits.DeleteEquip(p, _world.Data, slot) is { } ok
            ? ApiResult<bool>.Success(ok)
            : (ApiResult<bool>)ResultCode.NotFound, true);
    }

    ApiResult IUnitApi.SetWall(CallContext ctx, string mapName, int x, int y, int size, int dir, bool shootable, string name)
    {
        if (Denied(ctx, "Unit.SetWall")) return ResultCode.NotPermitted;
        if (_world.Map(mapName) is not { } map) return ResultCode.NotFound;
        var r = AskOrPost(map, () => ApiResult<bool>.Success(Walls.Set(_world, map, x, y, size, dir, shootable, name)), true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult<bool> IUnitApi.WallExists(CallContext ctx, string name)
    {
        if (Denied(ctx, "Unit.WallExists")) return ResultCode.NotPermitted;
        return ApiResult<bool>.Success(Walls.Exists(_world, name)); // iwall_db is a concurrent table
    }

    ApiResult IUnitApi.RemoveWall(CallContext ctx, string name)
    {
        if (Denied(ctx, "Unit.RemoveWall")) return ResultCode.NotPermitted;
        if (Walls.Get(_world, name) is not { } wall) return ResultCode.NotFound;
        var r = AskOrPost(wall.Map, () => Walls.Remove(_world, name) ? ApiResult<bool>.Success(true) : (ApiResult<bool>)ResultCode.NotFound, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult IUnitApi.OpenAuction(CallContext ctx)
    {
        if (Denied(ctx, "Unit.OpenAuction")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Battle.Get("feature.auction", 0) != 0) return ResultCode.Unavailable; // clif_Auction_openwindow is not ported
        // clif_messagecolor(sd, color_table[COLOR_RED], msg_txt(sd, 517), false, SELF): "Auction System is disabled."
        p.Send(ScriptUnits.MessagePacket(p, System.Text.Encoding.Latin1.GetBytes(_world.Data.Msg(517)), true, 0xFF0000));
        return ApiResult.Success;
    }

    ApiResult<TextBytes> IUnitApi.JobName(CallContext ctx, int classId)
    {
        if (Denied(ctx, "Unit.JobName")) return ResultCode.NotPermitted;
        return ApiResult<TextBytes>.Success(TextBytes.From(Data.JobNames.Name(_world.Data, classId)));
    }

    ApiResult<int> IUnitApi.JobOfMapId(CallContext ctx, long mapId, int sex)
    {
        if (Denied(ctx, "Unit.JobOfMapId")) return ResultCode.NotPermitted;
        if (sex < 0) sex = Subject(ctx) is { } p && p.Character.Sex == "F" ? 0 : 1; // sd->status.sex, else SEX_MALE
        return ApiResult<int>.Success(Data.JobNames.JobOfMapId(_world.Data.Jobs, mapId, sex));
    }

    ApiResult IUnitApi.ChangeExp(CallContext ctx, long baseExp, long jobExp)
    {
        if (Denied(ctx, "Unit.ChangeExp")) return ResultCode.NotPermitted;
        if (baseExp == 0 && jobExp == 0) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        var r = AskOrPost(map, () =>
        {
            ScriptUnits.ChangeExp(p, _world.Data, baseExp, jobExp);
            return ApiResult<bool>.Success(true);
        }, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult IUnitApi.ReadBook(CallContext ctx, int bookId, int page)
    {
        if (Denied(ctx, "Unit.ReadBook")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        ScriptUnits.ReadBook(p, bookId, page); // a packet to the player alone
        return ApiResult.Success;
    }

    ApiResult<bool> IUnitApi.OpenQuestUi(CallContext ctx, int questId)
    {
        if (Denied(ctx, "Unit.OpenQuestUi")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // The quest log is the player's map's: from another map's actor that may not wait it is not read and the
        // quest counts as present (the result only picks a warning, review I1).
        return p.Map is { } map && (map.Actor.IsCurrent || MayWait(map))
            ? ApiResult<bool>.Success(ReadOn(map, () => ScriptUnits.OpenQuestUi(p, questId)))
            : ApiResult<bool>.Success(ScriptUnits.OpenQuestUi(p, questId, check: false));
    }

    ApiResult<bool> IUnitApi.StopWalk(CallContext ctx, int unitId, int flag)
    {
        if (Denied(ctx, "Unit.StopWalk")) return ResultCode.NotPermitted;
        if (UnitOrSubject(ctx, unitId) is not var (u, map)) return ResultCode.NotFound;
        return AskOrPost(map, () => ApiResult<bool>.Success(u.Map == map && ScriptUnits.StopWalk(map, u, flag)), true);
    }

    ApiResult IUnitApi.GiveItemGroup(CallContext ctx, int groupId, bool identify)
    {
        if (Denied(ctx, "Unit.GiveItemGroup")) return ResultCode.NotPermitted;
        if (_world.Data.ItemGroups.Get(groupId) is null) return ResultCode.NotFound;
        if (Subject(ctx) is not { Map: { } map } p) return ResultCode.NoSubject;
        var r = AskOrPost(map, () => _world.Data.ItemGroups.GiveGroup(groupId, identify, p, _world.Data, map.Random)
            ? ApiResult<bool>.Success(true)
            : (ApiResult<bool>)ResultCode.NotFound, true);
        return r.Ok ? ApiResult.Success : r.Code;
    }

    ApiResult<int> IUnitApi.GetCell(CallContext ctx, string mapName, int x, int y, int check)
    {
        if (Denied(ctx, "Unit.GetCell")) return ResultCode.NotPermitted;
        if (_world.Map(mapName) is not { } map) return ApiResult<int>.Success(0); // m < 0
        // The cells and NPCs are the map's: read there when this actor may wait on it, else unknown (0, review I1).
        if (!map.Actor.IsCurrent && !MayWait(map)) return ApiResult<int>.Success(0);
        return ApiResult<int>.Success(ReadOn(map, () => ScriptUnits.GetCell(map, x, y, check)));
    }

    ApiResult<long> IUnitApi.BaseExpRatio(CallContext ctx, int percent, int level)
    {
        if (Denied(ctx, "Unit.BaseExpRatio")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (percent is < 0 or > 100) return ResultCode.InvalidArgument;
        var c = p.Character; // scalars, a stale value is acceptable here (review I1)
        if (level == 0) level = c.BaseLevel;
        else if (level < 1 || level > (_world.Data.Jobs.Get(c.Class)?.MaxBaseLevel ?? 0)) return ResultCode.InvalidArgument;
        var exp = ScriptUnits.BaseExpRatio(_world.Data, c.Class, level, percent);
        return exp > 0 || percent == 0 && _world.Data.Jobs.Get(c.Class)?.BaseExp[level - 1] > 0
            ? ApiResult<long>.Success(exp)
            : ResultCode.NotFound;
    }
}
