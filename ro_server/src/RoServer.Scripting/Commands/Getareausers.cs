// Ported from rathena src/map/script.cpp:12160-12188 (buildin_getareausers_sub, BUILDIN_FUNC(getareausers)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getareausers("&lt;map name&gt;",&lt;x1&gt;,&lt;y1&gt;,&lt;x2&gt;,&lt;y2&gt;)</summary>
public sealed class Getareausers : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getareausers"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        // int16 m, x0, y0, x1, y1
        // counted on the map's queue; the script waits for it instead of blocking this actor (PRD §5.12)
        var task = h.Api!.World.UsersInAreaAsync(NpcCommand.Ctx(st), st.GetLatin1(2),
            (short)st.GetNum(3), (short)st.GetNum(4), (short)st.GetNum(5), (short)st.GetNum(6));
        return NpcCommand.Wait(st, h, task, r =>
        {
            st.PushInt(r.Ok ? r.Value : -1);
            return true;
        });
    }
}
