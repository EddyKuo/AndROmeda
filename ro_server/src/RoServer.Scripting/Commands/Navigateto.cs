// Ported from rathena src/map/script.cpp:24491-24521 (BUILDIN_FUNC(navigateto)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>navigateto "&lt;map&gt;"{,&lt;x&gt;,&lt;y&gt;,&lt;flag&gt;,&lt;hide window&gt;,&lt;monster id&gt;,&lt;char id&gt;};</summary>
public sealed class Navigateto : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["navigateto"];

    private const int NavKafraAndAirship = 101; // NAV_KAFRA_AND_AIRSHIP (script.hpp:730)

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var map = st.GetLatin1(2);
        var x = st.HasData(3) ? (ushort)st.GetNum(3) : 0;
        var y = st.HasData(4) ? (ushort)st.GetNum(4) : 0;
        var flag = st.HasData(5) ? (byte)st.GetNum(5) : NavKafraAndAirship;
        var hideWindow = !st.HasData(6) || st.GetNum(6) != 0;
        var monsterId = st.HasData(7) ? (ushort)st.GetNum(7) : 0;
        if (!st.Vm.CharId2Sd(st, 8, "buildin_navigateto", out var cid)) return false;
        h.Api!.Unit.NavigateTo(UnitCommand.For(st, cid), map, x, y, flag, hideWindow, monsterId);
        return true;
    }
}
