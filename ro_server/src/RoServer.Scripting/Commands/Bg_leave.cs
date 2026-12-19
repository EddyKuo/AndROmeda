// Ported from rathena src/map/script.cpp:21468-21488 (BUILDIN_FUNC(bg_leave) (also bg_desert), BUILDIN_FUNC(bg_destroy)) (commit 1c33058), GPL-3.0.
// Game API Battleground.Leave / Destroy.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_leave {&lt;char id&gt;}; and bg_desert {&lt;char id&gt;}; (with the deserter status)</summary>
public sealed class Bg_leave : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_leave", "bg_desert"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_" + st.FuncName, out var cid)) return true; // !script_charid2sd: nothing
        h.Api!.Battleground.Leave(NpcCommand.Ctx(st), cid, st.FuncName == "bg_desert");
        return true;
    }
}

/// <summary>bg_destroy &lt;battle group&gt;;</summary>
public sealed class Bg_destroy : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_destroy"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Battleground.Destroy(NpcCommand.Ctx(st), st.GetNum(2));
        return true;
    }
}
