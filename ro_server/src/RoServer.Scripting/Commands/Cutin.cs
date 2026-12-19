// Ported from rathena src/map/script.cpp:6959-6970 (BUILDIN_FUNC(cutin)) (commit 1c33058), GPL-3.0.
// clif_cutin goes through Game API Dialog.Cutin.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>cutin "&lt;filename&gt;",&lt;position&gt;;</summary>
public sealed class Cutin : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["cutin"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h || NpcCommand.Dialog(st, h) is not { } d) return true;
        var r = h.Api!.Dialog.Cutin(d.Context, new TextBytes(st.GetStr(2)), st.GetNum(3));
        if (!r.Ok) h.Log($"buildin_cutin: {r.Code}");
        return true;
    }
}
