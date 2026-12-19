// Ported from rathena src/map/script.cpp:18964-18988 (BUILDIN_FUNC(setpcblock), BUILDIN_FUNC(getpcblock))
// (commit 1c33058), GPL-3.0. The PCBLOCK_* checks are the server's (Units/ScriptUnits.cs and the map packets).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>setpcblock &lt;type&gt;,&lt;state&gt;{,&lt;account ID&gt;};</summary>
public sealed class Setpcblock : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setpcblock"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var cid = NpcCommand.AccountArg(st, h, 4); // script_mapid2sd
        if (cid != 0) h.Api!.Unit.SetPcBlock(UnitCommand.For(st, cid), st.GetNum(2), st.GetNum(3) > 0);
        return true;
    }
}

/// <summary>getpcblock({&lt;account ID&gt;})</summary>
public sealed class Getpcblock : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getpcblock"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var cid = NpcCommand.AccountArg(st, h, 2);
        st.PushInt(cid != 0 && h.Api!.Unit.GetPcBlock(UnitCommand.For(st, cid)) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
