// Item-only stand-ins for commands whose system does not exist yet (item groups,
// effects: M6 and later). Registered only by ItemScriptRunner, so NPC scripts and
// --script-check still count these commands as not adapted (§6.5). Each logs and does nothing; the
// ones that return a value return 0, so an item script keeps running and its other bonuses apply,
// which is what rathena does for an item whose status change is resisted.
// Written for ro_server, not ported.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.ItemStubs;

/// <summary>A command that is logged as not adapted and otherwise skipped.</summary>
public sealed class ItemScriptStub(string name, bool returnsValue, string until) : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = [name];
    public bool ReturnsValue => returnsValue;

    public bool Run(ScriptState st)
    {
        st.Vm.Host.Log($"{name}: not adapted until {until}; skipped");
        if (returnsValue) st.PushInt(0);
        return true;
    }
}

/// <summary>
/// sc_start / sc_start2 / sc_start4 for item scripts: Commands/ScStart.cs StatusCommand.Start with the item scripts' fake
/// NPC default flag, SCSTART_NOTICKDEF (script.cpp:12425-12428).
/// </summary>
public sealed class ItemScStart : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sc_start", "sc_start2", "sc_start4"];

    public bool Run(ScriptState st) => Commands.StatusCommand.Start(st, Commands.StatusCommand.ScStartNoTickDef);
}

public static class ItemScriptStubs
{

    /// <summary>
    /// Commands used by db/re/item_db*.yml scripts that need a later milestone, plus ItemScStart (an adapted command with
    /// the item scripts' own flag). A stub whose command Commands/ adapts later must go: ItemScriptRunner.CreateRegistry
    /// would skip it anyway (ItemScriptStubTests guards this). The eight that had become dead (sc_end, bonus_script,
    /// skilleffect, specialeffect, specialeffect2, showscript, getgroupitem, getequiprefinerycnt) were removed in local
    /// batch 33 (code review RFC checklist item 3).
    /// </summary>
    public static IReadOnlyList<IScriptCommand> All { get; } =
    [
        new ItemScStart(), // adapted (M6): status changes on the attached player
        new ItemScriptStub("setfont", false, "effects"),
        new ItemScriptStub("getrandgroupitem", false, "item groups"),
        new ItemScriptStub("checkmount", true, "mounts"),
    ];
}
