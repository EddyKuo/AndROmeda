// Ported from rathena src/map/script.cpp:16028-16050 (BUILDIN_FUNC(addhomintimacy)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>addhomintimacy &lt;amount&gt;{,&lt;char_id&gt;}; a negative amount takes intimacy away.</summary>
public sealed class Addhomintimacy : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["addhomintimacy"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_addhomintimacy", out var cid) || CommandApi.Api(st) is not { } api) return true;
        api.Homunculus.AddIntimacy(CommandApi.Context(st, cid), st.GetNum(2));
        return true;
    }
}
