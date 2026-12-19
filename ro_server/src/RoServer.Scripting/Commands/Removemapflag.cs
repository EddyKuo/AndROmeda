// Ported from rathena src/map/script.cpp:13683-13719 (BUILDIN_FUNC(removemapflag)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>removemapflag "&lt;map name&gt;",&lt;flag&gt;{,&lt;zone&gt;};</summary>
public sealed class Removemapflag : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["removemapflag"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        if (!NpcCommand.MapExists(st, h, str))
        {
            h.Log($"buildin_removemapflag: Invalid map name {str}.");
            return false;
        }
        var mf = st.GetNum(3);
        if (mf < MapFlagIds.Min || mf > MapFlagIds.Max)
        {
            h.Log($"buildin_removemapflag: Unsupported mapflag '{mf}'.");
            return false;
        }
        h.Api!.World.SetMapFlag(NpcCommand.Ctx(st), str, mf, 0); // map_setmapflag_sub(m, mf, false, args)
        return true;
    }
}
