// Ported from rathena src/map/script.cpp:13867-13893 (BUILDIN_FUNC(maprespawnguildid)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>maprespawnguildid "&lt;map name&gt;",&lt;guild id&gt;,&lt;flag&gt;: 1 owners, 2 outsiders to their save point, 4 kill the script monsters.</summary>
public sealed class Maprespawnguildid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["maprespawnguildid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Castle.RespawnGuild(NpcCommand.Ctx(st), st.GetLatin1(2), st.GetNum(3), st.GetNum(4)); // unknown map: nothing
        return true;
    }
}
