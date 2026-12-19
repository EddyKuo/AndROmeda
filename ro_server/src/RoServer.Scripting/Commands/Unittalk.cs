// Ported from rathena src/map/script.cpp:20061-20069 (BUILDIN_FUNC(unitkill)) and 20216-20244
// (BUILDIN_FUNC(unittalk)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>unittalk &lt;GID&gt;,"&lt;message&gt;"{,&lt;flag&gt;};</summary>
public sealed class Unittalk : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unittalk"];

    private const int BcSelf = 3; // clif.hpp:248

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var message = st.GetStr(3);
        var gid = UnitCommand.Rid2Bl(st, 2);
        if (gid == 0) return true;
        var self = st.HasData(4) && st.GetNum(4) == BcSelf;
        var r = h.Api!.Unit.Talk(NpcCommand.Ctx(st), gid, new TextBytes(message), self);
        if (r.Code == ResultCode.InvalidArgument)
        {
            h.Log("script: unittalk: bc_self can't be used for non-players objects.");
            return false;
        }
        return true;
    }
}

/// <summary>unitkill &lt;GID&gt;;</summary>
public sealed class Unitkill : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unitkill"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var gid = UnitCommand.Rid2Bl(st, 2);
        if (gid != 0) h.Api!.Unit.Kill(NpcCommand.Ctx(st), gid);
        return true;
    }
}
