// Ported from rathena src/map/script.cpp:16903-16916 (BUILDIN_FUNC(getrefine)) (commit 1c33058), GPL-3.0.
// current_equip_item_index is the item whose script runs (IItemScriptHost.Item).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getrefine()</summary>
public sealed class Getrefine : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getrefine"];

    public bool Run(ScriptState st)
    {
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid))
        {
            st.PushInt(0);
            return true;
        }
        if (st.Vm.Host is not IItemScriptHost { Item.HasEquip: true } h)
        {
            st.PushInt(0); // current_equip_item_index == -1
            return false;
        }
        st.PushInt(h.Item.Refine);
        return true;
    }
}
