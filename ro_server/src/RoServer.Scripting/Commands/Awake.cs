// Ported from rathena src/map/script.cpp:20436-20477 (BUILDIN_FUNC(awake)) (commit 1c33058), GPL-3.0.
// The sleeping scripts: Runtime/NpcRuntime.cs Awake.
// Deliberate deviation (2026-12-11, orchestrator): rathena runs each woken script inline inside awake
// (run_script_timer); here the wake-up is queued on the actor the sleep timer would have used and runs right
// after the current job, so a script never runs on another actor's thread. The old timer is cancelled.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>awake "&lt;NPC name&gt;";: ends the sleep / sleep2 of every script the NPC runs.</summary>
public sealed class Awake : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["awake"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var npcId = h.FindNpc(name);
        if (npcId == 0)
        {
            h.Log($"buildin_awake: NPC \"{name}\" not found");
            return false;
        }
        (h as NpcRuntime)?.Awake(npcId);
        return true;
    }
}
