// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(openstylist) 26879-26899,
// BUILDIN_FUNC(setlook) 6860-6875, BUILDIN_FUNC(getlook) 16377-16405, BUILDIN_FUNC(mergeitem) 24112-24120 and
// BUILDIN_FUNC(changebase) 12978-13007. The rules are the Unit group's (Core/Items/Stylist.cs, Core/Units/PlayerLook.cs,
// Core/Items/MergeItem.cs, Core/Units/ViewData.cs).
// Left out: changelook (clif_changelook without storing it), which no NPC uses.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>openstylist({&lt;char id&gt;})</summary>
public sealed class Openstylist : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["openstylist"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_openstylist", out var cid) || CommandApi.Api(st) is not { } api) return false;
        if (api.Unit.OpenStylist(CommandApi.Context(st, cid)).Code == ResultCode.Unavailable)
        {
            st.Vm.Host.Log("buildin_openstylist: stylist is disabled.");
            return false;
        }
        return true;
    }
}

/// <summary>setlook &lt;look type&gt;,&lt;look value&gt;{,&lt;char id&gt;}</summary>
public sealed class Setlook : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setlook"];

    public bool Run(ScriptState st)
    {
        var type = st.GetNum(2);
        var val = st.GetNum(3);
        if (!st.Vm.CharId2Sd(st, 4, "buildin_setlook", out var cid) || CommandApi.Api(st) is not { } api) return true;
        api.Unit.SetLook(CommandApi.Context(st, cid), type, val); // no checks at all (a type outside LOOK_* changes nothing)
        return true;
    }
}

/// <summary>changebase &lt;job ID number&gt;{,&lt;account ID&gt;};</summary>
public sealed class Changebase : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["changebase"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var cid = NpcCommand.AccountArg(st, h, 3); // script_mapid2sd(3, sd): no player is not an error
        if (cid != 0) h.Api!.Unit.ChangeBase(UnitCommand.For(st, cid), st.GetNum(2));
        return true;
    }
}

/// <summary>getlook(&lt;type&gt;{,&lt;char_id&gt;})</summary>
public sealed class Getlook : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getlook"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getlook", out var cid) || CommandApi.Api(st) is not { } api)
        {
            st.PushInt(-1);
            return false;
        }
        var r = api.Unit.GetLook(CommandApi.Context(st, cid), st.GetNum(2));
        st.PushInt(r.Ok ? r.Value : -1);
        return true;
    }
}

/// <summary>mergeitem({&lt;char_id&gt;})</summary>
public sealed class Mergeitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mergeitem"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_mergeitem", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.OpenMergeItem(CommandApi.Context(st, cid));
        return true;
    }
}
