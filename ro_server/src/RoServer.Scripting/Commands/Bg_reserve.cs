// Ported from rathena src/map/script.cpp:21565-21590 (BUILDIN_FUNC(bg_reserve), BUILDIN_FUNC(bg_unbook)) (commit 1c33058), GPL-3.0.
// Game API Battleground.Reserve (bg_queue_reservation).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_reserve("&lt;battleground_map_name&gt;"{,&lt;ended&gt;}); and bg_unbook("&lt;battleground_map_name&gt;");</summary>
public sealed class Bg_reserve : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_reserve", "bg_unbook"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        var reserve = st.FuncName == "bg_reserve";
        var ended = reserve && st.HasData(3) && st.GetNum(3) != 0;
        if (h.Api!.Battleground.Reserve(NpcCommand.Ctx(st), str, reserve, ended) is not { Ok: true, Value: true })
            h.Log(reserve ? $"buildin_bg_reserve: Could not reserve battleground with name {str}" : $"buildin_bg_unbook: Could not unreserve battleground with name {str}");
        return true;
    }
}
