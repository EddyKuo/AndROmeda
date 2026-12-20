// Skills group (§5.4, M6): job changes, learned skills and status changes, as rathena's pc_jobchange,
// pc_skill, status_change_start and status_change_end run them for @jobchange, the skill / addtoskill
// buildins and sc_start / sc_end. Values and the interface only; RoServer.Core implements them
// (Core/Skills/SkillTree.cs, Core/Status/StatusChange.cs; Core/Api/SkillApiService.cs).
namespace RoServer.GameApi;

/// <summary>A skill the subject's tree shows: Level is the learned level (0 when only shown), MaxLevel what the tree allows.</summary>
public sealed record SkillEntry(int SkillId, string Name, int Level, int MaxLevel);

/// <summary>A running status change: Type is the SC_* number, RemainingMs -1 when it has no end.</summary>
public sealed record StatusEntry(int Type, int Val1, int Val2, int Val3, int Val4, long RemainingMs);

/// <summary>Job, skill and status change operations (M6 part of the Skill group).</summary>
public partial interface ISkillApi
{
    /// <summary>The subject's skill tree. NoSubject when the subject is offline.</summary>
    ApiResult<IReadOnlyList<SkillEntry>> GetSkills(CallContext ctx);
    /// <summary>
    /// pc_jobchange (@jobchange, jobchange buildin): job is a JOB_* id, upper 1 makes it trans, 2 baby; 0 and -1 take it as given.
    /// InvalidArgument for an unknown job, Unavailable when the change is refused (same job, job not allowed).
    /// </summary>
    ApiResult JobChange(CallContext ctx, int job, int upper = -1);
    /// <summary>
    /// pc_skill with ADDSKILL_PERMANENT (skill buildin, @skill... learning): sets the learned level, 0 forgets it.
    /// InvalidArgument for an unknown skill or a level outside 0..max_level.
    /// </summary>
    ApiResult SetSkill(CallContext ctx, int skillId, int level);
    /// <summary>
    /// pc_skill with ADDSKILL_TEMP (addLevel false) or ADDSKILL_TEMP_ADDLEVEL (true): the skill an equipment script grants
    /// while status_calc_pc runs it for the subject. Unavailable outside that calculation; InvalidArgument for an unknown
    /// skill or a level below 1.
    /// </summary>
    ApiResult AddTemporarySkill(CallContext ctx, int skillId, int level, bool addLevel);
    /// <summary>
    /// status_change_start (sc_start / sc_start2 / sc_start4): rate on the 1..10000 scale, flag SCSTART_* bits.
    /// durationMs 0 takes skill_get_time of the status's skill. Returns whether the status started.
    /// InvalidArgument for an unknown status.
    /// </summary>
    ApiResult<bool> StartStatus(CallContext ctx, int type, int durationMs, int val1, int val2 = 0, int val3 = 0, int val4 = 0,
        int rate = 10000, int flag = 0);
    /// <summary>status_change_end (sc_end): returns whether the status was running.</summary>
    ApiResult<bool> EndStatus(CallContext ctx, int type);
    /// <summary>The subject's running status changes.</summary>
    ApiResult<IReadOnlyList<StatusEntry>> GetStatuses(CallContext ctx);
    /// <summary>@skpoint: adds (negative takes, never below 0) skill points; value = the new total. Unavailable when unchanged.</summary>
    ApiResult<int> AddSkillPoints(CallContext ctx, int points);
    /// <summary>pc_allskillup (@allskill): every skill of the job's tree at its maximum, skill points to 0.</summary>
    ApiResult AllSkills(CallContext ctx);
    /// <summary>pc_resetskill(sd, 1) (@resetskill, resetskill buildin): value = the skill points given back.</summary>
    ApiResult<int> ResetSkills(CallContext ctx);
}
