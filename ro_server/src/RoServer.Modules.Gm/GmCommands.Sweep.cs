// GM commands the ro_server skill sweep needs (PRD M6-4): @item2 / @itembound2, @useskill, @setbattleflag,
// @str/@agi/@vit/@int/@dex/@luk and @pow/@sta/@wis/@spl/@con/@crt, @killable, @feelreset, @hatereset; and the "#" char-command form of is_atcommand.
// Arguments and messages as rathena src/map/atcommand.cpp (commit 1c33058) and conf/msg_conf/map_msg.conf.
// Ported from rathena src/map/atcommand.cpp:1549-1642 (item2), 6510-6551 (useskill), 7781-7801 (setbattleflag),
// 2948-3022 (param), 6073-6086 (killable), 9552-9578 (feelreset, hatereset), 11941-12022 (is_atcommand, the
// charcommand part) (commit 1c33058), GPL-3.0.
// Left out: msg 35 of @feelreset/@hatereset goes to the caller (rathena sends it to the
// target's fd, sd->fd). log_atcommand is GmChatDispatcher's (Core/World/AtCommandLog.cs). The char_groups check of "#"
// and the character lookup before it (msg 1389) are in Network/MapServer.cs OnChat for typed commands.
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    private const char CharCommandSymbol = '#'; // charcommand_symbol (atcommand.cpp:90)

    /// <summary>
    /// is_atcommand for a "#" command: "#cmd \"name\" params" or "#cmd name params"; runs "@cmd params" on that online
    /// character with the replies to the caller. Null when the text is not a char command.
    /// </summary>
    private async Task<Result?> CharCommandAsync(Caller caller, int callerCharId, string text, string typed)
    {
        if (text.Length == 0 || text[0] != CharCommandSymbol) return null;
        // is_atcommand calls info->func(fd, ssd, ...): the command works on the named character, but its
        // clif_displaymessage(fd, ...) lines go to the fd that ran it. From a script that is the attached player's
        // (atcommand_sub, script.cpp:15730-15744), so the caller carries that player's account (ShowsMidway, CallerNotice).
        if (caller.Kind == CallerKind.NpcScript && callerCharId != 0
            && api.Player.Get(new CallContext(caller), callerCharId) is { Ok: true, Value: { } attached })
            caller = caller with { AccountId = attached.AccountId };
        if (Scan.Sscanf(text, "%255s \"%23[^\"]\" %255[^\n]", out var v) < 2 && Scan.Sscanf(text, "%255s %23s %255[^\n]", out v) < 2)
            return new(false, F(1388, CharCommandSymbol)) { Unknown = true }; // Charcommand failed (usage: %c<command> <char name> <parameters>).
        var command = v[0];
        var target = api.Player.GetByName(new CallContext(caller), v[1]); // map_nick2sd(charname, true)
        if (!target.Ok) return new(false, F(1389, command)) { Unknown = true }; // %s failed. Player not found.
        var atcmd = v.Count > 2 ? $"{command} {v[2]}" : command;
        return await RunCoreAsync(caller, target.Value!.CharId, atcmd, typed);
    }

    /// <summary>ACMD_FUNC(item2) and @itembound2 (bound type last).</summary>
    private Result Item2(CallContext ctx, string message, bool bound)
    {
        var count = bound ? 10 : 9;
        var fmt = bound ? " %11d %11d %11d %11d %11d %11d %11d %11d %11d" : " %11d %11d %11d %11d %11d %11d %11d %11d";
        if (message.Length == 0
            || (Scan.Sscanf(message, "\"%99[^\"]\"" + fmt, out var v) < count && Scan.Sscanf(message, "%99s" + fmt, out v) < count))
            return bound
                ? new(false, string.Join('\n', M(296), M(297), M(298))) // Please enter all parameters ... / Invalid bound type
                : new(false, Join(M(984), M(985))); // Please enter all parameters (usage: @item2 <item name/ID> <quantity> ...
        var boundType = bound ? Scan.Int(v, 9) : 0;
        if (bound && boundType is <= 0 or >= 5) return new(false, M(298)); // BOUND_NONE < bound < BOUND_MAX: Invalid bound type
        var number = Scan.Int(v, 1);
        if (number <= 0) number = 1;
        var id = api.Inventory.FindItem(ctx, v[0]);
        if (!id.Ok) return new(false, M(19)); // Invalid item ID or name.
        // the equip / non-equip rules (refine cap, identify 1 and no refine or attribute for others), pet eggs and
        // one pc_additem per non-stackable item are the Unit group's GiveItem (ScriptUnits.ItemFor, GiveItems)
        var details = new ItemDetails(Scan.Int(v, 2), Scan.Int(v, 3), Scan.Int(v, 4), Scan.Int(v, 5), Scan.Int(v, 6), Scan.Int(v, 7), Scan.Int(v, 8));
        var r = api.Unit.GiveItem(ctx, new ItemGrant(id.Value, number, details, boundType));
        // pc_additem failure: clif_additem shows the reason and no "Item created." (the command still returns 0)
        return r.Ok ? new(true, M(18)) : new(true, ""); // Item created.
    }

    /// <summary>ACMD_FUNC(useskill): @useskill &lt;skill id&gt; &lt;level&gt; &lt;char name | self&gt;.</summary>
    private Result UseSkill(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%6d %6d %23[^\n]", out var v) != 3) return new(false, M(1165)); // Usage: @useskill <skill ID> <skill level> <char name>
        var skillId = (ushort)Scan.Int(v, 0);
        var level = (ushort)Scan.Int(v, 1);
        var ground = api.Skill.IsGroundSkill(ctx, skillId);
        if (skillId == 0 || ground.Code == ResultCode.NotFound) return new(false, M(198)); // This skill number doesn't exist.
        if (level == 0) level = 1;
        var me = api.Player.Get(ctx, ctx.Subject);
        if (!me.Ok) return new(false, M(3));
        var target = v[2] == "self" ? me : api.Player.GetByName(ctx, v[2]);
        if (!target.Ok) return new(false, M(3)); // Character not found.
        if (me.Value!.GroupLevel < target.Value!.GroupLevel) return new(false, M(81)); // pc_get_group_level (GroupLevel since 0.39). Your GM level don't authorise you to do this action on this player.
        // SKILL_CHK_HOMUN(skill_id) && hom_is_active(sd->hd): the homunculus casts
        var caster = 0;
        if (skillId is >= HomunSkillBase and < HomunSkillBase + MaxHomunSkill
            && api.Homunculus.Get(ctx, ctx.Subject) is { Ok: true, Value: { Alive: true, State: HomunculusState.Active } hom })
            caster = hom.UnitId;
        var pos = target.Value.Position;
        var r = ground.Value // skill_get_inf(skill_id)&INF_GROUND_SKILL
            ? api.Unit.SkillUsePos(ctx, caster, skillId.ToString(), level, pos.X, pos.Y, 0, -1) // unit_skilluse_pos
            : api.Unit.SkillUseId(ctx, caster, skillId.ToString(), level, target.Value.AccountId, 0, -1); // unit_skilluse_id
        return r.Ok ? new(true, "") : Failed(r);
    }

    private const int HomunSkillBase = 8001, MaxHomunSkill = 43; // HM_SKILLBASE, MAX_HOMUNSKILL (skill.hpp, mmo.hpp)

    /// <summary>ACMD_FUNC(setbattleflag): @setbattleflag &lt;flag&gt; &lt;value&gt; {&lt;reload&gt;}.</summary>
    private Result SetBattleFlag(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%127s %127s %11d", out var v) < 2) return new(false, M(1231)); // Usage: @setbattleflag <flag> <value> {<reload>}
        var r = api.Unit.SetBattleFlag(ctx, v[0], v[1], Scan.Int(v, 2) != 0);
        if (r.Code == ResultCode.NotFound) return new(false, M(1232)); // Unknown battle_config flag.
        return r.Ok ? new(true, M(1233)) : Failed(r); // Set battle_config as requested.
    }

    private static readonly string[] ParameterNames = ["str", "agi", "vit", "int", "dex", "luk", "pow", "sta", "wis", "spl", "con", "crt"];

    /// <summary>ACMD_FUNC(param): @str/@agi/@vit/@int/@dex/@luk &lt;+/-adjustment&gt;.</summary>
    private Result Param(CallContext ctx, string command, string message)
    {
        var value = Scan.Sscanf(message, "%11d", out var v) < 1 ? 0 : Scan.Int(v, 0);
        if (value == 0) return new(false, M(1013)); // Please enter a valid value (usage: @str/@agi/@vit/@int/@dex/@luk <+/-adjustment>).
        var r = api.Player.AdjustStat(ctx, Array.IndexOf(ParameterNames, command), value);
        if (r.Code == ResultCode.NotFound) return new(false, M(797)); // This command is unavailable to non - 4th class.
        if (r.Code == ResultCode.Unavailable) return new(false, value < 0 ? M(41) : M(149)); // Unable to decrease / Impossible to increase the number/value.
        return r.Ok ? new(true, M(42)) : Failed(new(r.Code)); // Stat changed.
    }

    /// <summary>ACMD_FUNC(killable).</summary>
    private Result Killable(CallContext ctx)
    {
        var r = api.Player.ToggleKillable(ctx);
        if (!r.Ok) return Failed(new(r.Code));
        return new(true, r.Value ? M(242) : M(288)); // You can now be attacked and killed by players. / You are no longer killable.
    }

    /// <summary>ACMD_FUNC(feelreset) / ACMD_FUNC(hatereset).</summary>
    private Result FeelHateReset(CallContext ctx, bool hate)
    {
        var r = api.Player.ResetFeelHate(ctx, hate);
        if (r.Code == ResultCode.Unavailable) return new(false, M(35)); // You can't use this command with this class.
        return r.Ok ? new(true, hate ? M(1515) : M(1324)) : Failed(r); // Reset 'Hatred' monsters. / Reset 'Feeling' maps.
    }
}
