// Ported from rathena src/map/script.cpp BUILDIN_FUNC(jobchange) (commit 1c33058), GPL-3.0. pc_jobchange itself is the
// Skill group's JobChange (Core/Skills/SkillTree.cs); an unknown job (pcdb_checkid) changes nothing there either.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>jobchange &lt;job id&gt;{,&lt;upper flag&gt;{,&lt;char id&gt;}}</summary>
public sealed class Jobchange : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["jobchange"];

    public bool Run(ScriptState st)
    {
        var job = st.GetNum(2);
        var upper = st.GetOptNum(3, -1);
        if (job < 0) return true; // pcdb_checkid: not a job
        if (!st.Vm.CharId2Sd(st, 4, "buildin_jobchange", out var cid) || CommandApi.Api(st) is not { } api) return true;
        _ = api.Skill.JobChange(CommandApi.Context(st, cid), job, upper); // pc_jobchange's own result is not returned
        return true;
    }
}
