// Ported from rathena src/map/script.cpp:6007-6019 (BUILDIN_FUNC(heal)) (commit 1c33058), GPL-3.0.
// status_heal(sd, hp, sp, 1) is Player.Heal (Core Status/PlayerCommands.cs).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>heal &lt;hp&gt;,&lt;sp&gt;{,&lt;char_id&gt;};</summary>
public sealed class Heal : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["heal"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 4, "buildin_heal", out var charId)) return true;
        var hp = st.GetNum(2);
        var sp = st.GetNum(3);
        if (CommandApi.Api(st) is not { } api) return true;
        var r = api.Player.Heal(CommandApi.Context(st, charId), hp, sp);
        if (!r.Ok) st.Vm.Host.Log($"buildin_heal: {r.Code}");
        return true;
    }
}
