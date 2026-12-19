// Ported from rathena src/map/script.cpp:27543-27560 (BUILDIN_FUNC(macro_detector)) (commit 1c33058), GPL-3.0.
// The check is Game API Admin.StartMacroDetector (Core Units/MacroDetector.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>macro_detector {&lt;account id&gt;|"&lt;char name&gt;"}: starts the macro detector on that player, the server as reporter.</summary>
public sealed class MacroDetectorCommand : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["macro_detector"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return true;
        int charId;
        if (st.HasData(2) && st.IsString(2))
        {
            // script_nick2sd: Character Name
            var name = st.GetLatin1(2);
            var ctx = st.Vm.Host.Context(st);
            charId = api.Player.GetByName(ctx, name) is { Ok: true, Value: { } p } ? p.CharId : 0;
            if (charId == 0) st.Vm.Host.Log($"buildin_macro_detector: Player with nick '{name}' is not found.");
        }
        else charId = AccountArgs.CharOf(st, api, 2); // script_accid2sd: Account ID
        if (charId == 0) return false; // SCRIPT_CMD_FAILURE
        api.Admin.StartMacroDetector(CommandApi.Context(st, charId));
        return true;
    }
}
