// Ported from rathena src/map/script.cpp:23100-23153 (BUILDIN_FUNC(checkre)), 17053-17059 (BUILDIN_FUNC(getbattleflag))
// and 12835-12851 (BUILDIN_FUNC(eaclass)), with the macros of src/config/renewal.hpp (commit 1c33058), GPL-3.0.
// Nothing left out: this server is built like rathena with RENEWAL and all its sub-switches defined.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>checkre(&lt;type&gt;): 1 for RENEWAL, RENEWAL_CAST, RENEWAL_DROP, RENEWAL_EXP, RENEWAL_LVDMG, RENEWAL_ASPD (0..5).</summary>
public sealed class Checkre : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["checkre"];

    public bool Run(ScriptState st)
    {
        var num = (int)st.GetNum64(2);
        if (num is >= 0 and <= 5) st.PushInt(1); // config/renewal.hpp defines all of them
        else st.Vm.Host.Log("buildin_checkre: unknown parameter.");
        return true;
    }
}

/// <summary>getbattleflag("&lt;battle flag&gt;"): battle_get_value, 0 when the name is unknown.</summary>
public sealed class Getbattleflag : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getbattleflag"];

    public bool Run(ScriptState st)
    {
        var flag = System.Text.Encoding.Latin1.GetString(st.GetStr(2));
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return true; }
        var r = api.World.BattleFlag(st.Vm.Host.Context(st), flag);
        st.PushInt(r.Ok ? r.Value : 0); // not found
        return true;
    }
}

/// <summary>eaclass({&lt;job id&gt;{,&lt;char id&gt;}}): pc_jobid2mapid of the job, or of the player's class (-1 without one).</summary>
public sealed class Eaclass : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["eaclass"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) { st.PushInt(-1); return true; }
        int job;
        if (st.HasData(2)) job = (int)st.GetNum64(2);
        else
        {
            // script_charid2sd(3, sd); item scripts run during a status calculation (Player.Get sees that player)
            if (!st.Vm.CharId2Sd(st, 3, "eaclass", out var cid) || api.Player.Get(CommandApi.Context(st, cid), cid) is not { Ok: true, Value: { } pr })
            {
                st.PushInt(-1);
                return true;
            }
            job = pr.Class;
        }
        var r = api.World.JobMapId(st.Vm.Host.Context(st), job);
        st.PushInt(r.Ok ? r.Value : -1);
        return true;
    }
}
