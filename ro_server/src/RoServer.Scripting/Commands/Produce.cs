// Ported from rathena src/map/script.cpp:11084-11095 (BUILDIN_FUNC(produce)) (commit 1c33058), GPL-3.0.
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
