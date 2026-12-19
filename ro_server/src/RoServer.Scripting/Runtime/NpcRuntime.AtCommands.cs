// Script-bound @commands (bindatcmd / unbindatcmd) and addrid's extra runs of a script.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:23010-23053 BUILDIN_FUNC(bindatcmd), 23055-23083 BUILDIN_FUNC(unbindatcmd)
//  - src/map/atcommand.cpp:11941-12080 is_atcommand: the binding check (type 1; @command: group level >= level, the
//    event runs for the player; #command "<char name>" or <char name>: group level >= level2, it runs for that player)
//  - src/map/npc.cpp npc_do_atcmd_event (.@atcmd_command$, .@atcmd_parameters$[], .@atcmd_numparameters)
//  - src/map/script.cpp:13390-13502 BUILDIN_FUNC(addrid): run_script(st->script, st->pos, sd->id, st->oid)
// Differences on purpose: the bound event and addrid's runs start on the player's map queue after the current job
// (rathena runs them inside the call); a player who already runs a script is skipped by addrid (no st->bk_st) and
// gets the bound event queued, like npc_do_atcmd_event.
// The usage / not-found messages of a #command are sent only for a bound command (the others go on to the GM
// commands, which answer for themselves).
using System.Collections.Concurrent;
using System.Text;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public sealed partial class NpcRuntime
{
    /// <summary>atcmd_binding_data: the event and the group levels for @ and #.</summary>
    private sealed record AtCommandBinding(string Event, int Level, int Level2);

    /// <summary>atcmd_binding, by command without its symbol (get_atcommandbind_byname compares case-insensitively).</summary>
    private readonly ConcurrentDictionary<string, AtCommandBinding> _atcmdBindings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The order of atcmd_binding[] (script.cpp:23025-23050): a new command goes last, a rebound one keeps its place,
    /// unbindatcmd compacts the list (23069-23083). @commands lists the bindings in this order.
    /// </summary>
    private readonly List<string> _atcmdOrder = [];

    /// <summary>bindatcmd: binds (or rebinds) the command to the event.</summary>
    public void BindAtCommand(string command, string eventName, int level, int level2)
    {
        lock (_atcmdOrder)
        {
            if (!_atcmdBindings.ContainsKey(command)) _atcmdOrder.Add(command);
            _atcmdBindings[command] = new AtCommandBinding(eventName, level, level2);
        }
    }

    /// <summary>unbindatcmd: false when the command was not bound.</summary>
    public bool UnbindAtCommand(string command)
    {
        lock (_atcmdOrder)
        {
            if (!_atcmdBindings.TryRemove(command, out _)) return false;
            _atcmdOrder.RemoveAll(c => string.Equals(c, command, StringComparison.OrdinalIgnoreCase));
            return true;
        }
    }

    /// <summary>atcmd_binding[0..atcmd_binding_count): command (as bound), level, level2.</summary>
    public IReadOnlyList<(string Command, int Level, int Level2)> AtCommandBindings()
    {
        lock (_atcmdOrder)
            return _atcmdOrder.Select(c => _atcmdBindings.TryGetValue(c, out var b) ? (c, b.Level, b.Level2) : (c, int.MaxValue, int.MaxValue)).ToList();
    }

    /// <summary>
    /// is_atcommand's binding check for a player's chat line starting with '@': true when a binding took it (its event
    /// runs for the player with .@atcmd_command$, .@atcmd_parameters$ and .@atcmd_numparameters set).
    /// </summary>
    public bool AtCommand(int charId, int groupLevel, string message)
    {
        if (message.Length < 2 || message[0] is not ('@' or '#')) return false;
        var isAtcommand = message[0] == '@';
        var target = charId;
        var atcmdMsg = message;
        if (!isAtcommand)
        { // #command <char name> {<params>}
            var (n, cmd, charname, rest) = ParseCharCommand(message);
            if (!_atcmdBindings.TryGetValue(cmd.Length > 1 ? cmd[1..] : "", out var bound) || bound.Event.Length == 0
                || groupLevel < bound.Level2)
                return false;
            var ctx = new GameApi.CallContext(GameApi.Caller.Npc(0), charId);
            if (n < 2)
            {
                Tell(ctx, charId, "Charcommand failed (usage: #<command> <char name> <parameters>)."); // msg 1388
                return true;
            }
            if (_api.Player.GetByName(ctx, charname) is not { Ok: true, Value: { } ssd })
            {
                Tell(ctx, charId, $"{cmd} failed. Player not found."); // msg 1389
                return true;
            }
            target = ssd.CharId;
            atcmdMsg = n > 2 ? $"{cmd} {rest}" : cmd;
        }
        var space = atcmdMsg.IndexOf(' ');
        var command = space < 0 ? atcmdMsg : atcmdMsg[..space]; // sscanf "%255s %255[^\n]": the symbol stays on the command
        var parameters = space < 0 ? "" : atcmdMsg[(space + 1)..].TrimStart(' ');
        if (!_atcmdBindings.TryGetValue(command[1..], out var b) || b.Event.Length == 0
            || groupLevel < (isAtcommand ? b.Level : b.Level2))
            return false;
        // Check if self or character invoking; if self == character invoked, then self invoke.
        _scheduler.Post(target, () => AtCommandEvent(target, command, parameters, b.Event));
        return true;
    }

    /// <summary>
    /// The two sscanf of a #command: "%255s \"%23[^\"]\" %255[^\n]", else "%255s %23s %255[^\n]". N = fields read.
    /// </summary>
    public static (int N, string Command, string CharName, string Params) ParseCharCommand(string message)
    {
        static (int, string, string, string) Scan(string m, bool quoted)
        {
            var i = 0;
            while (i < m.Length && m[i] == ' ') i++;
            var s0 = i;
            while (i < m.Length && m[i] != ' ') i++;
            var cmd = m[s0..i];
            if (cmd.Length == 0) return (0, "", "", "");
            while (i < m.Length && m[i] == ' ') i++;
            string name;
            if (quoted)
            {
                if (i >= m.Length || m[i] != '"') return (1, cmd, "", "");
                var close = m.IndexOf('"', i + 1);
                if (close < 0 || close == i + 1) return (1, cmd, "", "");
                name = m[(i + 1)..close];
                i = close + 1;
                // the format's space after the quote matches any run of spaces (or none)
            }
            else
            {
                var n0 = i;
                while (i < m.Length && m[i] != ' ') i++;
                name = m[n0..i];
                if (name.Length == 0) return (1, cmd, "", "");
            }
            if (name.Length > 23) name = name[..23];
            while (i < m.Length && m[i] == ' ') i++;
            var rest = m[i..];
            var nl = rest.IndexOf('\n');
            if (nl >= 0) rest = rest[..nl];
            return rest.Length > 0 ? (3, cmd, name, rest) : (2, cmd, name, "");
        }
        var r = Scan(message, true);
        return r.Item1 >= 2 ? r : Scan(message, false);
    }

    private void Tell(GameApi.CallContext ctx, int charId, string text)
    {
        if (_api.Player.Get(ctx, charId) is { Ok: true, Value: { } me }) _api.Unit.DisplayMessage(ctx, me.Name, text);
    }

    /// <summary>npc_do_atcmd_event.</summary>
    private void AtCommandEvent(int charId, string command, string message, string eventName)
    {
        EventData? ev;
        lock (_gate) ev = _events.TryGet(CType.Bytes(eventName), out var e) && Live(e) ? e : null;
        if (ev is null)
        {
            _log($"npc_event: event not found [{eventName}]");
            return;
        }
        if (IsBusy(charId))
        { // Enqueue the event trigger.
            lock (_gate)
            {
                if (!_eventQueue.TryGetValue(charId, out var q)) _eventQueue[charId] = q = [];
                if (q.Count < MaxEventQueue)
                {
                    q.Add(eventName); // Event enqueued.
                    return;
                }
            }
            _log($"npc_event: player's event queue is full, can't add event '{eventName}' !");
            return;
        }
        if (_api.Npc.Get(new GameApi.CallContext(GameApi.Caller.Npc(ev.Npc.Id), charId), ev.Npc.Id) is { Ok: true, Value: { Enabled: false } })
        {
            Dequeue(charId); // Disabled npc, shouldn't trigger event.
            return;
        }
        // split atcmd parameters based on spaces (each at most 127 characters)
        var parameters = message.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Length > 127 ? p[..127] : p).ToList();
        Start(ev.Npc.Id, charId, ev.Pos, init: st =>
        {
            SetLocal(st, ".@atcmd_command$", 0, command);
            for (var i = 0; i < parameters.Count; i++) SetLocal(st, ".@atcmd_parameters$", (uint)i, parameters[i]);
            SetLocalNum(st, ".@atcmd_numparameters", parameters.Count);
        });
    }

    /// <summary>setd_sub_str for a .@ variable of the new state.</summary>
    private void SetLocal(ScriptState st, string name, uint index, string value)
    {
        var bytes = Encoding.Latin1.GetBytes(name);
        Vm.SetRegStr(st, 0, RegDb.Uid(Vm.Env.Str.Add(name), index), bytes, Encoding.Latin1.GetBytes(value), null);
    }

    /// <summary>setd_sub_num for a .@ variable of the new state.</summary>
    private void SetLocalNum(ScriptState st, string name, long value)
    {
        var bytes = Encoding.Latin1.GetBytes(name);
        Vm.SetRegNum(st, 0, RegDb.Uid(Vm.Env.Str.Add(name), 0), bytes, value, null);
    }

    /// <summary>
    /// addrid's run_script(st->script, st->pos, sd->id, st->oid): the running script's code from where it is now, for the
    /// player, on the player's map queue. False when the player already runs a script.
    /// </summary>
    public bool RunFrom(ScriptState st, int charId)
    {
        if (IsBusy(charId)) return false;
        var code = st.Script;
        var pos = st.Pos;
        var npcId = st.Oid;
        _scheduler.Post(charId, () => Start(npcId, charId, pos, code));
        return true;
    }
}
