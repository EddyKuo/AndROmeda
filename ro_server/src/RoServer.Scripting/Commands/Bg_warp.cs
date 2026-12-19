// Ported from rathena src/map/script.cpp:21416-21429 (BUILDIN_FUNC(bg_warp)) (commit 1c33058), GPL-3.0.
// Game API Battleground.Warp (bg_team_warp).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_warp &lt;battle group&gt;,"&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;;</summary>
public sealed class Bg_warp : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_warp"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var bgId = st.GetNum(2);
        var map = st.GetLatin1(3);
        h.Api!.Battleground.Warp(NpcCommand.Ctx(st), bgId, map, st.GetNum(4), st.GetNum(5)); // NotFound: Invalid Map
        return true;
    }
}
