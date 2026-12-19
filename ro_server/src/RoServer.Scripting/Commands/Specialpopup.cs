// Ported from rathena src/map/script.cpp:27630-27645 (BUILDIN_FUNC(specialpopup), BUILDIN_DEF(specialpopup,"i") at 28642)
// (commit 1c33058), GPL-3.0. The packet is Game API Unit.SpecialPopup (Core/Api/UnitApiService.Misc.cs). No NPC in npc/
// uses it; maps get the same popup from the specialpopup map flag (Bootstrap MapServer.Routes.cs).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>specialpopup(&lt;popup id&gt;);</summary>
public sealed class Specialpopup : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["specialpopup"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_specialpopup")) return false; // SCRIPT_CMD_FAILURE
        var id = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) return false;
        api.Unit.SpecialPopup(CommandApi.Context(st, st.Rid), id);
        return true;
    }
}
