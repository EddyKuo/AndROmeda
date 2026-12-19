// Ported from rathena src/map/script.cpp:18812-18820 (BUILDIN_FUNC(checkidle)) (commit 1c33058), GPL-3.0: the seconds since
// the player's last counted action (Game API Player.IdleSeconds, Core/Units/PlayerIdle.cs), 0 when the player is not
// found.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>checkidle({"&lt;Player Name&gt;"})</summary>
public sealed class Checkidle : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["checkidle"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) { st.PushInt(0); return true; }
        var cid = NpcCommand.Nick2Sd(st, h, 2);
        st.PushInt(cid != 0 && h.Api!.Player.IdleSeconds(NpcCommand.Ctx(st), cid) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
