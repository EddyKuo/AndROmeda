// Part of the Unit service of the Game API (UnitApiService.cs): the GM command half (GameApi/Units.Gm.cs, gm48) for
// @refineui, @stylist, @autoloot, @alootid, @aloottype, @disguise and @undisguise. The rules are in Items/Refine.cs,
// Items/Stylist.cs, Items/AutoLoot.cs and Units/Disguise.cs; this file checks the caller, finds the subject and runs the
// rule on its map's queue.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class UnitApiService
{
    // Ported from rathena src/map/atcommand.cpp:11228-11248 ACMD_FUNC(refineui) (commit 1c33058), GPL-3.0
    ApiResult<UiWindowOpen> IUnitApi.OpenRefineUiCommand(CallContext ctx) =>
        OnSubject(ctx, "Unit.OpenRefineUiCommand", (p, _) =>
        {
            if (_world.Data.Battle.Get("feature.refineui", 1) == 0) return ApiResult<UiWindowOpen>.Success(UiWindowOpen.Disabled);
            if (RefineState.Of(p).UiOpen) return ApiResult<UiWindowOpen>.Success(UiWindowOpen.AlreadyOpen);
            Refine.OpenUi(p); // clif_refineui_open
            return ApiResult<UiWindowOpen>.Success(UiWindowOpen.Opened);
        }, UiWindowOpen.Opened);

    // Ported from rathena src/map/atcommand.cpp:11251-11271 ACMD_FUNC(stylist) (commit 1c33058), GPL-3.0
    ApiResult<UiWindowOpen> IUnitApi.OpenStylistCommand(CallContext ctx) =>
        OnSubject(ctx, "Unit.OpenStylistCommand", (p, _) =>
        {
            if (!Stylist.Enabled(_world.Data)) return ApiResult<UiWindowOpen>.Success(UiWindowOpen.Disabled);
            if (Stylist.IsOpen(p)) return ApiResult<UiWindowOpen>.Success(UiWindowOpen.AlreadyOpen);
            Stylist.Open(p); // clif_ui_open(OUT_UI_STYLIST)
            return ApiResult<UiWindowOpen>.Success(UiWindowOpen.Opened);
        }, UiWindowOpen.Opened);

    ApiResult<AutolootSettings> IUnitApi.GetAutoloot(CallContext ctx) =>
        OnSubject(ctx, "Unit.GetAutoloot",
            (p, _) => ApiResult<AutolootSettings>.Success(new AutolootSettings(AutoLoot.Rate(p), AutoLoot.Items(p), AutoLoot.Types(p))),
            new AutolootSettings(0, [], 0));

    ApiResult IUnitApi.SetAutolootRate(CallContext ctx, int rate)
    {
        if (rate is < 0 or > 10000) return Denied(ctx, "Unit.SetAutolootRate") ? ResultCode.NotPermitted : ResultCode.InvalidArgument;
        return OnSubject(ctx, "Unit.SetAutolootRate", (p, _) =>
        {
            AutoLoot.SetRate(p, rate);
            return ApiResult.Success;
        });
    }

    ApiResult<AutolootChange> IUnitApi.ChangeAutolootItem(CallContext ctx, int itemId, bool add)
    {
        if (_world.Data.Items.Get(itemId) is null) return Denied(ctx, "Unit.ChangeAutolootItem") ? ResultCode.NotPermitted : ResultCode.NotFound;
        return OnSubject(ctx, "Unit.ChangeAutolootItem",
            (p, _) => ApiResult<AutolootChange>.Success((AutolootChange)(add ? AutoLoot.AddItem(p, itemId) : AutoLoot.RemoveItem(p, itemId))),
            AutolootChange.Done);
    }

    ApiResult<AutolootChange> IUnitApi.ChangeAutolootType(CallContext ctx, int type, bool add)
    {
        if (type is < 0 or >= AutoLoot.TypeMax) return Denied(ctx, "Unit.ChangeAutolootType") ? ResultCode.NotPermitted : ResultCode.InvalidArgument;
        return OnSubject(ctx, "Unit.ChangeAutolootType",
            (p, _) => ApiResult<AutolootChange>.Success((AutolootChange)(add ? AutoLoot.AddType(p, type) : AutoLoot.RemoveType(p, type))),
            AutolootChange.Done);
    }

    ApiResult IUnitApi.ResetAutoloot(CallContext ctx, bool items) =>
        OnSubject(ctx, "Unit.ResetAutoloot", (p, _) =>
        {
            if (items) AutoLoot.ResetItems(p);
            else AutoLoot.ResetTypes(p);
            return ApiResult.Success;
        });

    // Ported from rathena src/map/atcommand.cpp:5740-5750 (ACMD_FUNC(disguise)'s lookup) (commit 1c33058), GPL-3.0
    ApiResult<int> IUnitApi.FindDisguise(CallContext ctx, string monsterOrNpc)
    {
        if (Denied(ctx, "Unit.FindDisguise")) return ResultCode.NotPermitted;
        int id;
        if ((id = Atoi(monsterOrNpc)) > 0)
        {
            // Acquired an ID: mobdb_checkid or npcdb_checkid
            if (!Disguise.IsClass(_world.Data, id)) id = 0;
        }
        else
        {
            // Acquired a Name: mobdb_searchname, then npc_name2id
            id = Monster.SearchName(new CallContext(Caller.System), monsterOrNpc) is { Ok: true } mob ? mob.Value : 0;
            if (id == 0 && _world.Npcs.ByExName(monsterOrNpc) is { } nd) id = nd.Class;
        }
        return id == 0 ? ResultCode.NotFound : ApiResult<int>.Success(id);
    }

    /// <summary>atoi: leading blanks, a sign, then digits; 0 when there are none; out of range is clamped (glibc strtol).</summary>
    private static int Atoi(string s)
    {
        var m = System.Text.RegularExpressions.Regex.Match(s, @"^[ \t\n\r\f\v]*([+-]?\d+)");
        if (!m.Success) return 0;
        return decimal.TryParse(m.Groups[1].Value, out var v) ? (int)Math.Clamp(v, int.MinValue, int.MaxValue) : m.Groups[1].Value.StartsWith('-') ? int.MinValue : int.MaxValue;
    }

    ApiResult<DisguiseResult> IUnitApi.Disguise(CallContext ctx, int classId)
    {
        if (classId <= 0) // a class from FindDisguise (a monster, an NPC sprite, or an NPC's class)
            return Denied(ctx, "Unit.Disguise") ? ResultCode.NotPermitted : ResultCode.InvalidArgument;
        return OnSubject(ctx, "Unit.Disguise", (p, map) =>
        {
            if (Disguise.Riding(p)) return ApiResult<DisguiseResult>.Success(DisguiseResult.Mounted);
            if (Disguise.Transformed(p, _world.Data)) return ApiResult<DisguiseResult>.Success(DisguiseResult.Transformed);
            Disguise.Set(map, p, classId, _world.Data);
            return ApiResult<DisguiseResult>.Success(DisguiseResult.Done);
        }, DisguiseResult.Done);
    }

    // Ported from rathena src/map/script.cpp:15117-15132 and src/map/atcommand.cpp:5778-5925 (commit 1c33058), GPL-3.0
    ApiResult<bool> IUnitApi.SetDisguise(CallContext ctx, int classId, bool skipMounted)
    {
        if (classId != 0 && !Disguise.IsClass(_world.Data, classId))
            return Denied(ctx, "Unit.SetDisguise") ? ResultCode.NotPermitted : ResultCode.InvalidArgument;
        return OnSubject(ctx, "Unit.SetDisguise", (p, map) =>
        {
            if (classId == 0 && p.Disguise == 0) return ApiResult<bool>.Success(false); // if (pl_sd->disguise)
            if (classId != 0 && skipMounted && Disguise.Riding(p)) return ApiResult<bool>.Success(false); // !pc_isriding(pl_sd)
            Disguise.Set(map, p, classId, _world.Data);
            return ApiResult<bool>.Success(true);
        }, true);
    }

    ApiResult<bool> IUnitApi.Undisguise(CallContext ctx) =>
        OnSubject(ctx, "Unit.Undisguise", (p, map) =>
        {
            if (p.Disguise == 0) return ApiResult<bool>.Success(false);
            Disguise.Set(map, p, 0, _world.Data);
            return ApiResult<bool>.Success(true);
        }, true);
}
