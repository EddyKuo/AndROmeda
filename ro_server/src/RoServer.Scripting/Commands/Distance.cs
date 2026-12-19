// Ported from rathena src/map/script.cpp:17985-17996 (BUILDIN_FUNC(distance)), 24307-24310 (BUILDIN_FUNC(getattachedrid))
// and 23708-23741 (BUILDIN_FUNC(vip_status)), src/map/path.cpp distance / distance_xy without CIRCULAR_AREA
// (commit 1c33058), GPL-3.0. VIP_ENABLE is off in rathena's default config/core.hpp, so vip_status pushes 0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>distance(&lt;x0&gt;,&lt;y0&gt;,&lt;x1&gt;,&lt;y1&gt;)</summary>
public sealed class Distance : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["distance"];

    public bool Run(ScriptState st)
    {
        int x0 = st.GetNum(2), y0 = st.GetNum(3), x1 = st.GetNum(4), y1 = st.GetNum(5);
        st.PushInt(Math.Max(Math.Abs(x0 - x1), Math.Abs(y0 - y1))); // distance(dx, dy): the square metric
        return true;
    }
}

/// <summary>getattachedrid() — the account id of the attached player (st->rid), 0 when none.</summary>
public sealed class Getattachedrid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getattachedrid"];

    public bool Run(ScriptState st)
    {
        // st->rid is a game id: a monster's as it is (OnTouchNPC), a player's account id for our char id
        st.PushInt(st.Rid == 0 ? 0 : st.RidIsUnit ? st.Rid : st.Vm.Host is NpcRuntime rt ? rt.AccountOf(st.Rid) : st.Rid);
        return true;
    }
}

/// <summary>vip_status(&lt;type&gt;{,"&lt;character name&gt;"}) — 0 without VIP_ENABLE.</summary>
public sealed class Vip_status : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["vip_status"];

    public bool Run(ScriptState st)
    {
        st.PushInt(0);
        return true;
    }
}
