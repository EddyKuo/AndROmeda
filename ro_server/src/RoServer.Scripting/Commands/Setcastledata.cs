// Ported from rathena src/map/script.cpp:14072-14091 (BUILDIN_FUNC(setcastledata)) (commit 1c33058), GPL-3.0.
// guild_castledatasave: Game API Castle.SetData (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>setcastledata "&lt;castle map&gt;",&lt;type of data&gt;,&lt;value&gt;;</summary>
public sealed class Setcastledata : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setcastledata"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var map = Getcastledata.MapName(st.GetLatin1(2));
        var index = st.GetNum(3);
        var r = h.Api!.Castle.SetData(NpcCommand.Ctx(st), map, index, st.GetNum(4));
        if (r.Ok) return true;
        if (r.Code == ResultCode.InvalidArgument) h.Log($"buildin_setcastledata: index = '{index}' is out of allowed range");
        else h.Log($"buildin_setcastledata: guild castle for map '{map}' not found");
        return false; // SCRIPT_CMD_FAILURE
    }
}
