// The @ / # part of a chat line (is_atcommand type 1, rathena src/map/atcommand.cpp:11941-12107, commit 1c33058,
// GPL-3.0), moved here from Network/MapServer.cs OnChat (code review §6.2 Wave 1 Step 2) with no change in what it does
// or the order of its checks: atcommand_disable_npc, MF_NOCOMMAND, the #command character name, PCBLOCK_COMMANDS,
// bindatcmd, a command rAthena does not have (msg 153 and the suggestions), groups.yml and DisableCmdDead; a command that
// succeeded goes to the GM command log (atcommand.cpp:12105-12106, Core/World/AtCommandLog.cs).
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Modules.Gm;

/// <param name="commands">Runs a command the group may use (GmCommands).</param>
public sealed class GmChatDispatcher(GameWorld world, IGameApi api, IGmCommandRunner commands) : IGmCommandDispatcher
{
    /// <summary>The Game API's GM level for GM commands (Permissions: GM level 10+).</summary>
    private const int GmCommandLevel = 10;

    public async Task<bool> TryHandleChatAsync(Player p, string message)
    {
        if (message.Length == 0) return false;
        // is_atcommand type 1 (atcommand.cpp:11941-12107), in its order
        var groups = world.Data.Groups;
        var level = groups.Level(p.GroupId);
        // atcommand.cpp:11960-11962: in an NPC script (sd->npc_id) a command is normal chat while
        // disable_atcommand_on_npc is set: script_attach_state sets it from atcommand_disable_npc (conf/battle/gm.conf:53)
        // unless the group has command_enable (script.cpp:4364), and clears it when the script ends (script.cpp:4315).
        // Local batch 35; the flag follows the group of the moment, not the one when the script started (inference: the same
        // unless the group changes during a dialog).
        if (world.NpcScripts?.IsBusy(p.CharId) == true && world.Data.Battle.Get("atcommand_disable_npc", 1) != 0
            && !p.HasPermission(groups, PcPermission.EnableCommand))
            return false;
        // atcommand.cpp:11964-11966: SC_NOCHAT with MANNER_NOCOMMAND swallows every line, command or chat (live batch 44)
        if (Core.Status.Manner.Blocks(p, Core.Status.Manner.NoCommand)) return true;
        if (message[0] != '@' && message[0] != '#') return false;
        // MF_NOCOMMAND (atcommand.cpp:11976-11982): msg 143, and the line is then shown as normal chat (return false)
        if ((p.Map ?? p.PendingMap)?.Name is { } mapName && level < world.MapFlags.Get(mapName, Core.World.MapFlags.NoCommand))
        {
            p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(world.Data.Msg(143)) }); // Commands are disabled on this map.
            return false;
        }
        var isChar = message[0] == '#';
        var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var name = words[0][1..];
        // atcommand.cpp:11995-12014: a #command without a character name; group level 0 sees it as chat when the
        // command does not exist or the group cannot use it, the others get msg 1388 (from GmCommands)
        List<string>? charArgs = null;
        var noName = isChar && Scan.Sscanf(message, "%255s \"%23[^\"]\" %255[^\n]", out charArgs) < 2
                             && Scan.Sscanf(message, "%255s %23s %255[^\n]", out charArgs) < 2;
        if (noName && level == 0 && (!groups.CommandExists(name) || !groups.CanUseCommand(p.GroupId, name, charCommand: true))) return false;
        // atcommand.cpp:12013-12018: map_nick2sd(charname) before anything else, for every group level
        if (isChar && !noName && !api.Player.GetByName(new CallContext(Caller.System), charArgs![1]).Ok)
        {
            p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(world.Data.Msg(1389).Replace("%s", charArgs[0])) }); // %s failed. Player not found.
            return true;
        }
        // atcommand.cpp:12026-12027: IDLE_ATCOMMAND, once the #command found its character (msg 1388 above returns first)
        if (!noName) PlayerIdle.Touch(p, PlayerIdle.AtCommand, world.Data.Battle);
        if ((ScriptUnits.BlockOf(p) & ScriptUnits.PcBlockCommands) != 0) // is_atcommand: PCBLOCK_COMMANDS (atcommand.cpp:12041-12045)
        {
            p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(world.Data.Msg(154).Replace("%s", words[0])) }); // %s failed.
            return true;
        }
        // @commands (script based): bindatcmd (atcommand.cpp:12047-12060)
        if (world.NpcScripts is { } npcScripts && npcScripts.AtCommand(p.CharId, level, message)) return true;
        // atcommand.cpp:12062-12071: a command rAthena does not have is chat for group level 0 and msg 153 for the
        // others, then atcommand_get_suggestions (feature.atcommand_suggestions, off in conf/battle/feature.conf:20)
        if (!noName && groups.Loaded && !groups.CommandExists(name))
        {
            if (level == 0) return false;
            p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(world.Data.Msg(153).Replace("%s", words[0])) }); // %s is Unknown Command.
            var suggestion = Core.Data.AtCommandSuggestions.Suggest(world.Data.Battle, groups, name,
                c => groups.CanUseCommand(p.GroupId, c, isChar), world.Data.Msg(205)); // Maybe you meant:
            foreach (var line in suggestion?.Split('\n') ?? []) // clif_displaymessage: one packet per non-empty line
                if (line.Length > 0) p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(line) });
            return true;
        }
        // type 1: info->at_groups / char_groups (atcommand.cpp:12086-12089): a command the group cannot use is
        // sent as normal chat (groups.yml Commands / CharCommands, all_commands)
        if (noName || groups.CanUseCommand(p.GroupId, name, isChar))
        {
            if (!noName && p.IsDead && p.HasPermission(groups, PcPermission.DisableCmdDead))
            {
                p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(world.Data.Msg(1393)) }); // You can't use commands while dead
                return true;
            }
            // the group may use the command, so the Game API takes the call as a GM's (its GM level 10 rule stands in
            // for groups.yml there); groups 10 and up keep their own level
            var callerLevel = groups.Loaded ? Math.Max(p.GroupId, GmCommandLevel) : p.GroupId;
            var r = await commands.RunAsync(Caller.Gm(p.AccountId, callerLevel), p.CharId, message);
            foreach (var line in r.Message.Split('\n')) // clif_displaymessage: one packet per non-empty line
                if (line.Length > 0) p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(line) });
            // "Log only if successful.": log_atcommand(sd, is_atcommand ? atcmd_msg : message), both the line as typed
            // (atcommand.cpp:12105-12106)
            if (r.Ok) AtCommandLog.Write(world, p, message);
            return true;
        }
        return false;
    }
}
