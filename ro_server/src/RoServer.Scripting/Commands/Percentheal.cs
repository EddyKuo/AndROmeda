// Ported from rathena src/map/script.cpp:6062-6093 (BUILDIN_FUNC(percentheal)) (commit 1c33058), GPL-3.0.
// It is in Core (Items/ItemUsePort.cs, ScriptPercentHeal) behind Status.PercentHeal, with potion_flag 1 and the statuses.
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
