// Ported from rathena src/map/script.cpp:10469-10477 (BUILDIN_FUNC(getgmlevel)) and 16635-16655 (BUILDIN_FUNC(logmes))
// (commit 1c33058), GPL-3.0. logmes lines go to the server's NPC log (Units/ScriptUnits.cs NpcLog).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getgmlevel({&lt;char_id&gt;})</summary>
public sealed class Getgmlevel : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getgmlevel"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getgmlevel", out var cid)) return false;
        st.PushInt(h.Api!.Unit.GroupLevel(UnitCommand.For(st, cid)) is { Ok: true } r ? r.Value : 0); // pc_get_group_level
        return true;
    }
}

/// <summary>logmes "&lt;message&gt;";</summary>
public sealed class Logmes : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["logmes"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetStr(2);
        var ctx = st.Rid != 0 && st.Vm.Host.IsAttached(st.Rid) ? NpcCommand.Ctx(st) : new CallContext(Caller.Npc(st.Oid)); // map_id2sd(st->rid)
        if (h.Api!.Unit.LogNpc(ctx, new TextBytes(str)).Code == ResultCode.NoSubject)
        {
            h.Log("buildin_logmes: Invalid usage without player or npc.");
            return false;
        }
        return true;
    }
}
