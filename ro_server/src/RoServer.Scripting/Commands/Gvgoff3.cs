// Ported from rathena src/map/script.cpp:13797-13812 (BUILDIN_FUNC(gvgoff3)) (commit 1c33058), GPL-3.0.
// map_setmapflag(m, MF_GVG_TE, false) through Game API World.SetMapFlag; its effects belong to the systems that read it.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>gvgoff3 "&lt;map name&gt;";</summary>
public sealed class Gvgoff3 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["gvgoff3"];

    /// <summary>MF_GVG_TE (src/map/map.hpp e_mapflag).</summary>
    internal const int Flag = 63;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        if (!NpcCommand.MapExists(st, h, str))
        {
            h.Log($"buildin_gvgoff3: Unknown map '{str}'.");
            return false;
        }
        var ctx = NpcCommand.Ctx(st);
        var flag = h.Api!.World.GetMapFlag(ctx, str, Flag) is { Ok: true, Value: not 0 };
        if (flag) h.Api.World.SetMapFlag(ctx, str, Flag, 0);
        return true;
    }
}
