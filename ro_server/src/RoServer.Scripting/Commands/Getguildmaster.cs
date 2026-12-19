// Ported from rathena src/map/script.cpp:9099-9110 (BUILDIN_FUNC(getguildmaster)) (commit 1c33058), GPL-3.0.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getguildmaster(&lt;guild id&gt;): the name of member[0] (the guild master), "null" for an unknown guild.</summary>
public sealed class Getguildmaster : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getguildmaster"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (h.Api!.Guild.Members(NpcCommand.Ctx(st), st.GetNum(2)) is { Ok: true, Value: { Count: > 0 } members })
            st.PushStr(Encoding.Latin1.GetBytes(members[0].Name));
        else
            st.PushConstStr("null"u8.ToArray());
        return true;
    }
}
