// Ported from rathena src/map/script.cpp:21490-21533 (BUILDIN_FUNC(bg_getareausers), BUILDIN_FUNC(bg_updatescore)) (commit 1c33058), GPL-3.0.
// Game API Battleground.AreaUsers / UpdateScore.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_getareausers(&lt;battle group&gt;,"&lt;map name&gt;",&lt;x0&gt;,&lt;y0&gt;,&lt;x1&gt;,&lt;y1&gt;) -&gt; &lt;count&gt;</summary>
public sealed class Bg_getareausers : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_getareausers"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var bgId = st.GetNum(2);
        var map = st.GetLatin1(3);
        var r = h.Api!.Battleground.AreaUsers(NpcCommand.Ctx(st), bgId, map, (short)st.GetNum(4), (short)st.GetNum(5), (short)st.GetNum(6), (short)st.GetNum(7));
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>bg_updatescore "&lt;map name&gt;",&lt;Guillaume score&gt;,&lt;Croix score&gt;;</summary>
public sealed class Bg_updatescore : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_updatescore"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Battleground.UpdateScore(NpcCommand.Ctx(st), st.GetLatin1(2), st.GetNum(3), st.GetNum(4));
        return true;
    }
}
