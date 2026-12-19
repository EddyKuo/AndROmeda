// Ported from rathena src/map/script.cpp:24370-24402 (BUILDIN_FUNC(showscript)), 9944-10027 (BUILDIN_FUNC(statusup),
// statusup2, traitstatusup, traitstatusup2) and 24967-25000 (BUILDIN_FUNC(needed_status_point), needed_trait_point)
// (commit 1c33058), GPL-3.0. clif_showscript and pc_statusup* are Core's (ScriptUnits.ShowScript, Status/StatPoints.cs,
// Status/ScriptStats.cs), through Game API Unit.ShowScript / StatusUp / NeededStatusPoints.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>showscript "&lt;message&gt;"{,&lt;GID&gt;{,&lt;send_target&gt;}};</summary>
public sealed class Showscript : IScriptCommand
{
    private const int Area = 2;

    public IReadOnlyList<string> Names { get; } = ["showscript"];

    public bool Run(ScriptState st)
    {
        var msg = st.GetStr(2);
        int id;
        if (st.HasData(3)) id = st.GetNum(3);
        else id = st.Rid != 0 && st.Vm.Host.IsAttached(st.Rid) ? UnitCommand.Rid2Bl(st, 99) : st.Oid;
        var target = st.GetOptNum(4, Area);
        if (NpcCommand.Host(st) is not { Api: { } api } || id == 0)
        {
            st.Vm.Host.Log($"buildin_showscript: Script not attached. (id={id}, rid={st.Rid}, oid={st.Oid})");
            st.PushInt(0);
            return false;
        }
        var r = api.Unit.ShowScript(NpcCommand.Ctx(st), id, new TextBytes(msg), target);
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_showscript: Script not attached. (id={id}, rid={st.Rid}, oid={st.Oid})");
            st.PushInt(0);
            return false;
        }
        if (r.Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log("script: showscript: self can't be used for non-players objects.");
            return false;
        }
        st.PushInt(1);
        return true;
    }
}

/// <summary>statusup &lt;stat&gt;{,&lt;char_id&gt;}; statusup2 &lt;stat&gt;,&lt;amount&gt;{,&lt;char_id&gt;}; and the trait forms.</summary>
public sealed class Statusup : IScriptCommand
{
    private const int SpPow = 219, SpCrt = 224;

    public IReadOnlyList<string> Names { get; } = ["statusup", "statusup2", "traitstatusup", "traitstatusup2"];

    public bool Run(ScriptState st)
    {
        var name = st.FuncName;
        var two = name.EndsWith('2');
        var trait = name.StartsWith("trait", StringComparison.Ordinal);
        if (!st.Vm.CharId2Sd(st, two ? 4 : 3, "buildin_" + name, out var cid) || CommandApi.Api(st) is not { } api) return false;
        var type = st.GetNum(2);
        if (trait && type is < SpPow or > SpCrt)
        {
            st.Vm.Host.Log($"buildin_{name}: Unknown trait type {type}");
            return false;
        }
        api.Unit.StatusUp(CommandApi.Context(st, cid), type, two ? st.GetNum(3) : 1, !two);
        return true;
    }
}

/// <summary>needed_status_point(&lt;type&gt;,&lt;val&gt;{,&lt;char id&gt;}) and needed_trait_point.</summary>
public sealed class NeededStatusPoint : IScriptCommand
{
    private const int SpPow = 219, SpCrt = 224;

    public IReadOnlyList<string> Names { get; } = ["needed_status_point", "needed_trait_point"];

    public bool Run(ScriptState st)
    {
        var name = st.FuncName;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_" + name, out var cid) || CommandApi.Api(st) is not { } api) return false;
        var type = st.GetNum(2);
        if (name == "needed_trait_point" && type is < SpPow or > SpCrt)
        {
            st.Vm.Host.Log($"buildin_needed_trait_point: Unknown trait type {type}");
            return false;
        }
        var r = api.Unit.NeededStatusPoints(CommandApi.Context(st, cid), type, st.GetNum(3));
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}
