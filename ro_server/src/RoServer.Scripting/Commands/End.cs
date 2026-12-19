// Ported from rathena src/map/script.cpp:10495-10521 (BUILDIN_FUNC(end)) (commit 1c33058), GPL-3.0.
// A dynamic NPC notes the interaction (script.cpp:10503-10507). sd->state.callshop is NpcDialog.CallShop (set by callshop).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>end;</summary>
public sealed class End : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["end"];

    public bool Run(ScriptState st)
    {
        st.State = ScriptRunState.End;
        if (st.Vm.Host is INpcScriptHost nh) nh.NpcInteracted(st.Oid); // nd->dynamicnpc.last_interaction = gettick()
        // if (st->mes_active) st->mes_active = 0; if (sd) clif_scriptclose(*sd, st->oid) "If a menu/select/prompt is
        // active, close it." sd is map_id2sd(st->rid): only a script with a player attached sends it.
        if (st.Rid != 0 && st.Vm.Host is INpcScriptHost { Api: not null } h && h.Dialog(st) is { } d)
        {
            d.MesActive = false;
            if (!d.CallShop) NpcCommand.ScriptClose(h, d);
            else d.CallShop = false;
        }
        return true;
    }
}
