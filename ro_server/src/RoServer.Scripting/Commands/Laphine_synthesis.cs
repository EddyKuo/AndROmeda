// Ported from rathena src/map/script.cpp:26937-26995 (BUILDIN_FUNC(laphine_synthesis)) (commit 1c33058), GPL-3.0.
// The used-item, already-open and laphine_synthesis_db checks run in Game API ItemUi.OpenLaphineSynthesis.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>laphine_synthesis {&lt;item id&gt;|"&lt;item name&gt;"};</summary>
public sealed class Laphine_synthesis : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["laphine_synthesis"];

    public bool Run(ScriptState st)
    {
        const string func = "buildin_laphine_synthesis";
        if (!st.Vm.Rid2Sd(st, func)) return false;
        if (CommandApi.Api(st) is not { } api) return false;
        var ctx = CommandApi.Context(st, st.Rid);
        if (ItemUiCommand.ItemArg(st, api, ctx, 2, func) is not { } itemId) return false;
        var r = api.ItemUi.OpenLaphineSynthesis(ctx, itemId);
        switch (r.Code)
        {
            case ResultCode.Ok: return true;
            case ResultCode.InvalidArgument: st.Vm.Host.Log($"{func}: Called outside of an item script without item id, or from an item that is not consumed delayed."); return false;
            case ResultCode.Unavailable: st.Vm.Host.Log($"{func}: Laphine Synthesis window was already open."); return false;
            case ResultCode.NotFound: st.Vm.Host.Log($"{func}: {itemId} is not a valid Laphine Synthesis item."); return false;
            default: st.Vm.Host.Log($"{func}: {r.Code}"); return false;
        }
    }
}
