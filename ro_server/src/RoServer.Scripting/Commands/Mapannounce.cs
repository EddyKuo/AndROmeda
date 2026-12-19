// Ported from rathena src/map/script.cpp:12011-12044 (buildin_announce_sub, BUILDIN_FUNC(mapannounce)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>mapannounce "&lt;map name&gt;","&lt;text&gt;",&lt;flag&gt;{,&lt;fontColor&gt;{,&lt;fontType&gt;{,&lt;fontSize&gt;{,&lt;fontAlign&gt;{,&lt;fontY&gt;}}}}};</summary>
public sealed class Mapannounce : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mapannounce"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var message = Announce.Message(st, st.GetStr(3), st.GetNum(4), 5);
        h.Api!.Broadcast.MapAnnounce(NpcCommand.Ctx(st), mapname, message); // an unknown map does nothing
        return true;
    }
}
