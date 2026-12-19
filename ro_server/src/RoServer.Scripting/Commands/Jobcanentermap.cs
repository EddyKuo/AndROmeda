// Ported from rathena src/map/script.cpp:25001-25036 (BUILDIN_FUNC(jobcanentermap)) (commit 1c33058), GPL-3.0.
// The rule: Game API World.JobCanEnterMap (pc_job_can_entermap, Core/Api/WorldApiService.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>jobcanentermap("&lt;mapname&gt;"{,&lt;JobID&gt;}): whether the job (the attached player's by default) may enter the map.</summary>
public sealed class Jobcanentermap : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["jobcanentermap"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var ctx = NpcCommand.Ctx(st);
        if (h.Api!.World.GetMap(ctx, mapname) is not { Ok: true }) // mapindex_name2id / map_mapindex2mapid
        {
            h.Log($"buildin_jobcanentermap: Map '{mapname}' is not found in this server.");
            st.PushInt(0);
            return false;
        }
        int jobId, groupLv = 0;
        if (st.HasData(3)) jobId = st.GetNum(3);
        else
        {
            if (!st.Vm.Rid2Sd(st, "buildin_jobcanentermap"))
            {
                st.PushInt(0);
                return false;
            }
            if (h.Api.Player.Get(ctx, st.Rid) is not { Ok: true } info)
            {
                st.PushInt(0);
                return false;
            }
            jobId = info.Value!.Class;
            groupLv = h.Api.Unit.GroupLevel(ctx) is { Ok: true } g ? g.Value : 0; // pc_get_group_level(sd)
        }
        var r = h.Api.World.JobCanEnterMap(ctx, mapname, jobId, groupLv);
        st.PushInt(r.Ok && r.Value ? 1 : 0);
        return true;
    }
}
