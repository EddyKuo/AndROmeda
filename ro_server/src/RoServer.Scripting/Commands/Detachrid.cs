// Ported from rathena src/map/script.cpp:13535-13539 (BUILDIN_FUNC(detachrid)) and 13343-13350 (script_detach_rid)
// (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>detachrid;</summary>
public sealed class Detachrid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["detachrid"];

    public bool Run(ScriptState st)
    {
        if (st.Vm.Host is NpcRuntime rt) rt.DetachRid(st);
        else st.Rid = 0;
        return true;
    }
}
