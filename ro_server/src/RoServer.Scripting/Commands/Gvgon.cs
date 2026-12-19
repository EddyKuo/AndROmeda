// Ported from rathena src/map/script.cpp:13746-13761 (BUILDIN_FUNC(gvgon)) (commit 1c33058), GPL-3.0.
// map_setmapflag(m, MF_GVG, true) through Game API World.SetMapFlag; its effects belong to the systems that read it.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>gvgon "&lt;map name&gt;";</summary>
public sealed class Gvgon : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["gvgon"];

    /// <summary>MF_GVG (src/map/map.hpp e_mapflag).</summary>
    internal const int Flag = 9;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        if (!NpcCommand.MapExists(st, h, str))
        {
            h.Log($"buildin_gvgon: Unknown map '{str}'.");
            return false;
        }
        var ctx = NpcCommand.Ctx(st);
        var flag = h.Api!.World.GetMapFlag(ctx, str, Flag) is { Ok: true, Value: not 0 };
        if (!flag) h.Api.World.SetMapFlag(ctx, str, Flag, 1);
        return true;
    }
}
