// PRD §9.4 V4: which bytecode of which NPC ran. Not in rAthena: the interpreter (ScriptVm.Run) marks the source line
// of every op it executes, and jump_zero (the branch of if / for / while / do, Commands/JumpZero.cs) marks which way
// it went. Off unless RO_SCRIPT_COVERAGE names a file; then every script parsed is registered, and the counts are
// written to that file as JSON every 30 seconds and when the process exits (a gate may kill the server).
// ro_server/tools/gate/npc_coverage.py reads the file and reports per NPC and town.
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace RoServer.Scripting.Rathena;

public static class ScriptCoverage
{
    private sealed class Entry
    {
        public required ScriptCode Code;
        /// <summary>Per index of ScriptCode.LinePositions: ran.</summary>
        public required bool[] Ran;
        /// <summary>The label each jump_zero goes to when its value is 0; static, from the bytecode.</summary>
        public required int[] BranchTargets;
        /// <summary>Where each jump_zero call starts (for its source line).</summary>
        public required int[] BranchAt;
        /// <summary>label -> bit 1: jumped (the condition was false), bit 2: went on.</summary>
        public readonly ConcurrentDictionary<int, int> Taken = new();
    }

    private static readonly ConditionalWeakTable<ScriptCode, Entry> ByCode = new();
    private static readonly ConcurrentQueue<Entry> All = new();
    private static readonly string? Path = Environment.GetEnvironmentVariable("RO_SCRIPT_COVERAGE") is { Length: > 0 } p ? p : null;
    private static Timer? _flush;

    /// <summary>Recording is on (RO_SCRIPT_COVERAGE set).</summary>
    public static bool On { get; } = Path is not null;

    /// <summary>A script parsed (ScriptParser): known from now on, run or not. jumpZero: the string id of jump_zero.</summary>
    public static void Register(ScriptCode code, int jumpZero)
    {
        if (!On) return;
        var (targets, at) = BranchSites(code.Code, jumpZero);
        var e = new Entry { Code = code, Ran = new bool[code.LinePositions.Length], BranchTargets = targets, BranchAt = at };
        ByCode.AddOrUpdate(code, e);
        All.Enqueue(e);
        if (_flush is null)
        {
            lock (All)
            {
                if (_flush is null)
                {
                    _flush = new Timer(_ => Write(), null, 30_000, 30_000);
                    AppDomain.CurrentDomain.ProcessExit += (_, _) => Write();
                }
            }
        }
    }

    /// <summary>Every script parsed since recording started (a coverage run's NPC variable snapshots, ScriptVarSnapshots).</summary>
    public static IEnumerable<ScriptCode> Codes => All.Select(e => e.Code);

    /// <summary>The interpreter is about to run the op at pos.</summary>
    public static void At(ScriptCode code, int pos)
    {
        if (!ByCode.TryGetValue(code, out var e) || e.Ran.Length == 0) return;
        var i = Array.BinarySearch(code.LinePositions, pos);
        if (i < 0) i = ~i - 1;
        if (i >= 0) e.Ran[i] = true;
    }

    /// <summary>jump_zero ran: to its label (jumped) or on.</summary>
    public static void Branch(ScriptCode code, int label, bool jumped)
    {
        if (!ByCode.TryGetValue(code, out var e)) return;
        e.Taken.AddOrUpdate(label, jumped ? 1 : 2, (_, v) => v | (jumped ? 1 : 2));
    }

    /// <summary>
    /// The labels of the jump_zero calls in the bytecode: C_NAME jump_zero, C_ARG, the condition, the label as C_POS,
    /// C_FUNC (script.cpp parse_syntax: "jump_zero(cond, label)"). Nested calls in the condition are skipped by depth.
    /// </summary>
    private static (int[] Targets, int[] At) BranchSites(byte[] code, int jumpZero)
    {
        List<int> sites = [], at = [];
        if (jumpZero <= 0) return ([], []);
        var i = 0;
        int depth = -1, lastPos = -1, start = 0;
        try
        {
            while (i < code.Length)
            {
                var opAt = i;
                var op = Disassembler.GetCom(code, ref i);
                switch (op)
                {
                    case COp.C_INT: Disassembler.GetNum(code, ref i); break;
                    case COp.C_POS:
                        if (depth == 1) lastPos = Disassembler.GetValue(code, i);
                        i += 3;
                        break;
                    case COp.C_NAME:
                        if (depth < 0 && Disassembler.GetValue(code, i) == jumpZero) { depth = 0; lastPos = -1; start = opAt; }
                        i += 3;
                        break;
                    case COp.C_STR: i = Array.IndexOf(code, (byte)0, i) + 1; break;
                    case COp.C_ARG: if (depth >= 0) depth++; break;
                    case COp.C_FUNC:
                        if (depth > 0 && --depth == 0)
                        {
                            if (lastPos >= 0) { sites.Add(lastPos); at.Add(start); }
                            depth = -1;
                        }
                        break;
                }
            }
        }
        catch (IndexOutOfRangeException) { } // a truncated buffer: what was found so far
        return ([.. sites], [.. at]);
    }

    private static readonly object WriteLock = new();

    /// <summary>The counts so far as JSON (RO_SCRIPT_COVERAGE): one entry per script, run or not.</summary>
    public static void Write()
    {
        if (Path is null) return;
        lock (WriteLock)
        {
            var list = new List<object>();
            foreach (var e in All)
            {
                var c = e.Code;
                var lines = c.LineNumbers.Distinct().ToArray();
                var ran = new SortedSet<int>();
                for (var i = 0; i < e.Ran.Length; i++) if (e.Ran[i]) ran.Add(c.LineNumbers[i]);
                list.Add(new
                {
                    file = c.File, line = c.Line, size = c.Size, lines = lines.Length, ran = ran.ToArray(),
                    branches = e.BranchTargets.Length,
                    taken = e.BranchTargets.Select(t => e.Taken.TryGetValue(t, out var v) ? v : 0).ToArray(),
                    branchLines = e.BranchAt.Select(c.LineAt).ToArray(),
                    allLines = lines,
                });
            }
            var tmp = Path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new { scripts = list }));
            File.Move(tmp, Path, overwrite: true);
        }
    }
}
