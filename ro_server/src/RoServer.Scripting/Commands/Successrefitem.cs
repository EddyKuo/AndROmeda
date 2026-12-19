// Ported from rathena src/map/script.cpp:9728-9797 (BUILDIN_FUNC(successrefitem)) (commit 1c33058), GPL-3.0.
// The refine, the client packets and the re-equip are Game API Market.RefineSuccess (Core/Items/Refine.cs).
// The fame points for one's own forged weapon are given in Core/Items/Refine.cs.
// Left out: item logs.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>successrefitem &lt;equipment slot&gt;{,&lt;count&gt;{,&lt;char_id&gt;}};</summary>
public sealed class Successrefitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["successrefitem"];

    public bool Run(ScriptState st)
    {
        var pos = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 4, "buildin_successrefitem", out var rid))
        {
            st.PushInt(-1);
            return false;
        }
        var up = st.GetOptNum(3, 1);
        if (CommandApi.Api(st) is not { } api) { st.PushInt(-1); return false; }
        if (api.Market.RefineSuccess(CommandApi.Context(st, rid), pos, up) is { Ok: true } r)
        {
            st.PushInt(r.Value);
            return true;
        }
        st.Vm.Host.Log($"buildin_successrefitem: No item equipped at pos {pos} (CID={rid}).");
        st.PushInt(-1);
        return false;
    }
}
