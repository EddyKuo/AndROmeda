// Ported from rathena src/map/script.cpp:12146-12158 (BUILDIN_FUNC(getmapusers)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getmapusers("&lt;map name&gt;")</summary>
public sealed class Getmapusers : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getmapusers"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var r = h.Api!.World.GetMap(NpcCommand.Ctx(st), st.GetLatin1(2));
        st.PushInt(r.Ok ? r.Value!.Players : -1); // map_getmapdata(m)->users
        return true;
    }
}
