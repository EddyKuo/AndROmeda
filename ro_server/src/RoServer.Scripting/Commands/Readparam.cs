// Ported from rathena src/map/script.cpp:8836-8870 (BUILDIN_FUNC(readparam)) (commit 1c33058), GPL-3.0.
// pc_readparam goes through IScriptHost.ReadParam (the parameters PlayerParams adapts; others read 0
// and log "not adapted").
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>readparam(&lt;param&gt;{,"&lt;nick&gt;"|&lt;char_id&gt;})</summary>
public sealed class Readparam : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["readparam"];

    public bool Run(ScriptState st)
    {
        var host = st.Vm.Host;
        int rid;
        if (st.HasData(3))
        {
            if (st.IsInt(3))
            {
                if (!st.Vm.CharId2Sd(st, 3, "buildin_readparam", out rid)) rid = 0;
            }
            else
            {
                // script_nick2sd
                var name = st.GetLatin1(3);
                rid = host.Api?.Player.GetByName(new CallContext(Caller.Npc(st.Oid)), name) is { Ok: true, Value: { } p } ? p.CharId : 0;
            }
        }
        else
        {
            // script_rid2sd: no player attached ends the script
            if (!st.Vm.Rid2Sd(st, "buildin_readparam")) return true;
            rid = st.Rid;
        }

        if (rid == 0)
        {
            st.PushInt(-1);
            return false;
        }

        // If you use a parameter, return the value behind it
        var data = st.GetData(2);
        int type = data.IsReference && st.Vm.Env.Str[data.RefId].Type == COp.C_PARAM
            ? (int)st.Vm.Env.Str[data.RefId].Val
            : st.GetNum(2);
        var value = host.ReadParam(rid, type);
        if (value is null) host.Log($"buildin_readparam: parameter {type} is not adapted.");
        st.PushInt((int)(value ?? 0));
        return true;
    }
}
