// Ported from rathena src/map/script.cpp:26764-26784 (BUILDIN_FUNC(refineui)) (commit 1c33058), GPL-3.0.
// feature.refineui is on (conf/battle/feature.conf); the window is Game API Market.OpenRefineUi (Core/Items/Refine.cs).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>refineui({&lt;char_id&gt;});</summary>
public sealed class Refineui : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["refineui"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_refineui", out var rid)) return false;
        if (CommandApi.Api(st) is not { } api) return false;
        api.Market.OpenRefineUi(CommandApi.Context(st, rid));
        return true;
    }
}
