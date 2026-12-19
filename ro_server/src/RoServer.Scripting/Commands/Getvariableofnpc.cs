// Ported from rathena src/map/script.cpp:20483-20524 (BUILDIN_FUNC(getvariableofnpc)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getvariableofnpc(&lt;variable&gt;,"&lt;npc name&gt;"): another NPC's . variable, as a reference.</summary>
public sealed class Getvariableofnpc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getvariableofnpc"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            // Not a reference (aka varaible name)
            st.Vm.Fail(st, "buildin_getvariableofnpc: not a variable");
            st.PushNil();
            return false;
        }
        var name = st.RefName(data);
        if (name.Length == 0 || name[0] != '.' || (name.Length > 1 && name[1] == '@'))
        {
            // not a npc variable
            st.Vm.Fail(st, "buildin_getvariableofnpc: invalid scope (not npc variable)");
            st.PushNil();
            return false;
        }
        var npcName = st.GetLatin1(3);
        var rt = NpcCommand.Runtime(st);
        if (rt?.Npc(rt.FindNpc(npcName)) is not { } nd)
        {
            // NPC not found or has no script
            st.Vm.Fail(st, $"buildin_getvariableofnpc: can't find npc {npcName}");
            st.PushNil();
            return false;
        }
        st.Stack.Push(COp.C_NAME, data.Num, nd.Code.Local);
        return true;
    }
}
