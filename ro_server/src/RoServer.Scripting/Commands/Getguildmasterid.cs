// Ported from rathena src/map/script.cpp:9112-9123 (BUILDIN_FUNC(getguildmasterid)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getguildmasterid(&lt;guild id&gt;): the char id of member[0] (the guild master), 0 for an unknown guild.</summary>
public sealed class Getguildmasterid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getguildmasterid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        st.PushInt(h.Api!.Guild.Get(NpcCommand.Ctx(st), st.GetNum(2)) is { Ok: true, Value: { } g } ? g.MasterCharId : 0);
        return true;
    }
}
