// GM commands of PRD M6-4 (Stage 4): @questskill, @resetcooltime, @option, @mount (mount_peco), @mount2, @healap,
// @spiritball, @soulball. Arguments and messages as rathena src/map/atcommand.cpp (commit 1c33058) and
// conf/msg_conf/map_msg.conf; the work is done by Game API Skill operations (GameApi/Skills.Gm.cs).
// Ported from rathena src/map/atcommand.cpp:3819-3855, 1166-1197, 1092-1121, 5007-5090, 10131-10141, 1429-1455,
// 3910-3946 (commit 1c33058), GPL-3.0.
// Left out: the msg 212 disguise refusal of @mount (no @disguise in ro_server).
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    private const int MaxSpiritBall = 15, MaxSoulBall = 20; // MAX_SPIRITBALL, MAX_SOUL_BALL (pc.hpp:40, 43)

    /// <summary>ACMD_FUNC(questskill): @questskill &lt;skill id&gt;.</summary>
    private Result QuestSkill(CallContext ctx, string message)
    {
        var skillId = Scan.Atoi(message);
        if (skillId <= 0) // msg 1027, then atcommand_help_string(command)
            return new(false, Join(M(1027), _msg.AtcommandHelp("questskill") ?? "")); // Please enter a quest skill number.
        var r = api.Skill.LearnQuestSkill(ctx, skillId);
        return r.Code switch
        {
            ResultCode.Ok => new(true, M(70)), // You have learned the skill.
            ResultCode.NotFound => new(false, M(198)), // This skill number doesn't exist.
            ResultCode.InvalidArgument => new(false, M(197)), // This skill number doesn't exist or isn't a quest skill.
            ResultCode.Unavailable => new(false, M(196)), // You already have this quest skill.
            _ => Failed(r),
        };
    }

    /// <summary>ACMD_FUNC(resetcooltime): every blocked skill of the player and its homunculus is unblocked.</summary>
    private Result ResetCoolTime(CallContext ctx)
    {
        var r = api.Skill.ResetCooldowns(ctx);
        if (!r.Ok) return Failed(new(r.Code));
        return new(true, string.Join("\n", r.Value!.Select(name => F(1537, name)))); // Found skill '%s', unblocking...
    }

    /// <summary>ACMD_FUNC(option): @option &lt;opt1&gt; [opt2 [option]].</summary>
    private Result Option(CallContext ctx, string message)
    {
        var n = Scan.Sscanf(message, "%11d %11d %11d", out var v);
        int p1 = Scan.Int(v, 0), p2 = Scan.Int(v, 1), p3 = Scan.Int(v, 2);
        if (n < 1 || p1 < 0 || p2 < 0 || p3 < 0)
            return new(false, Join(M(921), _msg.AtcommandHelp("option") ?? "")); // Please enter at least one option.
        var r = api.Skill.SetOptionBits(ctx, p1, p2, p3);
        return r.Ok ? new(true, M(9)) : Failed(r); // Options changed.
    }

    /// <summary>ACMD_FUNC(mount_peco): the job's mount; for Rune Knights the dragon colour, for Mechanics the MADO_* type.</summary>
    private Result MountPeco(CallContext ctx, string message)
    {
        var variant = message.Length > 0 ? Scan.Atoi(message) : 0;
        string? ThirdJobLine(ClassMount m) => m switch
        {
            ClassMount.DragonOn => M(1119), // You have mounted your Dragon.
            ClassMount.DragonOff => M(1120), // You have released your Dragon.
            ClassMount.WargOn => M(1121), // You have mounted your Warg.
            ClassMount.WargOff => M(1122), // You have released your Warg.
            ClassMount.MadogearOn => M(1123), // You have mounted your Mado Gear.
            ClassMount.MadogearOff => M(1124), // You have released your Mado Gear.
            _ => null,
        };
        // the dragon, warg and Mado Gear lines go to sd->fd before the option changes (atcommand.cpp:5023-5067): from
        // inside the call when a GM typed it in chat
        var midway = ShowsMidway(ctx);
        var r = api.Skill.ToggleClassMount(ctx, variant, midway ? ThirdJobLine : null);
        if (r.Code is ResultCode.NoSubject or ResultCode.NotPermitted) return Failed(new(r.Code));
        if (ThirdJobLine(r.Value) is { } line) return new(true, midway ? "" : line);
        return r.Value switch
        {
            ClassMount.Disguised => new(false, M(212)), // Cannot mount while in disguise.
            ClassMount.NoRidingSkill => new(false, M(213)), // You can not mount a Peco Peco with your current job.
            ClassMount.PecoOn => new(true, M(102)), // You have mounted a Peco Peco. (after pc_setoption)
            ClassMount.PecoOff => new(true, M(214)), // You have released your Peco Peco.
            _ => Failed(new(r.Code)),
        };
    }

    /// <summary>ACMD_FUNC(mount2): SC_ALL_RIDING on or off.</summary>
    private Result Mount2(CallContext ctx)
    {
        // NOTICE: If you crash with mount your LUA is outdated. / You have mounted. / You have released your mount.
        string Lines(bool on) => Join(M(1362), on ? M(1363) : M(1364));
        // both lines go to sd->fd before sc_start / status_change_end (atcommand.cpp:10132-10138)
        var midway = ShowsMidway(ctx);
        var r = api.Skill.ToggleCashMount(ctx, midway ? Lines : null);
        if (!r.Ok) return Failed(new(r.Code));
        return new(true, midway ? "" : Lines(r.Value));
    }

    /// <summary>ACMD_FUNC(healap): @healap [ap]; none fills AP, a negative value takes it.</summary>
    private Result HealAp(CallContext ctx, string message)
    {
        Scan.Sscanf(message, "%11d", out var v);
        var ap = Scan.Int(v, 0);
        var r = api.Skill.HealAp(ctx, ap);
        if (!r.Ok) return Failed(new(r.Code));
        if (ap < 0) return new(true, M(822)); // AP modified.
        return new(true, r.Value ? M(821) : M(823)); // AP recovered. / AP have already been recovered.
    }

    /// <summary>ACMD_FUNC(spiritball): @spiritball &lt;0..15&gt;; no message on success.</summary>
    private Result SpiritBall(CallContext ctx, string message)
    {
        var number = message.Length > 0 ? Scan.Atoi(message) : -1;
        if (number < 0 || number > MaxSpiritBall) return new(false, F(1028, MaxSpiritBall)); // Please enter an amount (usage: @spiritball <number: 0-%d>).
        var r = api.Skill.SetSpiritBalls(ctx, number);
        return r.Ok ? new(true, "") : Failed(r); // no message, player can look the difference
    }

    /// <summary>ACMD_FUNC(soulball): @soulball &lt;0..20&gt;; no message on success.</summary>
    private Result SoulBall(CallContext ctx, string message)
    {
        var number = message.Length > 0 ? Scan.Atoi(message) : -1;
        if (number < 0 || number > MaxSoulBall) return new(false, $"Usage: @soulball <number: 0-{MaxSoulBall}>"); // not a msg_txt in rathena
        var r = api.Skill.SetSoulBalls(ctx, number);
        return r.Ok ? new(true, "") : Failed(r);
    }
}
