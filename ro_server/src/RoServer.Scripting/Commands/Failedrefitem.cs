// Ported from rathena src/map/script.cpp:9802-9831 (BUILDIN_FUNC(failedrefitem)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>failedrefitem &lt;equipment slot&gt;{,&lt;char_id&gt;};</summary>
public sealed class Failedrefitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["failedrefitem"];

    public bool Run(ScriptState st)
    {
        var pos = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_failedrefitem", out var rid))
        {
            st.PushInt(0);
            return false;
        }
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return false; }
        if (api.Market.RefineFail(CommandApi.Context(st, rid), pos).Ok)
        {
            st.PushInt(1);
            return true;
        }
        st.Vm.Host.Log($"buildin_failedrefitem: No item equipped at pos {pos} (CID={rid}).");
        st.PushInt(0);
        return false;
    }
}
