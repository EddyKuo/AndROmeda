// Ported from rathena src/map/script.cpp:10647-10661 (BUILDIN_FUNC(setcart)) (commit 1c33058), GPL-3.0.
// pc_setcart goes through Game API Market.SetCart (Core/Items/Cart.cs).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>setcart {&lt;type&gt;{,&lt;char_id&gt;}};</summary>
public sealed class Setcart : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setcart"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_setcart", out var rid)) return false;
        var type = st.GetOptNum(2, 1);
        if (CommandApi.Api(st) is not { } api) return false;
        api.Market.SetCart(CommandApi.Context(st, rid), type); // pc_setcart's own failures are silent
        return true;
    }
}
