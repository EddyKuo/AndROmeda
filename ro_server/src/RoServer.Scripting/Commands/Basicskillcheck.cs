// Ported from rathena src/map/script.cpp:10460-10464 (BUILDIN_FUNC(basicskillcheck)) and the default of
// basic_skill_check in src/map/battle.cpp:8348 (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>basicskillcheck(): battle_config.basic_skill_check.</summary>
public sealed class Basicskillcheck : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["basicskillcheck"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var r = h.Api!.World.BattleFlag(NpcCommand.Ctx(st), "basic_skill_check");
        st.PushInt(r.Ok ? r.Value : 1); // battle.cpp default: yes
        return true;
    }
}
