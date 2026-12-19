// Ported from rathena src/map/script.cpp:11630-11648 (BUILDIN_FUNC(cmdothernpc)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>cmdothernpc "&lt;npc name&gt;","&lt;command&gt;";</summary>
public sealed class Cmdothernpc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["cmdothernpc"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var ev = $"{st.GetLatin1(2)}::OnCommand{st.GetLatin1(3)}"; // script_config.oncommand_event_name
        if (ev.Length >= NpcRuntime.EventNameLength) ev = ev[..(NpcRuntime.EventNameLength - 1)];
        Donpcevent.CheckEvent(st, ev);
        if (rt.DoEvent(ev) > 0) st.PushInt(1);
        else
        {
            rt.Log($"NPCEvent '{ev}' not found! (source: {rt.Npc(st.Oid)?.Name ?? "Unknown"})");
            st.PushInt(0);
        }
        return true;
    }
}
