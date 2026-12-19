// Runs the @ / # commands of L2 plugins (code review §5 Wave 3, Core/Data/PluginCommands.cs) in front of the built-in
// GM commands, for the chat path (GmChatDispatcher, after its groups.yml checks) and for every other caller of
// IGmCommandRunner (MCP gm_command, script atcommand). A plugin command name can never be a rAthena command or alias,
// so nothing built in is shadowed; with no plugin command loaded every line goes straight to GmCommands. A #command
// acts on the named character like rAthena's charcommands (is_atcommand, atcommand.cpp:11995-12018: the command runs
// with that character's sd), and a failed command gets msg 154 "%s failed." after its reply like the built-in ones
// (atcommand.cpp:12101-12105). Written for ro_server.
using RoServer.Bootstrap;
using RoServer.Core.Data;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed class PluginCommandRouter(PlayerGroupDb groups, IGameApi api, IGmCommandRunner builtIn, MsgTable? messages = null) : IGmCommandRunner
{
    private readonly MsgTable _msg = messages ?? MsgTable.Empty;

    public Task<GmCommandResult> RunAsync(Caller caller, int callerCharId, string text)
    {
        if (groups.PluginCommands.IsEmpty || text.Length < 2 || text[0] is not ('@' or '#')) return builtIn.RunAsync(caller, callerCharId, text);
        var space = text.IndexOf(' ');
        var name = space < 0 ? text[1..] : text[1..space];
        return groups.PluginCommands.TryGet(name, out var command)
            ? RunPluginAsync(command, caller, callerCharId, text)
            : builtIn.RunAsync(caller, callerCharId, text);
    }

    private async Task<GmCommandResult> RunPluginAsync(PluginCommandEntry command, Caller caller, int callerCharId, string text)
    {
        var typed = text[..(text.IndexOf(' ') is var sp and >= 0 ? sp : text.Length)];
        string? target = null;
        var charId = callerCharId;
        string rest;
        if (text[0] == '#')
        {
            if (Scan.Sscanf(text, "%255s \"%23[^\"]\" %255[^\n]", out var v) < 2 && Scan.Sscanf(text, "%255s %23s %255[^\n]", out v) < 2)
                return new(false, _msg.Format(1388, '#')); // Charcommand failed (usage: %c<command> <char name> <parameters>).
            var found = api.Player.GetByName(new CallContext(caller), v[1]); // map_nick2sd(charname, true)
            if (!found.Ok) return new(false, _msg.Format(1389, typed)); // %s failed. Player not found.
            target = v[1];
            charId = found.Value!.CharId;
            rest = v.Count > 2 ? v[2] : "";
        }
        else rest = text.IndexOf(' ') is var at and >= 0 ? text[(at + 1)..] : "";
        var call = new PluginCommand(command.Name, charId, target, rest.Split(' ', StringSplitOptions.RemoveEmptyEntries), text,
            new CallContext(caller, charId));
        var r = await command.Run(call);
        var message = r.Message ?? "";
        if (r.Success) return new(true, message);
        var failed = _msg.Format(154, typed); // %s failed.
        return new(false, message.Length == 0 ? failed : message + "\n" + failed);
    }
}
