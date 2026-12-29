// Ported from rathena src/map/script.cpp:20774-20804 (BUILDIN_FUNC(mercenary_heal), BUILDIN_FUNC(mercenary_sc_start))
// (commit 1c33058), GPL-3.0. Without a mercenary both end quietly.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>mercenary_heal &lt;hp&gt;,&lt;sp&gt;; (the mercenary's red and blue potion).</summary>
public sealed class Mercenary_heal : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mercenary_heal"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_mercenary_heal") || CommandApi.Api(st) is not { } api) return true;
        api.Mercenary.Heal(CommandApi.Context(st, st.Rid), st.GetNum(2), st.GetNum(3));
        return true;
    }
}

/// <summary>mercenary_sc_start &lt;type&gt;,&lt;tick&gt;,&lt;val1&gt;; (the mercenary's speed potions).</summary>
public sealed class Mercenary_sc_start : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mercenary_sc_start"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_mercenary_sc_start") || CommandApi.Api(st) is not { } api) return true;
        var ctx = CommandApi.Context(st, st.Rid);
        if (api.Mercenary.Get(ctx, st.Rid) is not { Ok: true, Value: { } md }) return true;
        var r = api.Unit.StartStatus(ctx, md.UnitId, st.GetNum(2), st.GetNum(3), st.GetNum(4), 0, 0, 0, 10000, StatusCommand.ScStartNoTickDef);
        if (!r.Ok) st.Vm.Host.Log($"buildin_mercenary_sc_start: {r.Code}");
        return true;
    }
}
