// Ported from rathena src/map/script.cpp:21403-21414 (BUILDIN_FUNC(bg_team_setxy)) (commit 1c33058), GPL-3.0.
// Game API Battleground.SetRespawn.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_team_setxy &lt;battle group&gt;,&lt;x&gt;,&lt;y&gt;;</summary>
public sealed class Bg_team_setxy : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_team_setxy"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Battleground.SetRespawn(NpcCommand.Ctx(st), st.GetNum(2), st.GetNum(3), st.GetNum(4));
        return true;
    }
}
