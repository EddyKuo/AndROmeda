// Ported from rathena src/map/script.cpp:11084-11110 (BUILDIN_FUNC(produce), BUILDIN_FUNC(cooking)) (commit 1c33058), GPL-3.0.
// clif_skill_produce_mix_list is the Skill group's (Core/Skills/ProduceMix.cs), reached through Game API Unit.OpenProduceList.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>produce &lt;item level&gt;</summary>
public sealed class Produce : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["produce"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_produce") || CommandApi.Api(st) is not { } api) return true;
        api.Unit.OpenProduceList(CommandApi.Context(st, st.Rid), st.GetNum(2));
        return true;
    }
}

/// <summary>cooking &lt;trigger&gt;; (the cooking kits, 11-15, and the Combination Kit).</summary>
public sealed class Cooking : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["cooking"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_cooking") || CommandApi.Api(st) is not { } api) return true;
        api.Unit.OpenCookingList(CommandApi.Context(st, st.Rid), st.GetNum(2));
        return true;
    }
}
