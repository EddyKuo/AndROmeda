// Ported from rathena src/map/script.cpp:22104-22156 (BUILDIN_FUNC(instance_check_guild)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_check_guild(&lt;guild id&gt;{,&lt;amount&gt;{,&lt;min&gt;{,&lt;max&gt;}}})</summary>
public sealed class Instance_check_guild : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_check_guild"];

    public bool Run(ScriptState st) => InstanceCheck.Run(st, "guild", InstanceMode.Guild);
}

/// <summary>The shared body of instance_check_guild and instance_check_clan.</summary>
internal static class InstanceCheck
{
    public static bool Run(ScriptState st, string what, InstanceMode mode)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var amount = st.GetOptNum(3, 1); // Amount of needed members for the Instance.
        var min = st.GetOptNum(4, 1); // Minimum Level needed to join the Instance.
        var max = st.GetOptNum(5, Instance_check_party.MaxLevel); // Maximum Level allowed to join the Instance.
        if (min < 1 || min > Instance_check_party.MaxLevel)
        {
            h.Log($"buildin_instance_check_{what}: Invalid min level, {min}");
            return false;
        }
        if (max < 1 || max > Instance_check_party.MaxLevel)
        {
            h.Log($"buildin_instance_check_{what}: Invalid max level, {max}");
            return false;
        }
        if (!st.HasData(2)) return false;
        var id = st.GetNum(2);
        var ctx = new CallContext(Caller.Npc(st.Oid));
        var r = mode == InstanceMode.Guild ? h.Api!.Instance.CheckGuild(ctx, id, amount, min, max) : h.Api!.Instance.CheckClan(ctx, id, amount, min, max);
        if (r.Code == ResultCode.NotFound)
        {
            st.PushInt(0); // Returns false if the guild / clan does not exist.
            return false;
        }
        st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
