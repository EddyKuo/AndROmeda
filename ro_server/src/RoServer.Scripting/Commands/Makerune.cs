// Ported from rathena src/map/script.cpp:22789-22799 (BUILDIN_FUNC(makerune)) (commit 1c33058), GPL-3.0.
// clif_skill_produce_mix_list(sd, RK_RUNEMASTERY, 24) and sd->itemid = bonus are the Skill group's
// (Core/Skills/RuneKnightSkills.MakeRune), reached through Game API Unit.OpenRuneList.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>makerune &lt;% success bonus&gt;{,&lt;char_id&gt;}</summary>
public sealed class Makerune : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["makerune"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_makerune", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.OpenRuneList(CommandApi.Context(st, cid), st.GetNum(2));
        return true;
    }
}
