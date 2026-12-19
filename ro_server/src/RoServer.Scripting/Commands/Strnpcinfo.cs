// Ported from rathena src/map/script.cpp:9248-9298 (BUILDIN_FUNC(strnpcinfo)) (commit 1c33058), GPL-3.0.
// Left out: type 5 (the NPC file path) returns "" (NpcInfo has no path).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>strnpcinfo(&lt;type&gt;{,&lt;npc id&gt;})</summary>
public sealed class Strnpcinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["strnpcinfo"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var id = st.GetOptNum(3, st.Oid);
        if (id == 0 || h.Api!.Npc.Get(NpcCommand.Ctx(st), id) is not { Ok: true, Value: { } nd })
        {
            st.PushConstStr([]);
            return true;
        }
        var name = nd.Name.Bytes;
        var nul = Array.IndexOf(name, (byte)0);
        if (nul >= 0) name = name[..nul];
        var hash = Array.IndexOf(name, (byte)'#');
        byte[]? result = st.GetNum(2) switch
        {
            0 => name, // display name
            1 => hash >= 0 ? name[..hash] : name, // visible part of display name
            2 => hash >= 0 ? name[(hash + 1)..] : null, // # fragment
            3 => CType.Bytes(nd.ExName), // unique name
            4 => nd.Map is null ? null : CType.Bytes(nd.Map), // map name
            _ => null,
        };
        if (result is not null) st.PushStr(result);
        else st.PushConstStr([]);
        return true;
    }
}
