// Ported from rathena src/map/script.cpp:21322-21353 (BUILDIN_FUNC(bg_create)) (commit 1c33058), GPL-3.0.
// Game API Battleground.Create (bg_create).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_create("&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;{,"&lt;On Quit Event&gt;","&lt;On Death Event&gt;"}) -&gt; &lt;bg id&gt;</summary>
public sealed class Bg_create : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_create"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var map = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var quit = "";
        var death = "";
        if (st.HasData(5)) { quit = st.GetLatin1(5); Donpcevent.CheckEvent(st, quit); } // Logout Event
        if (st.HasData(6)) { death = st.GetLatin1(6); Donpcevent.CheckEvent(st, death); } // Die Event
        var r = h.Api!.Battleground.Create(NpcCommand.Ctx(st), map, x, y, quit, death);
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}
