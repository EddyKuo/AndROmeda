// Ported from rathena src/map/script.cpp:14408-14419 (BUILDIN_FUNC(marriage)) (commit 1c33058), GPL-3.0.
// map_nick2sd + pc_marriage go through Game API Family.Marry.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>marriage("&lt;partner name&gt;"): 1 when the attached player and the partner got married.</summary>
public sealed class Marriage : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["marriage"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        if (st.Rid == 0 || !h.IsAttached(st.Rid))
        {
            st.PushInt(0);
            return true;
        }
        st.PushInt(h.Api!.Family.Marry(new CallContext(Caller.Npc(st.Oid), st.Rid), name).Ok ? 1 : 0);
        return true;
    }
}
