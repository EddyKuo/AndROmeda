// Ported from rathena src/map/script.cpp:26918-26935 (BUILDIN_FUNC(getitempos)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getitempos(): where the item whose script runs is worn (EQP_*), as an accessory that asks for its hand.</summary>
public sealed class Getitempos : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getitempos"];

    public bool Run(ScriptState st)
    {
        if (st.Vm.Host is not IItemScriptHost { Item.HasEquip: true } h)
        {
            st.Vm.Host.Log("buildin_getitempos: Invalid usage detected. This command should only be used inside item scripts.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(h.Item.EquipPos);
        return true;
    }
}
