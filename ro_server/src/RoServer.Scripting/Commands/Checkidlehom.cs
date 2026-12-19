// Ported from rathena src/map/script.cpp:18823-18842 (BUILDIN_FUNC(checkidlehom), BUILDIN_FUNC(checkidlemer)) (commit
// 1c33058), GPL-3.0: the seconds since the player's last action that idletime_hom_option / idletime_mer_option counts
// (Game API Player.IdleSeconds with IdleClock, Core/Units/PlayerIdle.cs), 0 when the player is not found. The clocks
// start at 0 at login, so before the first counted action the value is the seconds since 1970, as in rAthena.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>checkidlehom({"&lt;Player Name&gt;"}) / checkidlemer({"&lt;Player Name&gt;"})</summary>
public sealed class Checkidlehom : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["checkidlehom", "checkidlemer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) { st.PushInt(0); return true; }
        var cid = NpcCommand.Nick2Sd(st, h, 2);
        var clock = st.FuncName == "checkidlemer" ? IdleClock.Mercenary : IdleClock.Homunculus;
        st.PushInt(cid != 0 && h.Api!.Player.IdleSeconds(NpcCommand.Ctx(st), cid, clock) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
