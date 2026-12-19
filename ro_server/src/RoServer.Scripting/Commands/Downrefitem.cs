// Ported from rathena src/map/script.cpp:9836-9876 (BUILDIN_FUNC(downrefitem)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>downrefitem &lt;equipment slot&gt;{,&lt;count&gt;{,&lt;char_id&gt;}};</summary>
public sealed class Downrefitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["downrefitem"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 4, "buildin_downrefitem", out var rid))
        {
            st.PushInt(-1);
            return false;
        }
        var pos = st.GetNum(2);
        var down = st.GetOptNum(3, 1);
        if (CommandApi.Api(st) is not { } api) { st.PushInt(-1); return false; }
        if (api.Market.RefineDowngrade(CommandApi.Context(st, rid), pos, down) is { Ok: true } r)
        {
            st.PushInt(r.Value);
            return true;
        }
        st.Vm.Host.Log($"buildin_downrefitem: No item equipped at pos {pos} (CID={rid}).");
        st.PushInt(-1);
        return false;
    }
}
