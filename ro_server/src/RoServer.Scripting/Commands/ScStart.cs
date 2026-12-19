// The status change commands for NPC and item scripts. Ported from rathena src/map/script.cpp:12401-12466
// (BUILDIN_FUNC(sc_start)), 12471-12519 (BUILDIN_FUNC(sc_end)), 12525-12547 (BUILDIN_FUNC(sc_end_class)) and
// BUILDIN_FUNC(montransform) (commit 1c33058), GPL-3.0. The rules are the server's (Game API Skill.StartStatus for the
// attached player, Unit.StartStatus / Unit.EndStatus for a unit id, Unit.EndClassStatuses, Unit.Transform).
// Left out: potion_flag (thrown potions: half duration on the potion target, val4 1).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>What sc_start / sc_end do in both kinds of script; ItemScStart and the NPC commands call it.</summary>
public static class StatusCommand
{
    /// <summary>SCSTART_NOAVOID / SCSTART_NOTICKDEF (status.hpp:3169-3170).</summary>
    public const int ScStartNoAvoid = 0x01, ScStartNoTickDef = 0x02;

    /// <summary>
    /// sc_start / sc_start2 / sc_start4: defaultFlag is SCSTART_NOTICKDEF for the item scripts' fake NPC, else
    /// SCSTART_NOAVOID.
    /// </summary>
    public static bool Start(ScriptState st, int defaultFlag)
    {
        var startType = st.FuncName.Contains('4') ? 4 : st.FuncName.Contains('2') ? 2 : 1;
        var type = st.GetNum(2);
        var tick = st.GetNum(3);
        var val1 = st.GetNum(4);
        var flag = st.HasData(5 + startType) ? st.GetNum(5 + startType) : defaultFlag;
        var rate = st.HasData(4 + startType) ? Math.Min(st.GetNum(4 + startType), 10000) : 10000;
        int val2 = 0, val3 = 0, val4 = 0;
        if (startType >= 2) val2 = st.GetNum(5);
        if (startType == 4) { val3 = st.GetNum(6); val4 = st.GetNum(7); }
        if (CommandApi.Api(st) is not { } api) return true;
        ApiResult<bool> r;
        if (st.HasData(6 + startType) || st.RidIsUnit)
        {
            // script_rid2bl: the unit given, or the monster attached by OnTouchNPC (map_id2bl(st->rid))
            var unitId = st.HasData(6 + startType) ? st.GetNum(6 + startType) : st.Rid;
            r = api.Unit.StartStatus(st.Vm.Host.Context(st), unitId, type, tick, val1, val2, val3, val4, rate, flag);
            if (r.Code == ResultCode.NotFound) return true; // !bl
        }
        else
        {
            if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)) return true; // map_id2bl(st->rid) == nullptr
            r = api.Skill.StartStatus(CommandApi.Context(st, st.Rid), type, tick, val1, val2, val3, val4, rate, flag);
        }
        if (!r.Ok) st.Vm.Host.Log($"buildin_{st.FuncName}: {r.Code}");
        return true;
    }

    /// <summary>sc_end &lt;effect&gt;{,&lt;unit id&gt;}: a negative type clears every status that can be cleared.</summary>
    public static bool End(ScriptState st)
    {
        var type = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) return true;
        int unitId;
        CallContext ctx;
        if (st.HasData(3) || st.RidIsUnit)
        {
            unitId = st.GetOptNum(3, st.Rid); // st->rid of an OnTouchNPC monster: map_id2bl
            ctx = st.Vm.Host.Context(st);
        }
        else
        {
            if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)) return true; // !bl
            unitId = 0;
            ctx = CommandApi.Context(st, st.Rid);
        }
        var r = api.Unit.EndStatus(ctx, unitId, type);
        if (r.Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log($"buildin_sc_end: Unknown status change {type}.");
            return false;
        }
        if (r.Code == ResultCode.Unavailable)
        {
            st.Vm.Host.Log($"buildin_sc_end: Status {type} cannot be cleared.");
            return false;
        }
        return true;
    }
}

/// <summary>sc_start &lt;effect_id&gt;,&lt;duration&gt;,&lt;val1&gt;{,&lt;rate&gt;,&lt;flag&gt;,{&lt;unit_id&gt;}}; (sc_start2 / sc_start4)</summary>
public sealed class ScStart : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sc_start", "sc_start2", "sc_start4"];

    public bool Run(ScriptState st) => StatusCommand.Start(st, StatusCommand.ScStartNoAvoid); // from an NPC: unavoidable
}

/// <summary>sc_end &lt;effect_id&gt;{,&lt;unit_id&gt;};</summary>
public sealed class ScEnd : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sc_end"];

    public bool Run(ScriptState st) => StatusCommand.End(st);
}

/// <summary>sc_end_class {&lt;char_id&gt;{,&lt;job_id&gt;}};</summary>
public sealed class ScEndClass : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sc_end_class"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_sc_end_class", out var cid)) return false;
        if (CommandApi.Api(st) is not { } api) return true;
        var job = st.GetOptNum(3);
        if (api.Unit.EndClassStatuses(CommandApi.Context(st, cid), job).Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log($"buildin_sc_end_class: Invalid job ID '{job}' given.");
            return false;
        }
        return true;
    }
}

/// <summary>transform / active_transform &lt;monster ID&gt;|"&lt;monster name&gt;",&lt;duration&gt;{,&lt;sc type&gt;,&lt;val1&gt;,&lt;val2&gt;,&lt;val3&gt;,&lt;val4&gt;};</summary>
public sealed class Transform : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["transform", "active_transform"];

    public bool Run(ScriptState st)
    {
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid))
        {
            st.Vm.Fail(st, $"buildin_{st.FuncName}: fatal error ! player not attached!");
            return false;
        }
        if (CommandApi.Api(st) is not { } api) return true;
        var ctx = CommandApi.Context(st, st.Rid);
        int mobId;
        string what;
        if (st.IsString(2))
        {
            what = st.GetLatin1(2);
            mobId = api.Monster.Template(ctx, 0, what) is { Ok: true } t ? t.Value!.Id : 0; // mobdb_searchname (the AegisName)
        }
        else
        {
            var id = st.GetNum(2);
            what = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            mobId = api.Monster.Template(ctx, id) is { Ok: true } t ? t.Value!.Id : 0; // mobdb_checkid
        }
        var tick = st.GetNum(3);
        var type = st.GetOptNum(4, -1); // SC_NONE
        if (mobId == 0)
        {
            st.Vm.Host.Log(st.IsString(2) ? $"buildin_montransform: Attempted to use non-existing monster '{what}'."
                : $"buildin_montransform: Attempted to use non-existing monster of ID '{what}'.");
            return false;
        }
        int val1 = st.GetOptNum(5), val2 = st.GetOptNum(6);
        int val3 = st.GetOptNum(7), val4 = st.GetOptNum(8);
        if (tick == 0) return true;
        var r = api.Unit.Transform(ctx, mobId, tick, type, val1, val2, val3, val4, st.FuncName == "active_transform");
        if (!r.Ok)
        {
            st.Vm.Host.Log($"buildin_montransform: {r.Code}");
            return false;
        }
        return true;
    }
}
