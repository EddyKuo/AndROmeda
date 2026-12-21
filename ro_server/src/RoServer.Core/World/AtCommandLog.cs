// The GM command log (atcommandlog). Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/log.cpp:341-375 log_atcommand: only with log_config.commands (conf/log_athena.conf log_commands) and
//    pc_should_log_commands (the group's LogCommands, pc.cpp:13179-13181); one row of NOW(), account id, char id,
//    char name, map (mapindex_id2name, "" without a map) and the command, cut at 255 bytes (safestrnlen)
//  - sql-files/logs.sql:5-15 the table (db/migrations/0021_atcommandlog.sql here)
//  - the callers: src/map/atcommand.cpp:12105-12106 (is_atcommand, a command that succeeded: the line as typed),
//    src/map/clif.cpp:14810-14811 (right-click /kick on a monster: "/kick <name> (<class>)")
// Differences: the rows always go to table atcommandlog (rathena's sql_logs: no writes a text file, log_gm_db names the
// table); the row is written off the map actor, one after another (rathena runs the INSERT on the map thread).
// The time is the world's wall clock when the command ran (rathena: the database's NOW()).
using RoServer.Core.Units;

namespace RoServer.Core.World;

/// <summary>One row of table atcommandlog.</summary>
public sealed record AtCommandLogRow(DateTime Date, int AccountId, int CharId, string CharName, string Map, string Command);

/// <summary>Where the GM command log goes (RoServer.Modules.Persistence: PostgreSQL; tests: memory).</summary>
public interface IAtCommandLogStore
{
    Task WriteAsync(AtCommandLogRow row);
}

/// <summary>Keeps the rows in memory (tests).</summary>
public sealed class MemoryAtCommandLogStore : IAtCommandLogStore
{
    private readonly List<AtCommandLogRow> _rows = [];

    public IReadOnlyList<AtCommandLogRow> Rows { get { lock (_rows) return [.. _rows]; } }

    public Task WriteAsync(AtCommandLogRow row)
    {
        lock (_rows) _rows.Add(row);
        return Task.CompletedTask;
    }
}

public static class AtCommandLog
{
    private const int CommandLength = 255, NameLength = 24, MapNameLength = 11; // safestrnlen(message, 255), NAME_LENGTH, varchar(11)

    /// <summary>Where failed writes are reported.</summary>
    public static Action<string> Log { get; set; } = static m => Console.Error.WriteLine(m);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameWorld, Writer> Writers = new();

    /// <summary>log_atcommand(sd, message) for a player.</summary>
    public static void Write(GameWorld w, Player sd, string message) =>
        Write(w, sd.GroupId, sd.AccountId, sd.CharId, sd.Character.Name, (sd.Map ?? sd.PendingMap)?.Name ?? "", message);

    /// <summary>
    /// log_atcommand with the fields of a map_session_data: a script's atcommand without a player uses dummy_sd (group 99,
    /// account and char 0, the NPC's name and map, script.cpp:4871-4874, 15744-15768).
    /// </summary>
    public static void Write(GameWorld w, int groupId, int accountId, int charId, string charName, string map, string message)
    {
        if (!w.Data.Log.Commands || !w.Data.Groups.ShouldLogCommands(groupId)) return; // log.cpp:345-347
        if (w.AtCommandLogStore is not { } store) return;
        var row = new AtCommandLogRow(w.WallClock.GetLocalNow().DateTime, accountId, charId, Cut(charName, NameLength),
            Cut(map, MapNameLength), Cut(message, CommandLength));
        Writers.GetValue(w, _ => new Writer()).Run(() => store.WriteAsync(row));
    }

    /// <summary>
    /// log_atcommand for a script's atcommand / charcommand that succeeded (atcommand.cpp:12105-12106): the attached
    /// player, else dummy_sd: group 99, account and char 0, the NPC's name and map, or "script.cpp:15759" and no map
    /// without an NPC (script.cpp:4871-4874, 15744-15768). Called by GameServer's script atcommand runner.
    /// </summary>
    public static void WriteScriptCommand(GameWorld w, RoServer.GameApi.Caller caller, int charId, string text)
    {
        if (w.OnlineByChar(charId) is { } sd)
        {
            Write(w, sd, text);
            return;
        }
        var npc = caller.NpcId != 0 ? w.UnitAt(caller.NpcId)?.Unit as Npc : null;
        Write(w, 99, 0, 0, npc?.DisplayName ?? "script.cpp:15759", npc?.Map?.Name ?? "", text);
    }

    /// <summary>Waits for the queued rows (shutdown, tests).</summary>
    public static Task FlushAsync(GameWorld w) => Writers.GetValue(w, _ => new Writer()).Flush();

    /// <summary>
    /// At most <paramref name="max"/> bytes of the Latin-1 text (the client's code page), as rathena's strnlen; text that
    /// is not a byte string (a plugin command's) is never cut inside a surrogate pair, which the database's UTF-8 encoder
    /// refuses (R6-5).
    /// </summary>
    private static string Cut(string s, int max) => Primitives.ClientText.Cut(s, max);

    private sealed class Writer
    {
        private Task _last = Task.CompletedTask;
        private readonly Lock _gate = new();

        public void Run(Func<Task> write)
        {
            lock (_gate)
                _last = _last.ContinueWith(async _ =>
                {
                    try { await write().ConfigureAwait(false); }
                    catch (Exception e) { Log($"log_atcommand: write failed: {e.Message}"); }
                }, TaskScheduler.Default).Unwrap();
        }

        public Task Flush() { lock (_gate) return _last; }
    }
}
