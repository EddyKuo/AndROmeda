// Ported from rathena src/map/script.cpp:11359-11445 (BUILDIN_FUNC(areamonster)) (commit 1c33058), GPL-3.0.
// mob_once_spawn_area is Game API Monster.Spawn with X1/Y1 (the random cell is chosen there). Left out: see Monster.cs.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>areamonster "&lt;map name&gt;",&lt;x1&gt;,&lt;y1&gt;,&lt;x2&gt;,&lt;y2&gt;,"&lt;name to show&gt;",&lt;mob id&gt;,&lt;amount&gt;{,"&lt;event label&gt;",&lt;size&gt;,&lt;ai&gt;};</summary>
public sealed class Areamonster : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["areamonster"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapn = st.GetLatin1(2);
        int x0 = st.GetNum(3), y0 = st.GetNum(4), x1 = st.GetNum(5), y1 = st.GetNum(6);
        var str = st.GetStr(7);
        if (Monster.MobArg(st, h, 8, "areamonster", out var cls) is not { } mob) return false;
        var amount = st.GetNum(9);
        var ev = "";
        var size = 0;
        var ai = 0;
        if (st.HasData(10))
        {
            ev = st.GetLatin1(10);
            Donpcevent.CheckEvent(st, ev);
        }
        if (st.HasData(11))
        {
            size = st.GetNum(11);
            if ((uint)size > 3)
            {
                h.Log($"buildin_areamonster: Attempted to spawn non-existing size {size} for monster class {cls}");
                return false;
            }
        }
        if (st.HasData(12))
        {
            ai = st.GetNum(12);
            if (ai >= Monster.AiMax)
            {
                h.Log($"buildin_areamonster: Attempted to spawn non-existing ai {ai} for monster class {cls}");
                return false;
            }
        }
        if (amount <= 0 || cls < 0) return true;
        return Monster.SpawnAndRecord(st, h, mapn, new MonsterSpawn(mapn, Math.Max(x0, 0), Math.Max(y0, 0), mob, amount,
            Monster.ShownName(str), 0, ev, size, ai, Math.Max(x1, 0), Math.Max(y1, 0)));
    }
}
