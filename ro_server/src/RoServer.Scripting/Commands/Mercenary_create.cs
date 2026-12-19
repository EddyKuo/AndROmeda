// Ported from rathena src/map/script.cpp:20729-20746 (BUILDIN_FUNC(mercenary_create)) (commit 1c33058), GPL-3.0.
// The rule (mercenary_create + mercenary_recv_data) lives in Core Units/MercenaryPort.cs through Mercenary.Create.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>mercenary_create &lt;class&gt;,&lt;contract time in ms&gt;; (the mercenary scrolls).</summary>
public sealed class Mercenary_create : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mercenary_create"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_mercenary_create")) return true;
        var cls = st.GetNum(2);
        var time = st.GetNum(3);
        if (CommandApi.Api(st) is not { } api) return true;
        var r = api.Mercenary.Create(st.Vm.Host.Context(st), cls, time);
        // Unavailable (already has a mercenary) and NotFound (unknown class) end quietly, as in rathena
        if (!r.Ok && r.Code is not (ResultCode.Unavailable or ResultCode.NotFound)) st.Vm.Host.Log($"buildin_mercenary_create: {r.Code}");
        return true;
    }
}
