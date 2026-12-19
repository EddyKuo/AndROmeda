// Ported from rathena src/map/script.cpp:9568-9587 (BUILDIN_FUNC(getequiprefinerycnt)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getequiprefinerycnt(&lt;equipment slot&gt;{,&lt;char_id&gt;})</summary>
public sealed class Getequiprefinerycnt : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequiprefinerycnt"];

    public bool Run(ScriptState st)
    {
        var num = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getequiprefinerycnt", out var rid))
        {
            st.PushInt(0);
            return false;
        }
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return false; }
        st.PushInt(api.Market.GetEquip(CommandApi.Context(st, rid), num) is { Ok: true, Value: { } e } ? e.Refine : 0);
        return true;
    }
}
