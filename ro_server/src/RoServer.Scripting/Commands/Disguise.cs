// Ported from rathena src/map/script.cpp:15113-15151 (BUILDIN_FUNC(disguise), BUILDIN_FUNC(undisguise)) (commit 1c33058),
// GPL-3.0. pc_disguise is Game API Unit.SetDisguise / Unit.Undisguise (Core Units/Disguise.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>disguise &lt;Monster ID&gt;{,&lt;char_id&gt;}: the id when it is a monster or NPC class, else 0.</summary>
public sealed class Disguise : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["disguise"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_disguise", out var charId)) return false; // script_charid2sd: SCRIPT_CMD_FAILURE
        var id = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return true; }
        // mobdb_checkid(id) || npcdb_checkid(id): pc_disguise, the id; else 0
        ApiResult<bool>? r = id == 0 ? null : api.Unit.SetDisguise(CommandApi.Context(st, charId), id);
        st.PushInt(r is { Ok: true } ? id : 0);
        return true;
    }
}

/// <summary>undisguise {&lt;char_id&gt;}: 0 when the player was disguised (and is no more), 1 when it was not.</summary>
public sealed class Undisguise : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["undisguise"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_undisguise", out var charId)) return false;
        if (CommandApi.Api(st) is not { } api) { st.PushInt(1); return true; }
        var r = api.Unit.Undisguise(CommandApi.Context(st, charId));
        st.PushInt(r is { Ok: true, Value: true } ? 0 : 1);
        return true;
    }
}
