// @guild, @breakguild, @changegm and @noask. Checks and messages as rathena src/map/atcommand.cpp:3975-3999
// ACMD_FUNC(guild), 4001-4028 ACMD_FUNC(breakguild), 6870-6917 ACMD_FUNC(changegm) and 9518-9529 ACMD_FUNC(noask),
// conf/msg_conf/map_msg.conf 252, 390, 391, 1030, 1181-1184, 1498 (commit 1c33058), GPL-3.0.
// guild_create / guild_break / the rest of ACMD_FUNC(changegm) are Game API Guild.Create / Guild.Break / Guild.ChangeGm
// (Core/Social/GuildService.Members.cs), the noask flag Player.ToggleNoAsk. Local batch 28 (@guild, @breakguild) and
// batch 30 (@changegm, @noask).
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>
    /// ACMD_FUNC(guild): not in a clan (msg 1498), sscanf("%23[^\n]") (msg 1030), then guild_create with
    /// guild_emperium_check off. Returns 0 whatever guild_create did: the player only gets ZC_RESULT_MAKE_GUILD.
    /// </summary>
    private Result GuildCreate(CallContext ctx, string message)
    {
        var clan = api.Clan.Of(ctx); // sd->clan
        if (!clan.Ok) return Failed(new(clan.Code));
        if (clan.Value != 0) return new(false, M(1498)); // You cannot create a guild because you are in a clan.
        if (Scan.Sscanf(message, "%23[^\n]", out var v) < 1)
            return new(false, M(1030)); // Please enter a guild name (usage: @guild <guild_name>).
        var r = api.Guild.Create(ctx, v[0], emperiumCheck: false);
        return r.Code is ResultCode.Ok or ResultCode.Unavailable ? new(true, "") : Failed(r);
    }

    /// <summary>
    /// ACMD_FUNC(breakguild): status.guild_id, then sd->guild (both msg 252), then gmaster_flag (msg 1181), then
    /// guild_break(sd, the guild's name): 0 fails the command (with whatever guild_break said), 1 succeeds silently.
    /// </summary>
    private Result BreakGuild(CallContext ctx)
    {
        var id = api.Guild.IdOf(ctx, ctx.Subject);
        if (!id.Ok) return Failed(new(id.Code == ResultCode.NotFound ? ResultCode.NoSubject : id.Code));
        if (id.Value == 0) return new(false, M(252)); // You are not in a guild.
        if (api.Guild.Get(ctx, id.Value) is not { Ok: true, Value: { } g })
            return new(false, M(252)); // Guild was not found. HOW? -- You are not in a guild.
        // sd->state.gmaster_flag: the player is the guild's master (member slot 0, guild_recv_info)
        if (g.MasterCharId != ctx.Subject) return new(false, M(1181)); // You need to be a Guild Master to use this command.
        var r = api.Guild.Break(ctx, g.Name);
        return r.Ok ? new(true, "") : r.Code is ResultCode.Unavailable or ResultCode.NotFound ? new(false, "") : Failed(r);
    }

    /// <summary>
    /// ACMD_FUNC(changegm): the master check (msg 1181) and the guildlock / GvG castle check (msg 1182) come before
    /// sscanf("%23[^\n]") (msg 1183), so a failed parse is passed on as null; then the target (msg 1184), the WoE and
    /// delay refusals (ZC_MSG only) and guild_gm_change, whose answer the command ignores (returns 0).
    /// </summary>
    private Result ChangeGm(CallContext ctx, string message)
    {
        var name = Scan.Sscanf(message, "%23[^\n]", out var v) < 1 ? null : v[0];
        var r = api.Guild.ChangeGm(ctx, name);
        if (r.Ok) return new(true, "");
        return r.Code == ResultCode.Unavailable ? new(false, r.Value == 0 ? "" : M(r.Value)) : Failed(new(r.Code));
    }

    /// <summary>ACMD_FUNC(noask): toggles the flag; msg 390 when it turned on, 391 when it turned off.</summary>
    private Result NoAsk(CallContext ctx)
    {
        var r = api.Player.ToggleNoAsk(ctx);
        if (!r.Ok) return Failed(new(r.Code));
        return new(true, r.Value ? M(390) : M(391)); // Autorejecting is activated. / Autorejecting is deactivated.
    }
}
