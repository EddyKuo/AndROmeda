// Ported from rathena src/map/script.cpp:21431-21466 (BUILDIN_FUNC(bg_monster), BUILDIN_FUNC(bg_monster_set_team)) (commit 1c33058), GPL-3.0.
// Game API Battleground.SpawnMonster (mob_spawn_bg) / SetMonsterTeam.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_monster(&lt;battle group&gt;,"&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;,"&lt;name to show&gt;",&lt;mob id&gt;{,"&lt;event label&gt;"}) -&gt; &lt;id&gt;</summary>
public sealed class Bg_monster : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_monster"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var bgId = st.GetNum(2);
        var map = st.GetLatin1(3);
        var x = st.GetNum(4);
        var y = st.GetNum(5);
        var str = st.GetLatin1(6);
        var cls = st.GetNum(7);
        var evt = st.GetOptLatin1(8, "");
        Donpcevent.CheckEvent(st, evt);
        var r = h.Api!.Battleground.SpawnMonster(NpcCommand.Ctx(st), bgId, map, x, y, str, cls, evt);
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>bg_monster_set_team &lt;mob game id&gt;,&lt;battle group&gt;;</summary>
public sealed class Bg_monster_set_team : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_monster_set_team"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Battleground.SetMonsterTeam(NpcCommand.Ctx(st), st.GetNum(2), st.GetNum(3));
        return true;
    }
}
