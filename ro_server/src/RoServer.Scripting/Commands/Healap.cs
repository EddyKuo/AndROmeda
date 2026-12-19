// Ported from rathena src/map/script.cpp:6024-6033 (BUILDIN_FUNC(healap)) (commit 1c33058), GPL-3.0.
// status_heal(sd, 0, 0, ap, 1) is Player.HealAp (Core Status/ApPort.Heal).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>healap &lt;ap&gt;{,&lt;char_id&gt;};</summary>
public sealed class Healap : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["healap"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_healap", out var charId)) return false; // script_charid2sd: SCRIPT_CMD_FAILURE
        var ap = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) return true;
        var r = api.Player.HealAp(CommandApi.Context(st, charId), ap);
        if (!r.Ok) st.Vm.Host.Log($"buildin_healap: {r.Code}");
        return true;
    }
}
