// Ported from rathena src/map/script.cpp:13543-13551 (BUILDIN_FUNC(isloggedin)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>isloggedin(&lt;account id&gt;{,&lt;char id&gt;})</summary>
public sealed class Isloggedin : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["isloggedin"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var cid = rt.CharOfAccount(st.GetNum(2)); // map_id2sd(account id)
        if (st.HasData(3) && cid != 0 && cid != st.GetNum(3)) cid = 0;
        st.PushInt(cid != 0 ? 1 : 0);
        return true;
    }
}
