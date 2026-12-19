// Ported from rathena src/map/script.cpp:14029-14070 (BUILDIN_FUNC(getcastledata)) (commit 1c33058), GPL-3.0.
// Castle data: Game API Castle.GetData (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getcastledata "&lt;castle map&gt;",&lt;type of data&gt;: CD_GUILD_ID .. CD_ENABLED_GUARDIAN07.</summary>
public sealed class Getcastledata : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getcastledata"];

    /// <summary>mapindex_getmapname: drops a ".gat" and keeps MAP_NAME_LENGTH - 1 (11) characters.</summary>
    internal static string MapName(string s)
    {
        if (s.Length >= 4 && s.EndsWith(".gat", StringComparison.OrdinalIgnoreCase)) s = s[..^4]; // stricmp
        return s.Length > 11 ? s[..11] : s;
    }

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var map = Getcastledata.MapName(st.GetLatin1(2));
        var index = st.GetNum(3);
        var r = h.Api!.Castle.GetData(NpcCommand.Ctx(st), map, index);
        if (r.Ok)
        {
            st.PushInt(r.Value);
            return true;
        }
        st.PushInt(0);
        if (r.Code == ResultCode.InvalidArgument) h.Log($"buildin_getcastledata: index = '{index}' is out of allowed range");
        else h.Log($"buildin_getcastledata: guild castle for map '{map}' not found");
        return false; // SCRIPT_CMD_FAILURE
    }
}
