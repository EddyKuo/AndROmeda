// Ported from rathena src/map/script.cpp:11615-11626 (BUILDIN_FUNC(donpcevent)) and 7050-7056 (check_event)
// (commit 1c33058), GPL-3.0. npc_event_do runs the label on the NPC event actor right after the current command
// (NpcRuntime.DoEvent).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>donpcevent "&lt;NPC object name&gt;::&lt;event label&gt;";</summary>
public sealed class Donpcevent : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["donpcevent"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var ev = st.GetLatin1(2);
        CheckEvent(st, ev);
        if (rt.DoEvent(ev) == 0)
        {
            var name = rt.Npc(st.Oid)?.Name ?? "Unknown";
            rt.Log($"NPCEvent '{ev}' not found! (source: {name})");
            st.PushInt(0);
        }
        else st.PushInt(1);
        return true;
    }

    /// <summary>check_event (script.cpp:617-624): a warning for a non-empty label without "::On" (case ignored).</summary>
    internal static void CheckEvent(ScriptState st, string ev)
    {
        if (ev.Length > 0 && !ev.Contains("::On", StringComparison.OrdinalIgnoreCase))
            st.Vm.Host.Log($"NPC event parameter deprecated! Please use 'NPCNAME::OnEVENT' instead of '{ev}'.");
    }
}
