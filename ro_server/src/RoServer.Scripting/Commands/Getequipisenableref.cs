// Ported from rathena src/map/script.cpp:9539-9561 (BUILDIN_FUNC(getequipisenableref)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getequipisenableref(&lt;equipment slot&gt;{,&lt;char_id&gt;})</summary>
public sealed class Getequipisenableref : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequipisenableref"];

    public bool Run(ScriptState st)
    {
        var num = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getequipisenableref", out var rid))
        {
            st.PushInt(0);
            return false;
        }
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return false; }
        // worn, not no_refine and not a rental
        st.PushInt(api.Market.GetEquip(CommandApi.Context(st, rid), num) is { Ok: true, Value.Refineable: true } ? 1 : 0);
        return true;
    }
}
