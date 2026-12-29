// Ported from rathena src/map/script.cpp:24743-24751 (BUILDIN_FUNC(recalculatestat)) (commit 1c33058), GPL-3.0.
// status_calc_pc is Core's, through Game API Unit.RecalculateStatus.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>recalculatestat: calculates the attached player's status again, e.g. after a variable a bonus_script reads has changed.</summary>
public sealed class Recalculatestat : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["recalculatestat"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_recalculatestat", out var charId)) return false; // it takes no argument: the attached player
        if (CommandApi.Api(st) is { } api) api.Unit.RecalculateStatus(CommandApi.Context(st, charId));
        return true;
    }
}
