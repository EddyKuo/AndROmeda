// Ported from rathena src/map/script.cpp:25038-25090 (BUILDIN_FUNC(getguildalliance)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getguildalliance(&lt;guild id1&gt;,&lt;guild id2&gt;): -2 / -1 unknown guild, 0 none, 1 allies, 2 antagonists.</summary>
public sealed class Getguildalliance : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getguildalliance"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var g1 = st.GetNum(2);
        var g2 = st.GetNum(3);
        var r = h.Api!.Guild.Alliance(NpcCommand.Ctx(st), g1, g2);
        var v = r.Ok ? r.Value : 0;
        st.PushInt(v);
        if (v == -2) { h.Log($"buildin_getguildalliance: Requesting non-existent GuildID1 '{g1}'."); return false; }
        if (v == -1) { h.Log($"buildin_getguildalliance: Requesting non-existent GuildID2 '{g2}'."); return false; }
        return true;
    }
}
