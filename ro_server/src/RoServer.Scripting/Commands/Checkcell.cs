// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(checkcell) 20614-20624 and
// getbaseexp_ratio 27101-27146. The rules are in Core (Units/ScriptUnits.Player.cs GetCell, BaseExpRatio).
// Left out: getbaseexp_ratio's errors for a level above the maximum and for a class without exp do not name the job
// or the level (job_name is a server lookup; the message text is only logged).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>checkcell("&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;,&lt;type&gt;)</summary>
public sealed class Checkcell : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["checkcell"];

    public bool Run(ScriptState st)
    {
        var map = st.GetLatin1(2);
        int x = (short)st.GetNum(3), y = (short)st.GetNum(4), type = st.GetNum(5) & 0xFF; // int16, cell_chk : uint8
        if (CommandApi.Api(st) is not { } api) return false;
        st.PushInt(api.Unit.GetCell(st.Vm.Host.Context(st), map, x, y, type) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}

/// <summary>getbaseexp_ratio(&lt;percent&gt;{,&lt;base level&gt;{,&lt;char id&gt;}})</summary>
public sealed class GetbaseexpRatio : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getbaseexp_ratio"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 4, "buildin_getbaseexp_ratio", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var percent = st.GetNum(2);
        if (percent is < 0 or > 100)
        {
            st.Vm.Host.Log("getbaseexp_ratio: percentage is out of range.");
            return false;
        }
        var level = 0;
        if (st.HasData(3))
        {
            level = st.GetNum(3);
            if (level < 1)
            {
                st.Vm.Host.Log("getbaseexp_ratio: level cannot be below 1.");
                return false;
            }
        }
        var r = api.Unit.BaseExpRatio(CommandApi.Context(st, cid), percent, level);
        if (r.Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log($"getbaseexp_ratio: level {level} is above maximum base level for the job.");
            return false;
        }
        if (!r.Ok)
        {
            st.Vm.Host.Log("getbaseexp_ratio: No base experience defined for the class at this base level.");
            return false;
        }
        st.PushInt(r.Value);
        return true;
    }
}
