// Ported from rathena src/map/script.cpp:12700-12715 (BUILDIN_FUNC(homunculus_evolution), "homevolution")
// (commit 1c33058), GPL-3.0. The intimacy check (homunculus_evo_intimacy_need, else ET_SWEAT) and hom_evolution
// live in Core through Homunculus.Evolve(checkIntimacy: true).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>homevolution; evolves the attached player's active homunculus.</summary>
public sealed class Homevolution : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["homevolution"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_homunculus_evolution")) return true;
        if (CommandApi.Api(st) is not { } api) return true;
        var r = api.Homunculus.Evolve(st.Vm.Host.Context(st), checkIntimacy: true);
        if (!r.Ok && r.Code is not (ResultCode.Unavailable or ResultCode.NotFound)) st.Vm.Host.Log($"buildin_homunculus_evolution: {r.Code}");
        return true;
    }
}
