// Ported from rathena src/map/script.cpp:11540-11592 (BUILDIN_FUNC(clone)) (commit 1c33058), GPL-3.0.
// mob_clone_spawn is Game API Monster.Clone (Core/Units/MobClones.cs); the master is given as a character id and the
// API turns it into that character's unit id (map_charid2sd(master_id)->id), 0 when not online.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>clone "&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;,"&lt;event&gt;",&lt;char id&gt;{,&lt;master_id&gt;{,&lt;mode&gt;{,&lt;flag&gt;,&lt;duration&gt;}}}: the clone's unit id, 0 on failure.</summary>
public sealed class Clone : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["clone"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var ev = st.GetLatin1(5);
        var charId = st.GetNum(6);
        var masterId = st.GetOptNum(7);
        var mode = st.GetOptNum(8);
        var flag = st.GetOptNum(9);
        var duration = st.GetOptNum(10);
        Donpcevent.CheckEvent(st, ev);
        // map_mapname2mapid < 0: nothing is pushed (the command returns without a value)
        if (h.Api!.World.GetMap(NpcCommand.Ctx(st), mapname) is not { Ok: true }) return true;
        var r = h.Api.Monster.Clone(NpcCommand.Ctx(st),
            new MonsterClone(mapname, x, y, charId, ev, masterId, mode, flag, (int)Math.Min(1000L * (uint)duration, int.MaxValue)));
        st.PushInt(r.Ok ? r.Value : 0); // Return ID of newly crafted clone, else 0 (Failed to create clone.)
        return true;
    }
}
