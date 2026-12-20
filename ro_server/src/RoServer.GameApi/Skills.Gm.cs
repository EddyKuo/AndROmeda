// Skill group, GM command half (PRD M6-4): what @questskill, @resetcooltime, @option, @mount, @mount2, @healap,
// @spiritball and @soulball do in rathena's atcommand.cpp, as Game API operations so the chat and MCP GM parser
// (Modules.Gm/GmCommands.cs) keeps talking only to the API. RoServer.Core implements them (Core/Api/SkillApiService.cs).
namespace RoServer.GameApi;

/// <summary>What ACMD_FUNC(mount_peco) did (atcommand.cpp:5007-5090); each value maps to the msg_txt it prints.</summary>
public enum ClassMount
{
    /// <summary>msg 213: no KN_RIDING (and not a Rune Knight, Ranger or Mechanic with their mount).</summary>
    NoRidingSkill,
    /// <summary>msg 1119 / 1120.</summary>
    DragonOn, DragonOff,
    /// <summary>msg 1121 / 1122.</summary>
    WargOn, WargOff,
    /// <summary>msg 1123 / 1124.</summary>
    MadogearOn, MadogearOff,
    /// <summary>msg 102 / 214.</summary>
    PecoOn, PecoOff,
    /// <summary>msg 212: the player is disguised (@disguise); nothing changes. (0.49)</summary>
    Disguised,
}

public partial interface ISkillApi
{
    /// <summary>
    /// @questskill (atcommand.cpp:3819-3855): pc_skill(sd, id, 1, ADDSKILL_PERMANENT) for a quest skill (INF2_ISQUEST).
    /// NotFound: no such skill (msg 198); InvalidArgument: not a quest skill (msg 197); Unavailable: already learned (msg 196).
    /// </summary>
    ApiResult LearnQuestSkill(CallContext ctx, int skillId);

    /// <summary>
    /// @resetcooltime (atcommand.cpp:1166-1197): skill_blockpc_clear and skill_blockhomun_clear of an active homunculus.
    /// Value: the names of the skills that were blocked, in that order (each gets msg 1537).
    /// </summary>
    ApiResult<IReadOnlyList<string>> ResetCooldowns(CallContext ctx);

    /// <summary>@option (atcommand.cpp:1092-1121): sc.opt1, sc.opt2 and pc_setoption(option). InvalidArgument for a negative value.</summary>
    ApiResult SetOptionBits(CallContext ctx, int opt1, int opt2, int option);

    /// <summary>
    /// @mount / @mount_peco (atcommand.cpp:5007-5090): the job's own mount on or off; variant is the dragon colour or MADO_* type.
    /// <paramref name="notice"/> (0.50): asked with the outcome for a dragon, warg or Mado Gear, before the option changes;
    /// the line it gives (lines split at '\n') goes to the subject's own character, as clif_displaymessage(sd->fd, ...) comes
    /// ahead of pc_setoption / pc_setmadogear (atcommand.cpp:5023-5067). The Peco Peco lines come after the change in
    /// rathena, so they are not asked for.
    /// </summary>
    ApiResult<ClassMount> ToggleClassMount(CallContext ctx, int variant, Func<ClassMount, string?>? notice = null);

    /// <summary>
    /// @mount2 (atcommand.cpp:10131-10141): SC_ALL_RIDING on (value true, msg 1363) or off (false, msg 1364).
    /// <paramref name="notice"/> (0.50): asked with the value before the status starts or ends; the line goes to the
    /// subject's own character (clif_displaymessage(sd->fd, ...) comes first, atcommand.cpp:10132-10138).
    /// </summary>
    ApiResult<bool> ToggleCashMount(CallContext ctx, Func<bool, string?>? notice = null);

    /// <summary>
    /// setmounting (script.cpp:22869-22896), the Reins of Mount: SC_ALL_RIDING on, or off when it is on. Value false: the
    /// subject rides its job's own mount (the client gets a message) or is cloaked or camouflaged (0.58).
    /// </summary>
    ApiResult<bool> SetMounting(CallContext ctx);

    /// <summary>
    /// @healap (atcommand.cpp:1429-1455): 0 fills AP (status_percent_heal 100), above 0 heals that much, below 0 takes it.
    /// Value: AP changed (false: already full, msg 823).
    /// </summary>
    ApiResult<bool> HealAp(CallContext ctx, int ap);

    /// <summary>@spiritball (atcommand.cpp:3910-3927): the spheres become number (0..MAX_SPIRITBALL 15). InvalidArgument outside it.</summary>
    ApiResult SetSpiritBalls(CallContext ctx, int number);

    /// <summary>@soulball (atcommand.cpp:3929-3946): the soul energy becomes number (0..MAX_SOUL_BALL 20). InvalidArgument outside it.</summary>
    ApiResult SetSoulBalls(CallContext ctx, int number);
    /// <summary>skill_get_inf(skill_id)&amp;INF_GROUND_SKILL (@useskill picks unit_skilluse_pos). NotFound for an unknown skill.</summary>
    ApiResult<bool> IsGroundSkill(CallContext ctx, int skillId);
}
