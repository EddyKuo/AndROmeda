// Ported from rathena src/map/script.cpp:9082-9093 (BUILDIN_FUNC(getguildname)) (commit 1c33058), GPL-3.0.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getguildname(&lt;guild id&gt;): the guild's name, "null" when the server does not hold the guild.</summary>
public sealed class Getguildname : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getguildname"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (h.Api!.Guild.Get(NpcCommand.Ctx(st), st.GetNum(2)) is { Ok: true, Value: { } g })
            st.PushStr(Encoding.Latin1.GetBytes(g.Name));
        else
            st.PushConstStr("null"u8.ToArray());
        return true;
    }
}
