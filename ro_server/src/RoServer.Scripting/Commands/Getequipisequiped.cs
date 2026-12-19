// Ported from rathena src/map/script.cpp:9511-9530 (BUILDIN_FUNC(getequipisequiped)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getequipisequiped(&lt;equipment slot&gt;{,&lt;char_id&gt;})</summary>
public sealed class Getequipisequiped : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequipisequiped"];

    public bool Run(ScriptState st)
    {
        var num = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getequipisequiped", out var rid)) return false;
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return false; }
        st.PushInt(api.Market.GetEquip(CommandApi.Context(st, rid), num) is { Ok: true } ? 1 : 0);
        return true;
    }
}
