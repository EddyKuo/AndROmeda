// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(jobname) 6123-6128, roclass
// 12853-12870, readbook 20929-20942, open_quest_ui 27055-27078 (PACKETVER 20260219: the clif_ui_open branch),
// unitstopwalk 20183-20206, getexp2 24713-24736 and convertpcinfo 26690-26735.
// job_name and pc_mapid2jobid are in Core (Data/JobNames.cs); the other rules in Units/ScriptUnits.Player.cs.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>jobname(&lt;job number&gt;)</summary>
public sealed class Jobname : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["jobname"];

    public bool Run(ScriptState st)
    {
        var classId = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) return false;
        st.PushStr(api.Unit.JobName(st.Vm.Host.Context(st), classId) is { Ok: true, Value: { } name } ? name.Bytes : []);
        return true;
    }
}

/// <summary>roclass(&lt;job number&gt;{,&lt;gender&gt;}): the job of a class number (EAJ_*) for the gender.</summary>
public sealed class Roclass : IScriptCommand
{
    private const int SexMale = 1;

    public IReadOnlyList<string> Names { get; } = ["roclass"];

    public bool Run(ScriptState st)
    {
        var classId = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) return false;
        var ctx = st.Vm.Host.Context(st);
        int sex;
        if (st.HasData(3)) sex = st.GetNum(3);
        else if (st.Rid != 0 && st.Vm.Rid2Sd(st, "buildin_roclass")) { sex = -1; ctx = CommandApi.Context(st, st.Rid); } // sd->status.sex
        else sex = SexMale; // Just use male when not found.
        st.PushInt(api.Unit.JobOfMapId(ctx, (uint)classId, sex) is { Ok: true } r ? r.Value : -1);
        return true;
    }
}

/// <summary>readbook &lt;book id&gt;,&lt;page&gt;</summary>
public sealed class Readbook : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["readbook"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_readbook") || CommandApi.Api(st) is not { } api) return true;
        api.Unit.ReadBook(CommandApi.Context(st, st.Rid), st.GetNum(2), st.GetNum(3));
        return true;
    }
}

/// <summary>open_quest_ui({&lt;quest ID&gt;{,&lt;char ID&gt;}})</summary>
public sealed class OpenQuestUi : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["open_quest_ui"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_open_quest_ui", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var questId = st.GetOptNum(2);
        if (api.Unit.OpenQuestUi(CommandApi.Context(st, cid), questId) is { Ok: true, Value: false })
            st.Vm.Host.Log($"buildin_open_quest_ui: Character {cid} doesn't have quest {questId}.");
        return true;
    }
}

/// <summary>unitstopwalk &lt;GID&gt;{,&lt;flag&gt;}</summary>
public sealed class Unitstopwalk : IScriptCommand
{
    private const int UswForceStop = 0x8;

    public IReadOnlyList<string> Names { get; } = ["unitstopwalk"];

    public bool Run(ScriptState st)
    {
        var flag = st.GetOptNum(3); // USW_NONE
        if (CommandApi.Api(st) is not { } api) return false;
        var r = api.Unit.StopWalk(st.Vm.Host.Context(st), UnitCommand.Rid2Bl(st, 2), flag);
        if (!r.Ok) return false; // script_rid2bl failed
        if (!r.Value && flag != UswForceStop)
        {
            st.Vm.Host.Log("buildin_unitstopwalk: Unable to find unit or unit is not walking.");
            return false;
        }
        return true;
    }
}

/// <summary>getexp2 &lt;base exp&gt;,&lt;job exp&gt;{,&lt;char id&gt;}: negative amounts are taken away.</summary>
public sealed class Getexp2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getexp2"];

    public bool Run(ScriptState st)
    {
        var baseExp = st.GetNum64(2);
        var jobExp = st.GetNum64(3);
        if (!st.Vm.CharId2Sd(st, 4, "buildin_getexp2", out var cid) || CommandApi.Api(st) is not { } api) return false;
        if (baseExp == 0 && jobExp == 0)
        {
            st.Vm.Host.Log("buildin_getexp2: Called with base and job exp 0.");
            return false;
        }
        api.Unit.ChangeExp(CommandApi.Context(st, cid), baseExp, jobExp);
        return true;
    }
}

/// <summary>convertpcinfo(&lt;char name|account id|char id&gt;,&lt;type&gt;): CPC_NAME, CPC_CHAR or CPC_ACCOUNT of an online player.</summary>
public sealed class Convertpcinfo : IScriptCommand
{
    private const int CpcName = 0, CpcChar = 1, CpcAccount = 2; // script.hpp:2206-2210

    public IReadOnlyList<string> Names { get; } = ["convertpcinfo"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return false;
        var ctx = st.Vm.Host.Context(st);
        PlayerInfo? p = null;
        if (st.IsString(2))
            p = api.Player.GetByName(ctx, st.GetLatin1(2)) is { Ok: true, Value: { } byName } ? byName : null;
        else
        {
            var id = st.GetNum(2);
            // map_id2sd (account id), then map_charid2sd
            if (api.Player.Online(ctx) is { Ok: true, Value: { } online })
                foreach (var c in online)
                    if (api.Player.Get(ctx, c) is { Ok: true, Value: { } q } && q.AccountId == id) { p = q; break; }
            if (p is null && api.Player.Get(ctx, id) is { Ok: true, Value: { } byChar }) p = byChar;
        }
        var type = st.GetNum(3);
        if (type is not (CpcName or CpcChar or CpcAccount))
        {
            st.Vm.Fail(st, $"buildin_convertpcinfo: Unknown type {type}.");
            st.PushNil();
            return false;
        }
        if (p is null)
        {
            if (type == CpcName) st.PushStr([]);
            else st.PushInt(0);
            return true;
        }
        switch (type)
        {
            case CpcName: st.PushStr(System.Text.Encoding.Latin1.GetBytes(p.Name)); break;
            case CpcChar: st.PushInt(p.CharId); break;
            default: st.PushInt(p.AccountId); break;
        }
        return true;
    }
}
