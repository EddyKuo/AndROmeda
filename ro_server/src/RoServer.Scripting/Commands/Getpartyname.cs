// Ported from rathena src/map/script.cpp:8946-8963 (BUILDIN_FUNC(getpartyname)) (commit 1c33058), GPL-3.0.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getpartyname(&lt;party id&gt;): the party's name, "null" when the server does not hold the party.</summary>
public sealed class Getpartyname : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getpartyname"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (h.Api!.Social.Get(NpcCommand.Ctx(st), st.GetNum(2)) is { Ok: true, Value: { } p })
            st.PushStr(Encoding.Latin1.GetBytes(p.Name));
        else
            st.PushConstStr("null"u8.ToArray());
        return true;
    }
}
