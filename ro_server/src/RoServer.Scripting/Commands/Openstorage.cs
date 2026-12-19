// Ported from rathena src/map/script.cpp:10959-10968 (BUILDIN_FUNC(openstorage)) (commit 1c33058), GPL-3.0.
// storage_storageopen goes through Game API Storage.Open.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>openstorage;</summary>
public sealed class Openstorage : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["openstorage"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.Rid2Sd(st, "buildin_openstorage")) return true; // script_rid2sd failing returns SCRIPT_CMD_SUCCESS
        h.Api!.Storage.Open(new CallContext(Caller.Npc(st.Oid), st.Rid));
        return true;
    }
}
