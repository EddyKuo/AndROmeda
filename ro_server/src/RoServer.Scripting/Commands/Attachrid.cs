// Ported from rathena src/map/script.cpp:13507-13530 (BUILDIN_FUNC(attachrid)) (commit 1c33058), GPL-3.0.
// The argument is an account id (map_id2sd); the runtime attaches the character (NpcRuntime.AttachRid).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>attachrid(&lt;account ID&gt;{,&lt;force&gt;})</summary>
public sealed class Attachrid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["attachrid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var rid = st.GetNum(2);
        var force = !st.HasData(3) || st.GetNum(3) != 0;
        var cid = rt.CharOfAccount(rid);
        st.PushInt(cid != 0 && rt.AttachRid(st, cid, force) ? 1 : 0);
        return true;
    }
}
