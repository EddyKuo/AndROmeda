// GM commands typed in chat (@warp, @kick, ...). The server MCP's gm_command
// uses the same parser (PRD §3.2 #12, §5.11). The parser only talks to the
// Game API, so the same permission table applies to chat and MCP.
// Argument parsing and messages follow rathena src/map/atcommand.cpp and
// conf/msg_conf/map_msg.conf (commit 1c33058); aliases from conf/atcommands.yml.
//
// Every reply is msg_txt(id) from conf/msg_conf/map_msg.conf (Core/Data/MsgTable.cs) with the id
// atcommand.cpp uses; a failed command also gets msg 154 "%s failed." like is_atcommand (atcommand.cpp:12097-12102).
// Replies with no msg in rAthena (a successful @kick, @party, @makehomun ...) are empty, and a call
// without a character (MCP) answers msg 3 "Character not found.".
//
// Who may type which command is groups.yml (Core/Data/PlayerGroupDb.cs, checked by Network/MapServer.cs OnChat like
// is_atcommand, with the MF_NOCOMMAND map flag and msg 153 for a name that is not one of rAthena's commands,
// Core/Data/AtCommandNames.cs); the Game API's own rule (GM level 10+) still applies to MCP and script calls. A command
// rAthena has and this parser does not also answers msg 153 (from here). @monstersmall and
// @monsterbig spawn SZ_MEDIUM / SZ_BIG monsters (Mob.SpecialSize); a negative @heal sends clif_damage
// (PlayerApiService.HealAsCommand).
using RoServer.Bootstrap;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.GameApi;

using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Modules.Gm;

/// <param name="spawnQuantityLimit">battle_config atcommand_spawn_quantity_limit (conf/battle/gm.conf, default 100).</param>
/// <param name="messages">map_msg.conf (GameData.Messages); without it every reply is "??".</param>
public sealed partial class GmCommands(IGameApi api, int spawnQuantityLimit = 100, MsgTable? messages = null) : IGmCommandRunner
{
    /// <summary>A command's own reply, before RunAsync adds "%s failed." (GmCommandResult is what callers get).</summary>
    internal sealed record Result(bool Ok, string Message)
    {
        /// <summary>"%s is Unknown Command." (no "%s failed." after it).</summary>
        internal bool Unknown { get; init; }
    }

    private readonly MsgTable _msg = messages ?? MsgTable.Empty;

    /// <summary>msg_txt(sd, id).</summary>
    private string M(int id) => _msg.Msg(id);

    /// <summary>sprintf(output, msg_txt(sd, id), ...).</summary>
    private string F(int id, params object?[] args) => _msg.Format(id, args);

    // The command as typed, with its @ or # (the "command" of is_atcommand), is the "typed" parameter passed down from
    // RunAsync: one GmCommands serves every player and MCP call at once, so it keeps no per-call state (Wave 0 P0-1).

    /// <summary>MAX_CARTS (pc.hpp) for PACKETVER 20260219.</summary>
    private const int MaxCarts = 13;

    /// <summary>e_size (size.hpp): SZ_SMALL, SZ_MEDIUM (a small monster for @monstersmall), SZ_BIG.</summary>
    private const int SzSmall = 0, SzMedium = 1, SzBig = 2;
    // e_mapflag numbers are Core/World/MapFlags.cs and e_pc_permission is Core/Data/PlayerGroupDb.cs PcPermission (Wave 0 N-2).

    public async Task<GmCommandResult> RunAsync(Caller caller, int callerCharId, string text)
    {
        var symbol = text.Length > 0 && text[0] is '@' or '#' ? text[0].ToString() : "@";
        var raw = text.TrimStart('@', '#');
        var sp = raw.IndexOf(' ');
        var typed = symbol + (sp < 0 ? raw : raw[..sp]);
        // "#command <char name> params" runs on that character (GmCommands.Sweep.cs, is_atcommand's charcommand part)
        var r = await CharCommandAsync(caller, callerCharId, text, typed) ?? await RunCoreAsync(caller, callerCharId, text, typed);
        // is_atcommand: "if (info->func(...) != 0) { sprintf(output, msg_txt(sd,154), command); ... }"
        if (!r.Ok && !r.Unknown) return new(false, Join(r.Message, F(154, typed)));
        return new(r.Ok, r.Message);
    }

    private static string Join(string a, string b) => a.Length == 0 ? b : a + "\n" + b;

    private async Task<Result> RunCoreAsync(Caller caller, int callerCharId, string text, string typed)
    {
        // is_atcommand: the command is the first word, the message is the rest.
        text = text.TrimStart('@', '#');
        var space = text.IndexOf(' ');
        var command = (space < 0 ? text : text[..space]).ToLowerInvariant();
        var message = space < 0 ? "" : text[(space + 1)..].TrimStart();
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (command.Length == 0) return new(false, F(153, typed)) { Unknown = true }; // "%s is Unknown Command."
        var ctx = new CallContext(caller, callerCharId);
        switch (command)
        {
            case "warp" or "rura" or "mapmove": return await MapMoveAsync(ctx, message); // GmCommands.Warp.cs
            case "jumpto" or "goto" or "warpto": return await JumpToAsync(ctx, message); // GmCommands.Warp.cs
            case "addperm": return ChangePermission(ctx, message, typed, add: true); // GmCommands.Permission.cs
            case "rmvperm": return ChangePermission(ctx, message, typed, add: false);
            case "jump":
            {
                // ACMD_FUNC(jump) (atcommand.cpp:729-761, commit 1c33058, GPL-3.0): sscanf("%6hd %6hd"), 0 0 is a random cell.
                // Missing before live batch 22; the MF_NOTELEPORT check (atcommand.cpp:739-742) since local batch 24.
                short x = 0, y = 0;
                var nums = System.Text.RegularExpressions.Regex.Match(message, @"^\s*([+-]?\d{1,6})(?:\s+([+-]?\d{1,6}))?");
                if (nums.Success)
                {
                    x = unchecked((short)int.Parse(nums.Groups[1].Value));
                    if (nums.Groups[2].Success) y = unchecked((short)int.Parse(nums.Groups[2].Value));
                }
                var here = api.Player.Get(ctx, ctx.Subject);
                if (!here.Ok) return new(false, M(3));
                var map = here.Value!.Position.Map;
                // map_getmapflag(sd->m, MF_NOTELEPORT) && !pc_has_permission(sd, PC_PERM_WARP_ANYWHERE), before the dead check
                if (api.World.GetMapFlag(ctx, map, MapFlags.NoTeleport) is { Ok: true, Value: not 0 }
                    && api.Player.HasPermission(ctx, ctx.Subject, (int)PcPermission.WarpAnywhere) is not { Ok: true, Value: true })
                    return new(false, M(248)); // You are not authorized to warp from your current map.
                if (api.Player.GetDetail(ctx, ctx.Subject) is { Ok: true, Value.Dead: true })
                    return new(false, M(664)); // You cannot use this command when dead.
                var r = await api.Movement.Warp(ctx, new MapPosition(map, x, y));
                var before = "";
                if (r.Code == ResultCode.Unavailable && (x != 0 || y != 0))
                {
                    // CELL_CHKNOPASS: msg 2, then a free cell (here a random one, like @warp; map_search_freecell left out)
                    before = M(2); // Invalid coordinates, using random target cell.
                    r = await api.Movement.Warp(ctx, new MapPosition(map, 0, 0));
                }
                if (!r.Ok) return Failed(new(r.Code));
                var now = api.Player.Get(ctx, ctx.Subject).Value!.Position;
                return new(true, Join(before, F(5, now.X, now.Y))); // Jumped to %d %d
            }
            case "kick":
            {
                if (parts.Length < 2) return new(false, M(1026)); // Please enter a player name (usage: @kick <char name/ID>).
                var name = string.Join(' ', parts.Skip(1));
                var target = api.Player.GetByName(ctx, name);
                if (!target.Ok) return new(false, M(3)); // Character not found.
                // pc_get_group_level(sd) < pc_get_group_level(pl_sd) (atcommand.cpp:3767): the group levels, not the ids
                // the Game API's own check compares (local batch 26)
                if (api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } kicker } && kicker.GroupLevel < target.Value!.GroupLevel)
                    return new(false, M(81)); // Your GM level don't authorise you to do this action on this player.
                var r = api.Admin.Kick(ctx, target.Value!.CharId);
                // clif_GM_kick prints nothing to the GM; a higher level target is msg 81
                return r.Ok ? new(true, "") : new(false, r.Code == ResultCode.NotPermitted ? M(81) : M(3));
            }
            case "trade":
            {
                // ACMD_FUNC(trade) (atcommand.cpp:7755-7775): sscanf("%23[^\n]"), map_nick2sd(name, true), trade_traderequest
                var name = message.Split('\n')[0];
                if (name.Length > 23) name = name[..23];
                if (name.Length == 0) return new(false, M(1230)); // Please enter a player name (usage: @trade <char name>).
                var target = api.Player.GetByName(ctx, name);
                if (!target.Ok) return new(false, M(3)); // Character not found.
                var r = api.Admin.Trade(ctx, target.Value!.CharId);
                return r.Ok ? new(true, "") : r.Code == ResultCode.NotFound ? new(false, M(3)) : Failed(new(r.Code));
            }
            case "where": return Where(ctx, message); // GmCommands.Who.cs
            case "who" or "whois" or "who2" or "who3" or "whomap" or "whomap2" or "whomap3": return Who(ctx, message, typed); // GmCommands.Who.cs
            case "showmobs": return ShowMobs(ctx, message); // GmCommands.Who.cs
            case "go": return await GoAsync(ctx, message); // GmCommands.Recall.cs
            case "load" or "return": return await LoadAsync(ctx); // GmCommands.Recall.cs
            case "recall": return await RecallAsync(ctx, message); // GmCommands.Recall.cs
            case "recallall": return await RecallAllAsync(ctx); // GmCommands.Recall.cs
            case "guildrecall": return await GroupRecallAsync(ctx, message, guild: true); // GmCommands.Recall.cs
            case "guild": return GuildCreate(ctx, message); // GmCommands.Guild.cs
            case "breakguild": return BreakGuild(ctx);
            case "changegm": return ChangeGm(ctx, message); // GmCommands.Guild.cs
            case "noask": return NoAsk(ctx); // GmCommands.Guild.cs
            case "mapinfo": return await MapInfoAsync(ctx, message); // GmCommands.MapInfo.cs (local batch 31)
            case "partyrecall": return await GroupRecallAsync(ctx, message, guild: false); // GmCommands.Recall.cs
            case "trait_all" or "alltrait" or "alltraits" or "traitall" or "traitsall": return TraitAll(ctx, message); // GmCommands.Traits.cs
            case "clonestat" or "stclone": return CloneStat(ctx, message, typed); // GmCommands.Traits.cs
            case "save":
            {
                var me = api.Player.Get(ctx, callerCharId);
                if (!me.Ok) return new(false, M(3));
                var r = api.Movement.SetSavePoint(ctx, me.Value!.Position);
                return r.Ok ? new(true, M(6)) : Failed(new(r.Code)); // Your save point has been changed.
            }
            case "storage":
            {
                // ACMD_FUNC(storage) (atcommand.cpp:1037-1053); the npc_id/vending/trading checks are in Storage.Open
                var r = api.Storage.Open(ctx, atCommand: true);
                return r.Code switch
                {
                    ResultCode.Ok => new(true, M(919)), // Storage opened.
                    ResultCode.Unavailable => new(false, M(250)), // You have already opened your storage. Close it first.
                    _ => Failed(new(r.Code)),
                };
            }
            case "gstorage":
            {
                // ACMD_FUNC(gstorage) (atcommand.cpp:1056-1087): storage_guild_storageopen's answer picks the message
                var r = api.Guild.OpenStorage(ctx, atCommand: true);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value switch
                {
                    0 => new(true, M(920)), // Guild storage opened.
                    1 => new(false, M(250)), // You have already opened your storage. Close it first.
                    2 => new(false, M(251)), // You have already opened your guild storage. Close it first.
                    3 => new(false, M(252)), // You are not in a guild.
                    4 => new(false, M(786)), // The guild does not have a guild storage.
                    _ => new(false, M(787)), // You do not have permission to use the guild storage.
                };
            }
            case "guildlevelup" or "guildlvl" or "guildlvlup" or "guildlvup":
            {
                // ACMD_FUNC(guildlevelup) (atcommand.cpp:3164-3199): sscanf("%11d"), 0 or nothing is the usage line
                var m = System.Text.RegularExpressions.Regex.Match(message, @"^[+-]?\d+");
                if (!m.Success || !int.TryParse(m.Value, out var level) || level == 0)
                    return new(false, M(1014)); // Please enter a valid level (usage: @guildlvup/@guildlvlup <# of levels>).
                // msg 179 goes out before the guild update (atcommand.cpp:3191-3193): to a GM in chat from inside the call
                var midway = ShowsMidway(ctx);
                var r = api.Guild.ChangeLevel(ctx, level, midway ? M(179) : null);
                if (r.Code == ResultCode.NotFound) return new(false, M(43)); // You're not in a guild.
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value != 0 ? new(true, midway ? "" : M(179)) : new(false, M(45)); // Guild level changed. / Guild level change failed.
            }
            case "mapflag":
                return MapFlag(ctx, callerCharId, message); // GmCommands.MapFlag.cs
            case "autotrade" or "at":
            {
                // ACMD_FUNC(autotrade) (atcommand.cpp:6822-6864): the optional message is the timeout in minutes (at_timeout)
                int.TryParse(message.Trim(), out var minutes);
                var r = api.Market.Autotrade(ctx, minutes);
                if (r.Ok) return new(true, "");
                return r.Code == ResultCode.Unavailable ? new(false, M(r.Value)) : Failed(new(r.Code));
            }
            case "cart":
            {
                // ACMD_FUNC(cart) (atcommand.cpp:10388-10430): MC_PUSHCART is lent for the call when missing
                if (!int.TryParse(message.Trim(), out var val) || val is < 0 or > 13)
                    return new(false, F(1390, typed, MaxCarts)); // Unknown Cart (usage: %s <0-%d>).
                var r = api.Market.SetCart(ctx, val, requireSkill: false);
                return r.Code switch
                {
                    ResultCode.Ok => new(true, M(1392)), // Cart Added.
                    ResultCode.Unavailable when val == 0 => new(false, M(1391)), // You do not possess a cart to be removed
                    _ => Failed(new(r.Code)),
                };
            }
            case "macrochecker":
            {
                // ACMD_FUNC(macrochecker) (atcommand.cpp:11441-11483): ZC_GM_CHECKER, then msg 1538 on success
                var r = api.Admin.MacroChecker(ctx, message);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value!.Result == Core.Units.MacroDetector.CheckerSuccess
                    ? new(true, F(1538, r.Value.Count)) // Macro detection has been started on %d players.
                    : new(false, "");
            }
            case "mute": return Mute(ctx, message); // GmCommands.Mute.cs
            case "unmute": return Unmute(ctx, message);
            case "mutearea" or "stfu": return MuteArea(ctx, message);
            case "jail": return JailCommand(ctx, message); // GmCommands.Jail.cs
            case "unjail" or "discharge": return Unjail(ctx, message);
            case "jailfor": return JailFor(ctx, message);
            case "jailtime": return JailTimeCommand(ctx);
            case "hide":
            {
                // ACMD_FUNC(hide) (atcommand.cpp:1127-1163): msg 10 / 11 goes out before clif_insight and clif_changeoption
                var midway = ShowsMidway(ctx);
                var r = midway ? api.Admin.Hide(ctx, M(11), M(10)) : api.Admin.Hide(ctx);
                if (!r.Ok) return Failed(new(r.Code));
                return new(true, midway ? "" : r.Value ? M(11) : M(10)); // Invisible: On / Invisible: Off
            }
            case "refresh":
            {
                // ACMD_FUNC(refresh) (atcommand.cpp:7951-7956): clif_refresh, no message
                var r = api.Admin.Refresh(ctx);
                return r.Ok ? new(true, "") : Failed(new(r.Code));
            }
            case "refreshall":
            {
                // ACMD_FUNC(refreshall) (atcommand.cpp:7958-7969): clif_refresh on every online player, no message
                var r = api.Admin.RefreshAll(ctx);
                return r.Ok ? new(true, "") : Failed(new(r.Code));
            }
            case "heal": return Heal(ctx, message);
            case "jobchange" or "job": return JobChange(ctx, message);
            case "skillpoint" or "skpoint": return SkillPoint(ctx, message);
            case "allskill" or "allskills" or "skillall" or "skillsall":
            {
                // ACMD_FUNC(allskill) (atcommand.cpp:3805-3814)
                var r = api.Skill.AllSkills(ctx);
                return r.Ok ? new(true, M(76)) : Failed(new(r.Code)); // All skills have been added to your skill tree.
            }
            case "resetskill" or "skreset":
            {
                // ACMD_FUNC(resetskill) (atcommand.cpp:9658-9666)
                var r = api.Skill.ResetSkills(ctx);
                if (!r.Ok) return Failed(new(r.Code));
                var name = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } me } ? me.Name : "";
                return new(true, F(206, name)); // '%s' skill points reset.
            }
            case "alive": return Alive(ctx);
            case "raise": return Raise(ctx, mapOnly: false);
            case "raisemap": return Raise(ctx, mapOnly: true);
            case "kill" or "die": return Kill(ctx);
            case "item": return Item(ctx, message, bound: false);
            case "itembound": return Item(ctx, message, bound: true);
            case "delitem": return DelItem(ctx, message);
            case "itemreset" or "clearinventory": return ItemReset(ctx);
            case "zeny": return Zeny(ctx, message);
            case "baselevelup" or "baselevel" or "baselvl" or "baselvup" or "baselvlup" or "blevel" or "blvl" or "lvup":
                return Level(ctx, message, job: false);
            case "joblevelup" or "jlevel" or "jlvl" or "joblevel" or "joblvl" or "joblvlup" or "joblvup":
                return Level(ctx, message, job: true);
            case "stat_all" or "allstat" or "allstats" or "statall" or "statsall": return AllStats(ctx, message);
            case "monster" or "spawn": return Monster(ctx, message, SzSmall);
            case "monstersmall": return Monster(ctx, message, SzMedium); // ACMD_DEF2("monstersmall", monster)
            case "monsterbig": return Monster(ctx, message, SzBig); // ACMD_DEF2("monsterbig", monster)
            case "clone" or "slaveclone" or "evilclone": return CloneCommand(ctx, command, message);
            case "killmonster": return KillMonster(ctx, message, drops: true);
            case "killmonster2": return KillMonster(ctx, message, drops: false);
            case "makehomun": return MakeHomun(ctx, message);
            case "makeegg": return MakeEgg(ctx, message);
            case "hatch": return Hatch(ctx);
            case "petfriendly": return PetSet(ctx, message, hunger: false);
            case "pethungry": return PetSet(ctx, message, hunger: true);
            case "homlevel": return HomLevel(ctx, message);
            case "homevolution": return HomEvolution(ctx);
            case "homfriendly": return HomSet(ctx, message, hunger: false);
            case "homhungry": return HomSet(ctx, message, hunger: true);
            case "agitstart": return Agit(ctx, 1, start: true, done: 72, already: 73);   // atcommand.cpp:4033-4044
            case "agitstart2": return Agit(ctx, 2, start: true, done: 403, already: 404); // 4049-4060
            case "agitstart3": return Agit(ctx, 3, start: true, done: 749, already: 750); // 4065-4076
            case "agitend": return Agit(ctx, 1, start: false, done: 74, already: 75);     // 4081-4092
            case "agitend2": return Agit(ctx, 2, start: false, done: 405, already: 406);  // 4097-4108
            case "agitend3": return Agit(ctx, 3, start: false, done: 751, already: 752);  // 4113-4124
            case "reloadnpcfile": return await ReloadNpcFileAsync(ctx, typed, message);
            case "loadnpc": return await LoadNpcAsync(ctx, typed, message);
            case "unloadnpcfile": return await UnloadNpcFileAsync(ctx, typed, message);
            case "plugins" or "loadplugin" or "reloadplugin" or "unloadplugin": return await PluginCommandAsync(ctx, command, typed, message); // GmCommands.Plugins.cs (0.55)
            case "npcmove": return NpcMove(ctx, message);
            case "shownpc": return ShowNpc(ctx, message, show: true);
            case "hidenpc": return ShowNpc(ctx, message, show: false);
            case "pvpon": return MapFlagSwitch(ctx, callerCharId, MapFlags.Pvp, true, already: 161, done: 32); // PvP is already On. / PvP: On.
            case "pvpoff": return MapFlagSwitch(ctx, callerCharId, MapFlags.Pvp, false, already: 160, done: 31); // PvP is already Off. / PvP: Off.
            case "gvgon" or "gpvpon": return MapFlagSwitch(ctx, callerCharId, MapFlags.Gvg, true, already: 163, done: 34); // GvG is already On. / GvG: On.
            case "gvgoff" or "gpvpoff": return MapFlagSwitch(ctx, callerCharId, MapFlags.Gvg, false, already: 162, done: 33); // GvG is already Off. / GvG: Off.
            case "changedress" or "nocosplay": return ChangeDress(ctx);
            case "duel": return Duel(ctx, typed, DuelCommand.Duel, message);
            case "invite": return Duel(ctx, typed, DuelCommand.Invite, message);
            case "leave": return Duel(ctx, typed, DuelCommand.Leave, message);
            case "accept": return Duel(ctx, typed, DuelCommand.Accept, message);
            case "reject": return Duel(ctx, typed, DuelCommand.Reject, message);
            case "questskill": return QuestSkill(ctx, message);
            case "resetcooltime": return ResetCoolTime(ctx);
            case "option": return Option(ctx, message);
            case "mount_peco" or "mount" or "mountpeco": return MountPeco(ctx, message);
            case "mount2": return Mount2(ctx);
            case "healap": return HealAp(ctx, message);
            case "spiritball": return SpiritBall(ctx, message);
            case "soulball": return SoulBall(ctx, message);
            case "item2": return Item2(ctx, message, bound: false);
            case "itembound2": return Item2(ctx, message, bound: true);
            case "useskill": return UseSkill(ctx, message);
            case "exprate" or "droprate": return RateCommand(ctx, command, typed, message); // GmCommands.Rates.cs
            case "setbattleflag": return SetBattleFlag(ctx, message);
            case "str" or "agi" or "vit" or "int" or "dex" or "luk": return Param(ctx, command, message);
            case "pow" or "sta" or "wis" or "spl" or "con" or "crt": return Param(ctx, command, message);
            case "killable": return Killable(ctx);
            case "addfame" or "famepoint" or "famepoints": return AddFame(ctx, message, typed);
            case "marry": return Marry(ctx, message);
            case "divorce": return await DivorceCommand(ctx);
            case "adopt": return AdoptCommand(ctx, message, typed);
            case "set": return SetVariable(ctx, message);
            case "setquest": return QuestLogCommand(ctx, typed, QuestCommand.Set, message);
            case "erasequest": return QuestLogCommand(ctx, typed, QuestCommand.Erase, message);
            case "completequest": return QuestLogCommand(ctx, typed, QuestCommand.Complete, message);
            case "checkquest": return QuestLogCommand(ctx, typed, QuestCommand.Check, message);
            case "feelreset": return FeelHateReset(ctx, hate: false);
            case "hatereset": return FeelHateReset(ctx, hate: true);
            case "refineui":
            {
                // ACMD_FUNC(refineui) (atcommand.cpp:11228-11248): clif_refineui_open, no chat line
                var r = api.Unit.OpenRefineUiCommand(ctx);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value switch
                {
                    UiWindowOpen.Disabled => new(false, M(774)), // This command is disabled via configuration.
                    UiWindowOpen.AlreadyOpen => new(false, M(775)), // You have already opened the refine UI.
                    _ => new(true, ""),
                };
            }
            case "stylist":
            {
                // ACMD_FUNC(stylist) (atcommand.cpp:11251-11271): clif_ui_open(OUT_UI_STYLIST), no chat line
                var r = api.Unit.OpenStylistCommand(ctx);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value switch
                {
                    UiWindowOpen.Disabled => new(false, M(774)), // This command is disabled via configuration.
                    UiWindowOpen.AlreadyOpen => new(false, M(799)), // You have already opened the stylist UI.
                    _ => new(true, ""),
                };
            }
            case "reloadbarterdb":
            {
                // ACMD_FUNC(reloadbarterdb) (atcommand.cpp:4560-4567): barter_db.reload, then msg 830 (also with nothing to reload)
                var r = await api.World.ReloadBarterDbAsync(ctx);
                return r.Code is ResultCode.Ok or ResultCode.Unavailable ? new(true, M(830)) : Failed(r); // Barter database has been reloaded.
            }
            case "autoloot": return Autoloot(ctx, message); // GmCommands.Autoloot.cs
            case "autolootitem" or "alootid": return AutolootItem(ctx, message);
            case "autoloottype" or "aloottype": return AutolootType(ctx, message);
            case "disguise": return DisguiseCommand(ctx, message); // GmCommands.Disguise.cs
            case "undisguise": return UndisguiseCommand(ctx);
            case "disguiseall": return DisguiseAll(ctx, message);
            case "undisguiseall": return UndisguiseAll(ctx);
            case "disguiseguild": return DisguiseGuild(ctx, message);
            case "undisguiseguild": return UndisguiseGuild(ctx, message);
            case "commands" or "charcommands":
            {
                // ACMD_FUNC(commands) / ACMD_FUNC(charcommands) (atcommand.cpp:10117-10128)
                var r = api.Admin.CommandList(ctx, command == "charcommands");
                return r.Ok ? new(true, string.Join("\n", r.Value!)) : Failed(new(r.Code));
            }
            case "enchantgradeui":
            {
                // ACMD_FUNC(enchantgradeui) (atcommand.cpp:11307-11319): clif_ui_open(OUT_UI_ENCHANTGRADE), no chat line
                var r = api.ItemUi.OpenEnchantGrade(ctx);
                return r.Code == ResultCode.Ok ? new(true, "") : Failed(r);
            }
            case "party":
            {
                // ACMD_FUNC(party) (atcommand.cpp): sscanf("%23[^\n]") then party_create(sd, name, 0, 0)
                var name = message.Split('\n')[0];
                if (name.Length > 23) name = name[..23];
                if (name.Length == 0) return new(false, M(1029)); // Please enter a party name (usage: @party <party_name>).
                var r = await api.Social.Create(ctx, name, false, false);
                return r.Code switch
                {
                    // party_create returns 0 to the command either way; the player gets ZC_ACK_MAKE_GROUP
                    ResultCode.Ok => new(true, ""),
                    ResultCode.NoSubject or ResultCode.NotPermitted => Failed(new(r.Code)),
                    _ => new(true, ""),
                };
            }
            default:
                return new(false, F(153, typed)) { Unknown = true }; // "%s is Unknown Command." 
        }
    }

    /// <summary>MF_PVP and MF_GVG of enum e_mapflag (map.hpp).</summary>

    // Ported from rathena src/map/atcommand.cpp:1862-1930 ACMD_FUNC(pvpoff / pvpon / gvgoff / gvgon) (commit 1c33058), GPL-3.0
    /// <summary>The flag on the caller's map: msg "already" when it is in that state, else map_setmapflag and msg "done".</summary>
    // Ported from rathena src/map/atcommand.cpp:4033-4124 ACMD_FUNC(agitstart..agitend3) (commit 1c33058), GPL-3.0
    /// <summary>@agitstart(2|3) / @agitend(2|3): guild_agit(2|3)_start / _end; "already" when that edition is (not) running.</summary>
    private Result Agit(CallContext ctx, int edition, bool start, int done, int already)
    {
        var r = start ? api.Castle.AgitStart(ctx, edition) : api.Castle.AgitEnd(ctx, edition);
        if (!r.Ok) return Failed(new(r.Code));
        return r.Value ? new(true, M(done)) : new(false, M(already));
    }

    private Result MapFlagSwitch(CallContext ctx, int callerCharId, int flag, bool on, int already, int done)
    {
        var me = api.Player.Get(ctx, callerCharId);
        if (!me.Ok) return new(false, M(3));
        var map = me.Value!.Position.Map;
        var cur = api.World.GetMapFlag(ctx, map, flag);
        if (!cur.Ok) return Failed(new(cur.Code));
        if ((cur.Value != 0) == on) return new(false, M(already));
        var r = api.World.SetMapFlag(ctx, map, flag, on ? 1 : 0); // side effects in Core/Battle/Pvp.cs FlagChanged
        return r.Ok ? new(true, M(done)) : Failed(new(r.Code));
    }

    // Ported from rathena src/map/atcommand.cpp:9214-9371 ACMD_FUNC(invite / duel / leave / accept / reject) (commit 1c33058), GPL-3.0
    /// <summary>The duel commands (Core/Battle/Duels.cs); the colored lines go to the player directly.</summary>
    private Result Duel(CallContext ctx, string typed, DuelCommand command, string message)
    {
        var r = api.Duel.Command(ctx, command, message, typed);
        if (!r.Ok) return r.Code == ResultCode.NoSubject ? new(false, M(3)) : Failed(new(r.Code));
        return new(r.Value!.Ok, string.Join('\n', r.Value.Lines));
    }

    // Ported from rathena src/map/atcommand.cpp:3205-3260 ACMD_FUNC(makeegg) (commit 1c33058), GPL-3.0
    /// <summary>
    /// @makeegg &lt;pet&gt;: a monster name / id of pet_db first (intif_create_pet as makepet does), else an egg name / id.
    /// Found missing in the side-by-side acceptance run ("@makeegg is Unknown Command." against rAthena's new egg).
    /// </summary>
    private Result MakeEgg(CallContext ctx, string message)
    {
        if (message.Length == 0) return new(false, M(1015)); // Please enter a monster/egg name/ID (usage: @makeegg <pet>).
        if (api.Monster.Find(ctx, message) is { Ok: true } mob && api.Pet.Make(ctx, mob.Value).Ok) return new(true, "");
        if (api.Inventory.FindItem(ctx, message) is { Ok: true } egg && api.Pet.CreateEgg(ctx, egg.Value).Ok) return new(true, "");
        return new(false, M(180)); // The monster/egg name/id doesn't exist.
    }

    // Ported from rathena src/map/atcommand.cpp:3266-3276 ACMD_FUNC(hatch) (commit 1c33058), GPL-3.0
    /// <summary>@hatch: the egg list (clif_sendegg) unless a pet is out already.</summary>
    private Result Hatch(CallContext ctx)
    {
        var r = api.Pet.OpenEggList(ctx);
        if (r.Ok) return new(true, "");
        return r.Code == ResultCode.Unavailable ? new(false, M(181)) : Failed(new(r.Code)); // You already have a pet.
    }

    // Ported from rathena src/map/atcommand.cpp:3281-3346 ACMD_FUNC(petfriendly), ACMD_FUNC(pethungry) (commit 1c33058), GPL-3.0
    /// <summary>@petfriendly &lt;0-1000&gt; and @pethungry &lt;0-100&gt;: the intimacy and the hunger of the pet that is out.</summary>
    private Result PetSet(CallContext ctx, string message, bool hunger)
    {
        var value = Scan.Atoi(message);
        if (message.Length == 0 || value < 0) return new(false, hunger ? M(1017) : M(1016)); // Please enter a valid value / number (usage: ...).
        var pet = api.Pet.GetInfo(ctx, ctx.Subject);
        if (!pet.Ok) return pet.Code == ResultCode.NotFound ? new(false, M(184)) : Failed(new(pet.Code)); // Sorry, but you have no pet.
        if (value > (hunger ? 100 : 1000)) return new(false, M(37)); // An invalid number was specified.
        if (value == (hunger ? pet.Value!.Hunger : pet.Value!.Intimacy)) return new(false, hunger ? M(186) : M(183)); // already at maximum
        var r = hunger ? api.Pet.SetHunger(ctx, value) : api.Pet.SetIntimacy(ctx, value);
        if (r.Code == ResultCode.NotFound) return new(false, M(184));
        return r.Ok ? new(true, hunger ? M(185) : M(182)) : Failed(r); // Pet hunger / intimacy changed.
    }

    // Ported from rathena src/map/atcommand.cpp:8388-8410 ACMD_FUNC(makehomun) (commit 1c33058), GPL-3.0
    private Result MakeHomun(CallContext ctx, string message)
    {
        if (api.Homunculus.Get(ctx, ctx.Subject).Ok) return new(false, M(450)); // You already have a homunculus
        if (message.Length == 0) return new(false, M(1256)); // Please enter a homunculus ID (usage: @makehomun <homunculus id>).
        var r = api.Homunculus.Create(ctx, Scan.Atoi(message));
        return r.Code switch
        {
            ResultCode.Ok => new(true, ""), // hom_create_request: no message
            ResultCode.InvalidArgument => new(false, M(1257)), // Invalid Homunculus ID.
            ResultCode.Unavailable => new(false, M(450)), // You already have a homunculus
            _ => Failed(new(r.Code)),
        };
    }

    // Ported from rathena src/map/atcommand.cpp:8304-8333 ACMD_FUNC(homlevel) (commit 1c33058), GPL-3.0
    private Result HomLevel(CallContext ctx, string message)
    {
        var level = Scan.Atoi(message);
        if (level < 1) return new(false, M(1253)); // Please enter a level adjustment (usage: @homlevel <number of levels>).
        var r = api.Homunculus.LevelUp(ctx, level);
        return r.Code switch
        {
            ResultCode.Ok => new(true, ""), // hom_gainexp per level: the level-up packets only
            ResultCode.NotFound => new(false, M(1254)), // You do not have a homunculus.
            _ => Failed(new(r.Code)),
        };
    }

    // Ported from rathena src/map/atcommand.cpp:8339-8358 ACMD_FUNC(homevolution) (commit 1c33058), GPL-3.0
    private Result HomEvolution(CallContext ctx)
    {
        var r = api.Homunculus.Evolve(ctx, checkIntimacy: false);
        return r.Code switch
        {
            ResultCode.Ok => new(true, ""), // hom_evolution: the evolution packets only
            ResultCode.NotFound => new(false, M(1254)), // You do not have a homunculus.
            ResultCode.Unavailable => new(false, M(1255)), // Your homunculus doesn't evolve.
            _ => Failed(r),
        };
    }

    // Ported from rathena src/map/atcommand.cpp:8417-8465 ACMD_FUNC(homfriendly), ACMD_FUNC(homhungry) (commit 1c33058), GPL-3.0
    private Result HomSet(CallContext ctx, string message, bool hunger)
    {
        var have = api.Homunculus.Get(ctx, ctx.Subject);
        if (!have.Ok || have.Value!.State != HomunculusState.Active || !have.Value.Alive) return new(false, M(1254)); // You do not have a homunculus.
        if (message.Length == 0)
            return new(false, hunger ? M(1259) : M(1258)); // Please enter a hunger / friendly value (usage: ...).
        var value = Scan.Atoi(message);
        var r = hunger ? api.Homunculus.SetHunger(ctx, value) : api.Homunculus.SetIntimacy(ctx, value);
        return r.Ok ? new(true, "") : Failed(r); // hom_set_hunger / hom_set_intimacy: the homunculus status packet only
    }

    /// <summary>A Game API refusal: msg 3 without a character, msg 246 without the permission, else only "%s failed.".</summary>
    /// <summary>The status change id of an SC_* name (GameData.StatusChanges.IdOf); -1 for an unknown one.</summary>
    public Func<string, int>? StatusId { get; init; }

    /// <summary>NpcSetup.NpcFileAsync(path, unload, load) -> (unloaded, loaded); null when the NPC files are not loaded.</summary>
    public Func<string, bool, bool, Task<(bool Unloaded, bool Loaded)>>? NpcFile { get; set; }

    /// <summary>
    /// pc_can_use_command(group id, command, COMMAND_ATCOMMAND / COMMAND_CHARCOMMAND) (pc.cpp:13166-13168,
    /// pc_groups.cpp:325-343): conf/groups.yml's Commands / CharCommands and all_commands, aliases resolved
    /// (PlayerGroupDb.CanUseCommand). Null when groups.yml is not loaded.
    /// </summary>
    public Func<int, string, bool, bool>? CanUseCommand { get; init; }

    /// <summary>
    /// Who may load and unload NPC files. rAthena's ACMD_FUNC(loadnpc) / (reloadnpcfile) / (unloadnpcfile) check nothing
    /// themselves: is_atcommand's at_groups / char_groups (atcommand.cpp:12086-12089) decides, so with conf/groups.yml the
    /// Script Manager group (id 3) has @loadnpc and only all_commands (Admin) has @reloadnpcfile and @unloadnpcfile. A GM
    /// caller is checked here by the command's name against its group (the online character's group, else
    /// Caller.GmLevel, which is the group id): chat already went through the same check, a direct call (MCP tool, a
    /// test) did not. Without groups.yml only GM 99 may. The server itself and an MCP admin always may.
    /// </summary>
    private bool NpcFileAllowed(CallContext ctx, string command, string typed)
    {
        var caller = ctx.Caller;
        if (caller.Kind == CallerKind.System || (caller.Kind == CallerKind.Mcp && caller.Mcp == McpLevel.Admin)) return true;
        if (caller.Kind != CallerKind.Gm) return false;
        if (CanUseCommand is null) return caller.GmLevel >= 99;
        var group = api.Player.CharOfAccount(ctx, caller.AccountId) is { Ok: true } online
                    && api.Player.Get(ctx, online.Value) is { Ok: true } me ? me.Value!.GmLevel : caller.GmLevel;
        return CanUseCommand(group, command, typed.StartsWith(CharCommandSymbol));
    }

    /// <summary>ACMD_FUNC(reloadnpcfile) (atcommand.cpp:5403-5427): @reloadnpcfile &lt;file name&gt;. Who may: NpcFileAllowed
    /// (groups.yml: only the Admin group has it).</summary>
    private async Task<Result> ReloadNpcFileAsync(CallContext ctx, string typed, string message)
    {
        if (!NpcFileAllowed(ctx, "reloadnpcfile", typed)) return new(false, M(246)); // Your GM level doesn't authorize you to perform this action.
        var path = message.Trim();
        if (path.Length == 0) return new(false, M(733)); // Please enter a NPC file name (usage: @reloadnpcfile <file name>).
        path = path.Replace('\\', '/'); // atcommand_normalize_npc_path
        if (NpcFile is null) return new(false, M(261)); // Script could not be loaded.
        var (unloaded, loaded) = await NpcFile(path, true, true);
        var before = unloaded ? M(1386) : ""; // File unloaded. Be aware that mapflags and monsters spawned directly are not removed.
        return loaded ? new(true, Join(before, M(262))) : new(false, Join(before, M(261))); // Script loaded. / Script could not be loaded.
    }

    /// <summary>ACMD_FUNC(loadnpc) (atcommand.cpp:5354-5375): @loadnpc &lt;file name&gt;; a file already loaded is refused
    /// (npc_addsrcfile). Who may: NpcFileAllowed (groups.yml: the Script Manager group, id 3, and Admin).</summary>
    private async Task<Result> LoadNpcAsync(CallContext ctx, string typed, string message)
    {
        if (!NpcFileAllowed(ctx, "loadnpc", typed)) return new(false, M(246));
        var path = message.Trim();
        if (path.Length == 0) return new(false, M(1132)); // Please enter a script file name (usage: @loadnpc <file name>).
        path = path.Replace('\\', '/');
        if (NpcFile is null) return new(false, M(261));
        var (_, loaded) = await NpcFile(path, false, true);
        return loaded ? new(true, M(262)) : new(false, M(261)); // Script loaded. / Script could not be loaded.
    }

    /// <summary>ACMD_FUNC(unloadnpcfile) (atcommand.cpp:10367-10385): @unloadnpcfile &lt;file name&gt; (npc_unloadfile). Who may:
    /// NpcFileAllowed (groups.yml: only Admin).</summary>
    private async Task<Result> UnloadNpcFileAsync(CallContext ctx, string typed, string message)
    {
        if (!NpcFileAllowed(ctx, "unloadnpcfile", typed)) return new(false, M(246));
        var path = message.Trim();
        if (path.Length == 0) return new(false, M(1385)); // Usage: @unloadnpcfile <file name>
        path = path.Replace('\\', '/');
        if (NpcFile is null) return new(false, M(1387));
        var (unloaded, _) = await NpcFile(path, true, false);
        return unloaded ? new(true, M(1386)) : new(false, M(1387)); // File unloaded. ... / File not found.
    }

    // Ported from rathena src/map/atcommand.cpp ACMD_FUNC(changedress) (commit 1c33058), GPL-3.0
    /// <summary>@changedress / @nocosplay: ends the first costume status found (you should only be able to have one).</summary>
    private Result ChangeDress(CallContext ctx)
    {
        foreach (var name in new[] { "SC_WEDDING", "SC_XMAS", "SC_SUMMER", "SC_DRESSUP", "SC_HANBOK", "SC_OKTOBERFEST" })
        {
            var id = StatusId?.Invoke(name) ?? -1;
            if (id < 0) continue;
            var r = api.Skill.EndStatus(ctx, id);
            if (r.Code == ResultCode.NoSubject) return new(false, M(3)); // Character not found.
            if (r is { Ok: true, Value: true }) break;
        }
        return new(true, "");
    }

    private Result Failed(ApiResult r) => r.Code switch
    {
        ResultCode.NoSubject => new(false, M(3)), // Character not found.
        ResultCode.NotPermitted => new(false, M(246)), // Your GM level doesn't authorize you to perform this action.
        _ => new(false, ""),
    };

    // Ported from rathena src/map/atcommand.cpp:1371-1424 (commit 1c33058), GPL-3.0
    /// <summary>ACMD_FUNC(heal): @heal [hp [sp]]; no values heal fully, negative values hurt.</summary>
    private Result Heal(CallContext ctx, string message)
    {
        Scan.Sscanf(message, "%11d %11d", out var v);
        int hp = Scan.Int(v, 0), sp = Scan.Int(v, 1);
        if (hp == int.MinValue) hp++;
        if (sp == int.MinValue) sp++;
        // a script's atcommand without an attached player runs on dummy_sd (script.cpp:15745-15771), whose status is all
        // zero: nothing is healed or hurt, the message goes to fd 0 and the command returns 0 (so it is logged)
        if (ctx.Subject == 0 && ctx.Caller.Kind == CallerKind.NpcScript)
            return new(true, hp == 0 && sp == 0 || hp > 0 && sp >= 0 ? M(157) : M(156));
        if (hp == 0 && sp == 0)
        {
            // status_percent_heal(sd, 100, 100)
            var r = api.Player.Heal(ctx, int.MaxValue, int.MaxValue);
            if (!r.Ok) return Failed(new(r.Code));
            return new(true, r.Value == 0 ? M(157) : M(17)); // HP and SP have already been recovered. / HP, SP recovered.
        }
        if (hp > 0 && sp >= 0)
        {
            var r = api.Player.Heal(ctx, hp, sp);
            if (!r.Ok) return Failed(new(r.Code));
            return new(true, r.Value == 0 ? M(157) : M(17)); // HP and SP have already been recovered. / HP, SP recovered.
        }
        // hp < 0 && sp <= 0, or opposing signs: heal and hurt in one call (status_heal hurts for negative values)
        // status_damage plus clif_damage for a negative HP (atcommand.cpp:1397-1412)
        var m = api.Player.HealAsCommand(ctx, hp, sp);
        return m.Ok ? new(true, M(156)) : Failed(new(m.Code)); // HP or/and SP modified.
    }

    // Ported from rathena src/map/atcommand.cpp:1283-1294 (commit 1c33058), GPL-3.0
    private Result Alive(CallContext ctx)
    {
        var r = api.Player.Revive(ctx, 100, 100);
        if (r.Code == ResultCode.Unavailable) return new(false, M(667)); // You're not dead.
        if (!r.Ok) return Failed(r);
        api.Unit.SkillEffect(ctx, 0, "ALL_RESURRECTION", 4); // clif_skill_nodamage(sd,*sd,ALL_RESURRECTION,4) (atcommand.cpp:1291)
        return new(true, M(16)); // You've been revived!
    }

    // Ported from rathena src/map/atcommand.cpp:3696-3744 (commit 1c33058), GPL-3.0
    /// <summary>
    /// ACMD_FUNC(raise) / ACMD_FUNC(raisemap): each dead online player (raisemap: on the GM's map) gets status_revive
    /// 100 / 100, clif_skill_nodamage ALL_RESURRECTION 4 and "Mercy has been shown." (msg 63, to that player); then the GM
    /// gets "Mercy has been granted." (msg 64). The GM's own msg 63 comes first in the reply.
    /// </summary>
    private Result Raise(CallContext ctx, bool mapOnly)
    {
        var self = "";
        var here = mapOnly && api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } gm } ? gm.Position.Map : null;
        foreach (var cid in OnlineChars(ctx))
        {
            var who = ctx with { Subject = cid };
            if (api.Player.Get(ctx, cid) is not { Ok: true, Value: { } pl }) continue;
            if (mapOnly && !string.Equals(pl.Position.Map, here, StringComparison.OrdinalIgnoreCase)) continue;
            if (!api.Player.Revive(who, 100, 100).Ok) continue; // pc_isdead
            api.Unit.SkillEffect(who, 0, "ALL_RESURRECTION", 4);
            if (cid == ctx.Subject) self = M(63);
            else api.Unit.DisplayMessage(ctx, pl.Name, M(63)); // Mercy has been shown.
        }
        return new(true, Join(self, M(64))); // Mercy has been granted.
    }

    // Ported from rathena src/map/atcommand.cpp:1270-1278 (commit 1c33058), GPL-3.0
    private Result Kill(CallContext ctx)
    {
        var r = api.Player.Kill(ctx);
        return r.Ok || r.Code == ResultCode.Unavailable ? new(true, M(13)) : Failed(r); // You've died.
    }

    // Ported from rathena src/map/atcommand.cpp:1462-1545 (commit 1c33058), GPL-3.0
    /// <summary>
    /// ACMD_FUNC(item): @item &lt;name/ID[:name/ID...]&gt; [quantity]; a quoted name may contain spaces. @itembound (the same
    /// ACMD_FUNC, atcommand.cpp:1474-1487, ACMD_DEF2 at 11533) needs the quantity and a bound type 1-4 as well.
    /// </summary>
    private Result Item(CallContext ctx, string message, bool bound)
    {
        List<string> v;
        var boundType = 0; // BOUND_NONE
        if (bound)
        {
            if (message.Length == 0
                || (Scan.Sscanf(message, "\"%99[^\"]\" %11d %11d", out v) < 3 && Scan.Sscanf(message, "%99s %11d %11d", out v) < 3))
                return new(false, Join(M(295), M(298))); // Please enter an item name or ID (usage: @item <item name/ID> <quantity> <bound type>). / Invalid bound type
            boundType = Scan.Int(v, 2);
            if (boundType is <= 0 or >= 5) return new(false, M(298)); // bound <= BOUND_NONE || bound >= BOUND_MAX: Invalid bound type
        }
        else if (message.Length == 0
            || (Scan.Sscanf(message, "\"%99[^\"]\" %11d", out v) < 1 && Scan.Sscanf(message, "%99s %11d", out v) < 1))
            return new(false, M(983)); // Please enter an item name or ID (usage: @item <item name/ID> <quantity>).
        var ids = new List<int>();
        foreach (var name in v[0].Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var id = api.Inventory.FindItem(ctx, name);
            if (!id.Ok) return new(false, M(19)); // Invalid item ID or name.
            ids.Add(id.Value);
        }
        var number = Scan.Int(v, 1);
        if (number <= 0) number = 1;
        // atcommand.cpp:1519-1541. get_count is set once and only ever lowered to 1: after a non-stackable item the
        // stackable items later in the list are also made one by one (as rathena does).
        var getCount = number;
        var flag = false; // the last pc_additem failed; pet_create_egg leaves it as it was
        foreach (var id in ids)
        {
            // Check if it's stackable.
            if (api.Inventory.ItemInfo(ctx, id) is { Ok: true, Value.Stackable: false }) getCount = 1;
            var failures = 0;
            for (var i = 0; i < number; i += getCount)
            {
                // if not pet egg
                if (api.Pet.CreateEgg(ctx, id).Ok) continue;
                // pc_additem of get_count (identify 1, bound = the @itembound type or 0); a failure is told by
                // clif_additem(sd, 0, 0, flag) (ScriptUnits.GiveItems, which tries pet_create_egg again: it fails again
                // with nothing changed)
                var r = api.Unit.GiveItem(ctx, new ItemGrant(id, getCount, Bound: boundType));
                if (r.Code is ResultCode.NoSubject or ResultCode.NotPermitted) return Failed(r);
                flag = !r.Ok;
                // rathena goes on with the loop after a failure. A failed pc_additem or pet_create_egg changes
                // nothing, so each later pass fails the same way and sends the same packet; after
                // MaxRepeatedItemFailures of them the rest are left out, so that @item <equipment> 2000000000 does
                // not run two billion passes on the map queue (review I13).
                if (flag && ++failures >= MaxRepeatedItemFailures) break;
            }
        }
        // atcommand.cpp:1543-1545: "Item created." only when the last pc_additem worked; the command returns 0 either way
        return new(true, flag ? "" : M(18)); // Item created.
    }

    /// <summary>The most failure packets one item of @item sends (rathena has no limit; see Item).</summary>
    private const int MaxRepeatedItemFailures = 200;

    // Ported from rathena src/map/atcommand.cpp:9935-9998 (commit 1c33058), GPL-3.0
    /// <summary>ACMD_FUNC(delitem): @delitem &lt;name/ID&gt; &lt;quantity&gt; removes up to quantity.</summary>
    private Result DelItem(CallContext ctx, string message)
    {
        if (message.Length == 0
            || (Scan.Sscanf(message, "\"%99[^\"]\" %11d", out var v) < 2 && Scan.Sscanf(message, "%99s %11d", out v) < 2)
            || Scan.Int(v, 1) < 1)
            return new(false, M(1355)); // Please enter an item name/ID, a quantity, and a player name (usage: #delitem <player> <item_name_or_ID> <quantity>).
        var id = api.Inventory.FindItem(ctx, v[0]);
        if (!id.Ok) return new(false, M(19)); // Invalid item ID or name.
        var total = Scan.Int(v, 1);
        var have = api.Inventory.Count(ctx, id.Value);
        if (!have.Ok) return Failed(new(have.Code));
        var take = Math.Min(have.Value, total);
        if (take > 0)
        {
            var r = api.Inventory.Take(ctx, new ItemAmount(id.Value, take));
            if (!r.Ok) return Failed(r);
        }
        // notify target: "%d item(s) removed by a GM." to sd->fd (atcommand.cpp:9973-9975). For @delitem that is the
        // caller, so it comes first in the reply; for "#delitem <player>" it goes to that player.
        var notice = F(113, take);
        var self = "";
        if (api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } target } && target.AccountId != ctx.Caller.AccountId)
            api.Unit.DisplayMessage(ctx, target.Name, notice);
        else self = notice;
        // notify source; the command returns 0 in every case, so a miss is not followed by "%s failed."
        if (take == 0) return new(true, Join(self, M(116))); // Character does not have the specified item.
        return take < total
            ? new(true, Join(self, F(115, take, take, total))) // %d item(s) removed. Player had only %d on %d items.
            : new(true, Join(self, F(114, total))); // %d item(s) removed from the player.
    }

    // Ported from rathena src/map/atcommand.cpp:1646-1659 (commit 1c33058), GPL-3.0
    private Result ItemReset(CallContext ctx)
    {
        var r = api.Player.ResetItems(ctx);
        return r.Ok ? new(true, M(20)) : Failed(new(r.Code)); // All of your items have been removed.
    }

    // Ported from rathena src/map/atcommand.cpp:1003-1060 (ACMD_FUNC(jobchange)) (commit 1c33058), GPL-3.0
    // Left out: job names (job_name() / msg_txt table): only "<job id> {<upper>}" numbers are read; the dummy-job refusal
    // (JOB_KNIGHT2 and similar mounts) is left to pc_jobchange.
    private Result JobChange(CallContext ctx, string message)
    {
        var parts = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !int.TryParse(parts[0], out var job))
            return new(false, _msg.AtcommandHelp("jobchange") ?? ""); // atcommand_help_string(command): conf/atcommands.yml Help
        var upper = parts.Length > 1 && int.TryParse(parts[1], out var u) ? u : 0;
        var r = api.Skill.JobChange(ctx, job, upper);
        return r.Code switch
        {
            ResultCode.Ok => new(true, M(12)), // Your job has been changed.
            ResultCode.NoSubject or ResultCode.NotPermitted => Failed(new(r.Code)),
            _ => new(false, M(155)), // You are unable to change your job.
        };
    }

    // Ported from rathena src/map/atcommand.cpp:2873-2915 (ACMD_FUNC(skillpoint)) (commit 1c33058), GPL-3.0
    private Result SkillPoint(CallContext ctx, string message)
    {
        var point = Scan.Atoi(message);
        if (point == 0) return new(false, M(1011)); // Please enter a number (usage: @skpoint <number of points>).
        var r = api.Skill.AddSkillPoints(ctx, point);
        if (r.Ok) return new(true, M(175)); // Number of skill points changed.
        if (r.Code == ResultCode.Unavailable)
            return new(false, point < 0 ? M(41) : M(149)); // Unable to decrease / Impossible to increase the number/value.
        return Failed(new(r.Code));
    }

    // Ported from rathena src/map/atcommand.cpp:2922-2943 (commit 1c33058), GPL-3.0
    /// <summary>ACMD_FUNC(zeny): @zeny &lt;amount&gt;; taking more than the player has takes everything.</summary>
    private Result Zeny(CallContext ctx, string message)
    {
        var zeny = Scan.Atoi(message);
        if (zeny == 0) return new(false, M(1012)); // Please enter an amount (usage: @zeny <amount>).
        if (zeny < 0)
        {
            var me = api.Player.Get(ctx, ctx.Subject);
            if (!me.Ok) return new(false, M(3));
            if (me.Value!.Zeny < -zeny) zeny = -me.Value.Zeny;
            if (zeny == 0) return new(true, M(176)); // pc_payzeny(sd, 0) succeeds: Current amount of zeny changed.
        }
        var r = api.Player.AddZeny(ctx, zeny);
        if (r.Code == ResultCode.NotEnoughZeny) return new(false, M(41)); // Unable to decrease the number/value.
        return r.Ok ? new(true, M(176)) : Failed(new(r.Code)); // Current amount of zeny changed.
    }

    // Ported from rathena src/map/atcommand.cpp:1664-1800 (ACMD_FUNC(baselevelup), ACMD_FUNC(joblevelup)) (commit 1c33058), GPL-3.0
    private Result Level(CallContext ctx, string message, bool job)
    {
        var level = Scan.Atoi(message);
        if (level == 0)
            return new(false, job ? M(987) : M(986)); // Please enter a level adjustment (usage: ...).
        var me = api.Player.Get(ctx, ctx.Subject);
        if (!me.Ok) return new(false, M(3));
        var cur = job ? me.Value!.JobLevel : me.Value!.BaseLevel;
        if (level < 0 && cur == 1) return new(false, job ? M(159) : M(158)); // Job / Base level can't go any lower.
        var target = (int)Math.Clamp((long)cur + level, 1, int.MaxValue);
        var done = level > 0
            ? job ? M(24) : M(21) // Job / Base level raised.
            : job ? M(25) : M(22); // Job / Base level lowered.
        // the message goes out in the middle of the command (atcommand.cpp:1697, 1719, 1768, 1782): to a GM in chat from
        // inside the call, ahead of the status updates
        var midway = ShowsMidway(ctx);
        var r = job ? api.Player.SetJobLevel(ctx, target, midway ? done : null) : api.Player.SetBaseLevel(ctx, target, midway ? done : null);
        if (r.Code == ResultCode.Unavailable)
            return new(false, job ? M(23) : M(47)); // Job / Base level can't go any higher.
        if (!r.Ok) return Failed(new(r.Code));
        return new(true, midway ? "" : done);
    }

    /// <summary>
    /// A line the command prints in its middle (clif_displaymessage(fd, ...) before its last packets) is sent from inside
    /// the Game API call when a GM with a character online typed it, or a script ran it for an attached player who is
    /// online (atcommand_sub uses that player's fd, script.cpp:15739-15744); for MCP and scripts without a player it stays
    /// the reply.
    /// </summary>
    private bool ShowsMidway(CallContext ctx) => ctx.Caller.Kind switch
    {
        CallerKind.Gm => api.Player.CharOfAccount(ctx, ctx.Caller.AccountId).Ok,
        // a script's "#command <name>": the attached player's account rides on the caller (GmCommands.Sweep.cs)
        CallerKind.NpcScript when ctx.Caller.AccountId != 0 => api.Player.CharOfAccount(ctx, ctx.Caller.AccountId).Ok,
        CallerKind.NpcScript => ctx.Subject != 0 && api.Player.Get(ctx, ctx.Subject).Ok,
        _ => false,
    };

    // Ported from rathena src/map/atcommand.cpp:3027-3085 (commit 1c33058), GPL-3.0
    private Result AllStats(CallContext ctx, string message)
    {
        var value = Scan.Sscanf(message, "%11d", out var v) < 1 ? 0 : Scan.Int(v, 0);
        var r = api.Player.AdjustAllStats(ctx, value);
        if (r.Code == ResultCode.Unavailable)
            return new(false, value < 0 ? M(177) : M(178)); // You cannot decrease / increase that stat anymore.
        return r.Ok ? new(true, M(84)) : Failed(new(r.Code)); // All stats changed!
    }

    // Ported from rathena src/map/atcommand.cpp:2310-2415 (commit 1c33058), GPL-3.0
    /// <summary>
    /// ACMD_FUNC(monster): @monster &lt;name/ID&gt; [number [display name]], or with the display name first
    /// ("name" monster number, monster "name" number, name monster number).
    /// </summary>
    private Result Monster(CallContext ctx, string message, int size)
    {
        var ask = M(80); // Give the display name or monster name/id please.
        if (message.Length == 0) return new(false, ask);
        string name = "", monster;
        int number;
        if (Scan.Sscanf(message, "\"%23[^\"]\" %23s %11d", out var v) > 1)
            (name, monster, number) = (v[0], v[1], Scan.Int(v, 2));
        else if (Scan.Sscanf(message, "%23s \"%23[^\"]\" %11d", out v) > 1)
            (monster, name, number) = (v[0], v[1], Scan.Int(v, 2));
        else if (Scan.Sscanf(message, "%23s %11d %23s", out v) is var count && count > 1)
            (monster, number, name) = (v[0], Scan.Int(v, 1), count < 3 ? "" : v[2]);
        else if (Scan.Sscanf(message, "%23s %23s %11d", out v) > 1)
            (name, monster, number) = (v[0], v[1], Scan.Int(v, 2));
        else if (Scan.Sscanf(message, "%23s", out v) > 0)
            (monster, number) = (v[0], 0);
        else return new(false, ask);

        var mob = api.Monster.Find(ctx, monster);
        if (!mob.Ok) return new(false, M(40)); // Invalid monster ID or name.
        if (mob.Value == MobIdEmperium) return new(false, M(83)); // Monster 'Emperium' cannot be spawned.
        if (number <= 0) number = 1;
        if (name.Length == 0) name = "--ja--";
        if (spawnQuantityLimit > 0 && number > spawnQuantityLimit) number = spawnQuantityLimit;
        var me = api.Player.Get(ctx, ctx.Subject);
        if (!me.Ok) return new(false, M(3));
        var range = (int)Math.Sqrt(number) + 2; // calculation of an odd number (+ 4 area around)
        var pos = me.Value!.Position;
        // parent_cmd monstersmall: SZ_MEDIUM ("This is just gorgeous"), monsterbig: SZ_BIG, else SZ_SMALL (atcommand.cpp:2380-2387)
        var r = api.Monster.Spawn(ctx, new MonsterSpawn(pos.Map, pos.X, pos.Y, mob.Value.ToString(), number, name, range, Size: size));
        if (!r.Ok) return Failed(new(r.Code));
        var spawned = r.Value!.Count;
        if (spawned == 0) return new(false, M(40)); // Invalid monster ID or name.
        return new(true, spawned == number ? M(39) : F(240, spawned)); // All monsters summoned! / %d monster(s) summoned!
    }

    // Ported from rathena src/map/atcommand.cpp:2440-2462 (commit 1c33058), GPL-3.0
    /// <summary>ACMD_FUNC(killmonster): @killmonster [map]; an unknown map means the caller's map.</summary>
    private Result KillMonster(CallContext ctx, string message, bool drops)
    {
        string? map = null;
        if (Scan.Sscanf(message, "%15s", out var v) >= 1 && api.World.GetMap(ctx, v[0]).Ok) map = v[0];
        if (map is null)
        {
            var me = api.Player.Get(ctx, ctx.Subject);
            if (!me.Ok) return new(false, M(3));
            map = me.Value!.Position.Map;
        }
        var r = api.Monster.KillAll(ctx, map, drops);
        return r.Ok ? new(true, M(165)) : Failed(new(r.Code)); // All monsters killed!
    }
}
