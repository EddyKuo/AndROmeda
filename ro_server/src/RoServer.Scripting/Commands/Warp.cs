// Ported from rathena src/map/script.cpp:5624-5651 (BUILDIN_FUNC(warp)) (commit 1c33058), GPL-3.0.
// pc_setpos goes through Game API Movement.Warp, which runs after the current map job. rathena's pc_setpos
// sends ZC_NPCACK_MAPMOVE before the script goes on, so an NPC script that warps its own player waits for
// the move (NpcCommand.Wait) and only then reaches its next mes/close; otherwise the client saw the close
// first, closed the dialog while loading (dropped, clif.cpp:25791-25792) and the OnTouch_ queued at the
// destination (npc_event_sub) never ran. "Random" warps to a random cell of the current map
// (pc_randomwarp); "SavePoint"/"Save" to the save point.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>warp "&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;{,&lt;char id&gt;}; and warpchar (BUILDIN_DEF2(warp, "warpchar", "sii?")).</summary>
public sealed class Warp : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["warp", "warpchar"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 5, "buildin_warp", out var rid)) return true;
        var str = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var ctx = rid == st.Rid ? h.Context(st) : new CallContext(Caller.Npc(st.Oid), rid);
        if (h.Api!.Player.Get(ctx, rid) is not { Ok: true, Value: { } p}) return true;
        var to = str switch
        {
            "Random" => new MapPosition(p.Position.Map, 0, 0),
            "SavePoint" or "Save" => p.SavePoint,
            _ => new MapPosition(str, x, y),
        };
        var task = h.Api.Movement.Warp(ctx, to);
        bool Done(ApiResult r)
        {
            if (r.Ok) return true;
            h.Log($"buildin_warp: moving player '{p.Name}' to \"{str}\",{x},{y} failed.");
            return false;
        }
        if (rid == st.Rid && h is NpcRuntime) return NpcCommand.Wait(st, h, task, Done);
        return !task.IsCompleted || Done(task.Result);
    }
}
