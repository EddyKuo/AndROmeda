// Ported from rathena src/map/script.cpp:9684-9721 (BUILDIN_FUNC(getequippercentrefinery)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getequippercentrefinery(&lt;equipment slot&gt;{,&lt;enriched&gt;,&lt;char_id&gt;})</summary>
public sealed class Getequippercentrefinery : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequippercentrefinery"];

    public bool Run(ScriptState st)
    {
        var num = st.GetNum(2);
        var enriched = st.HasData(3) && st.GetNum(3) != 0;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_getequippercentrefinery", out var rid))
        {
            st.PushInt(0);
            return false;
        }
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return false; }
        st.PushInt(api.Market.RefineChance(CommandApi.Context(st, rid), num, enriched) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
