// Ported from rathena src/map/script.cpp:6062-6093 (BUILDIN_FUNC(percentheal)) (commit 1c33058), GPL-3.0.
// pc_percentheal is in Core (Items/ItemUse.cs) behind Status.PercentHeal.
// Left out: potion_flag 1, and the SC_EXTREMITYFIST / SC_NORECOVER_STATE / SC_BITESCAR checks (M6).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>percentheal &lt;hp %&gt;,&lt;sp %&gt;{,&lt;char_id&gt;};</summary>
public sealed class Percentheal : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["percentheal"];

    public bool Run(ScriptState st)
    {
        var hp = st.GetNum(2);
        var sp = st.GetNum(3);
        if (!st.Vm.CharId2Sd(st, 4, "buildin_percentheal", out var charId)) return true;
        if (CommandApi.Api(st) is not { } api) return true;
        var r = api.Status.PercentHeal(CommandApi.Context(st, charId), hp, sp);
        if (!r.Ok) st.Vm.Host.Log($"buildin_percentheal: {r.Code}");
        return true;
    }
}
