// Ported from rathena src/map/script.cpp:26997-27033 (BUILDIN_FUNC(laphine_upgrade)) (commit 1c33058), GPL-3.0.
// The used-item, already-open and laphine_upgrade_db checks run in Game API ItemUi.OpenLaphineUpgrade.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>laphine_upgrade;</summary>
public sealed class Laphine_upgrade : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["laphine_upgrade"];

    public bool Run(ScriptState st)
    {
        const string func = "buildin_laphine_upgrade";
        if (!st.Vm.Rid2Sd(st, func)) return false;
        if (CommandApi.Api(st) is not { } api) return false;
        var r = api.ItemUi.OpenLaphineUpgrade(CommandApi.Context(st, st.Rid));
        switch (r.Code)
        {
            case ResultCode.Ok: return true;
            case ResultCode.InvalidArgument: st.Vm.Host.Log($"{func}: Called outside of an item script without item id, or from an item that is not consumed delayed."); return false;
            case ResultCode.Unavailable: st.Vm.Host.Log($"{func}: Laphine Upgrade window was already open."); return false;
            case ResultCode.NotFound: st.Vm.Host.Log($"{func}: not a valid Laphine Upgrade item."); return false;
            default: st.Vm.Host.Log($"{func}: {r.Code}"); return false;
        }
    }
}
