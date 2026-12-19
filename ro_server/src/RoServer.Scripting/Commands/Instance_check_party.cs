// Ported from rathena src/map/script.cpp:22018-22093 (BUILDIN_FUNC(instance_check_party)) (commit 1c33058), GPL-3.0.
// Online members count; autotrade does not exist yet.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_check_party(&lt;party id&gt;{,&lt;amount&gt;{,&lt;min&gt;{,&lt;max&gt;}}})</summary>
public sealed class Instance_check_party : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_check_party"];

    /// <summary>MAX_PARTY (mmo.hpp:99), MAX_LEVEL (map.hpp:78).</summary>
    internal const int MaxParty = 12, MaxLevel = 275;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var amount = st.GetOptNum(3, 1);
        if (amount < 1 || amount > MaxParty)
        {
            h.Log($"buildin_instance_check_party: Invalid amount {amount}. Min: 1, max: {MaxParty}.");
            st.State = ScriptRunState.End;
            return false;
        }
        var min = st.GetOptNum(4, 1);
        if (min < 1 || min > MaxLevel)
        {
            h.Log($"buildin_instance_check_party: Invalid min level {min}. Min: 1, max: {MaxLevel}.");
            st.State = ScriptRunState.End;
            return false;
        }
        var max = st.GetOptNum(5, MaxLevel);
        if (max < 1 || max > MaxLevel)
        {
            h.Log($"buildin_instance_check_party: Invalid max level {max}. Min: 1, max: {MaxLevel}.");
            st.State = ScriptRunState.End;
            return false;
        }
        var r = h.Api!.Instance.CheckParty(new CallContext(Caller.Npc(st.Oid)), st.GetNum(2), amount, min, max);
        st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
