// Ported from rathena src/map/script.cpp:13089-13104 (BUILDIN_FUNC(waitingroom)) (commit 1c33058), GPL-3.0.
// The room: Game API WaitingRoom.Create (Core/Social/ChatRooms.cs chat_createnpcchat).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>waitingroom "&lt;title&gt;",&lt;limit&gt;{,"&lt;event&gt;"{,&lt;trigger&gt;{,&lt;zeny&gt;{,&lt;minlvl&gt;{,&lt;maxlvl&gt;}}}}};</summary>
public sealed class Waitingroom : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["waitingroom"];

    /// <summary>MAX_LEVEL (Renewal).</summary>
    internal const int MaxLevel = 275;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var title = st.GetStr(2);
        var limit = st.GetNum(3);
        var ev = st.GetOptLatin1(4, "");
        var trigger = st.HasData(5) ? st.GetNum(5) : limit;
        var zeny = st.GetOptNum(6);
        var minLvl = st.GetOptNum(7, 1);
        var maxLvl = st.GetOptNum(8, MaxLevel);
        if (st.Oid != 0) h.Api!.WaitingRoom.Create(NpcCommand.Ctx(st), st.Oid, title, limit, ev, trigger, zeny, minLvl, maxLvl);
        return true;
    }
}
