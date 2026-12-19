// V2 (docs/2-dev/22-server/227-csharp-server-prd.md §9.4, M0-9): our disassembly of every NPC
// script/function definition next to rAthena's DEBUG_DISASM output, keyed by "file:line".
// rAthena's side comes from the map-server built by ro_server/docker/rathena-disasm.Dockerfile,
// whose patch prints "@@DISASM <file>:<line>" (the file/line given to parse_script,
// npc.cpp:4423 and 5176) before each block. Written for ro_server; the disassembler itself
// is the port in Rathena/Disassembler.cs.
using System.Security.Cryptography;
using System.Text;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting;

/// <summary>One compiled script: "file:line" of the definition and its normalised disassembly.</summary>
public sealed record DisasmBlock(string Key, string Text)
{
    /// <summary>The first 16 hex digits of SHA-256 over the Latin-1 bytes of <see cref="Text"/>.</summary>
    public string Hash => ScriptDisassemblyDump.Hash(Text);
}

public sealed record DisasmComparison(int Compared, IReadOnlyList<string> OnlyRathena, IReadOnlyList<string> OnlyOurs, IReadOnlyList<string> Different)
{
    public bool Identical => OnlyRathena.Count == 0 && OnlyOurs.Count == 0 && Different.Count == 0;
}

public static class ScriptDisassemblyDump
{
    public const string Header = "@@DISASM ";

    /// <summary>Every script and function definition that compiled, in load order (duplicates are not compiled again).</summary>
    public static List<DisasmBlock> FromLoad(NpcLoadResult load, bool foldNames = true)
    {
        var list = new List<DisasmBlock>();
        foreach (var d in load.Parser.Definitions)
        {
            if (d.Kind is not (NpcKind.Script or NpcKind.Function) || d.Script is null) continue;
            var text = CType.Latin1(Disassembler.Disassemble(d.Script.Code, load.Environment.Str));
            list.Add(new DisasmBlock($"{d.File}:{d.Line}", Normalize(text, foldNames)));
        }
        return list;
    }

    /// <summary>
    /// The blocks in a map-server log: each starts at a header line and ends at the first
    /// "C_NOP" line (parse_script always ends the code with C_NOP, script.cpp:2585). Lines in
    /// between that are not disassembly (a C_STR with a raw newline) stay in the block.
    /// Only blocks whose file is under npc/ are kept when <paramref name="npcOnly"/> is set.
    /// </summary>
    public static List<DisasmBlock> ParseRathenaLog(byte[] log, bool npcOnly = true, bool foldNames = true)
    {
        var list = new List<DisasmBlock>();
        string? key = null;
        var body = new StringBuilder();
        foreach (var raw in CType.Latin1(log).Replace("\r\n", "\n").Split('\n'))
        {
            // A progress line ("...\r", no newline) can come right before the header.
            var h = raw.IndexOf(Header, StringComparison.Ordinal);
            if (h == 0 || (h > 0 && raw[h - 1] == '\r' && key is null))
            {
                key = raw[(h + Header.Length)..];
                body.Clear();
                continue;
            }
            if (key is null) continue;
            body.Append(raw).Append('\n');
            var line = StripClearLine(raw);
            if (IsOpLine(line) && line.EndsWith(" C_NOP", StringComparison.Ordinal))
            {
                if (!npcOnly || key.StartsWith("npc/", StringComparison.Ordinal)) list.Add(new DisasmBlock(key, Normalize(body.ToString(), foldNames)));
                key = null;
            }
        }
        return list;
    }

    private static bool IsOpLine(string line) =>
        line.Length > 9 && line[6] == ' ' && line.AsSpan(7).StartsWith("C_") && !line.AsSpan(0, 6).ContainsAnyExcept("0123456789abcdef");

    private static string StripClearLine(string line) => line.Replace("\x1b[K", "", StringComparison.Ordinal);

    /// <summary>
    /// Removes rAthena's CL_CLL escape and lower-cases C_NAME operands: names are looked up
    /// case-insensitively (script.cpp calc_hash/add_str) and get_str prints the spelling seen
    /// first, which depends on everything loaded before (item, pet, achievement scripts).
    /// </summary>
    public static string Normalize(string text, bool foldNames = true)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = StripClearLine(raw);
            if (foldNames && line.Length > 14 && IsOpLine(line) && line.AsSpan(7).StartsWith("C_NAME ")) line = line[..14] + line[14..].ToLowerInvariant();
            sb.Append(line).Append('\n');
        }
        // Split leaves one empty item after the final newline.
        return sb.ToString(0, sb.Length - 1);
    }

    public static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.Latin1.GetBytes(text)))[..16];

    public static DisasmComparison Compare(IReadOnlyList<DisasmBlock> rathena, IReadOnlyList<DisasmBlock> ours) =>
        Compare(rathena.Select(b => (b.Key, b.Hash)).ToList(), ours);

    public static DisasmComparison Compare(IReadOnlyList<(string Key, string Hash)> rathena, IReadOnlyList<DisasmBlock> ours)
    {
        var r = rathena.ToDictionary(b => b.Key, b => b.Hash, StringComparer.Ordinal);
        var o = ours.ToDictionary(b => b.Key, b => b.Hash, StringComparer.Ordinal);
        var onlyR = r.Keys.Where(k => !o.ContainsKey(k)).ToList();
        var onlyO = o.Keys.Where(k => !r.ContainsKey(k)).ToList();
        var diff = r.Where(kv => o.TryGetValue(kv.Key, out var h) && h != kv.Value).Select(kv => kv.Key).ToList();
        return new DisasmComparison(r.Count(kv => o.ContainsKey(kv.Key)), onlyR, onlyO, diff);
    }

    /// <summary>
    /// The digest fixture: comment lines, then one line per file in load order,
    /// "file\tline=hash line=hash ...", one entry per block.
    /// </summary>
    public static string WriteDigest(IEnumerable<DisasmBlock> blocks, string comment)
    {
        var sb = new StringBuilder();
        foreach (var c in comment.Split('\n')) sb.Append("# ").Append(c).Append('\n');
        string? file = null;
        foreach (var b in blocks)
        {
            var colon = b.Key.LastIndexOf(':');
            var f = b.Key[..colon];
            if (f != file)
            {
                if (file is not null) sb.Append('\n');
                sb.Append(f).Append('\t');
                file = f;
            }
            else sb.Append(' ');
            sb.Append(b.Key[(colon + 1)..]).Append('=').Append(b.Hash);
        }
        if (file is not null) sb.Append('\n');
        return sb.ToString();
    }

    public static List<(string Key, string Hash)> ReadDigest(string text)
    {
        var list = new List<(string, string)>();
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.TrimEnd('\r');
            if (l.Length == 0 || l[0] == '#') continue;
            var tab = l.IndexOf('\t');
            var file = l[..tab];
            foreach (var e in l[(tab + 1)..].Split(' '))
            {
                var eq = e.IndexOf('=');
                list.Add(($"{file}:{e[..eq]}", e[(eq + 1)..]));
            }
        }
        return list;
    }

    /// <summary>
    /// ro_server --script-disasm: writes ours.txt (and with a rAthena log, rathena.txt, the
    /// digest and diff.txt) to <paramref name="outDir"/>. Returns the comparison or null.
    /// </summary>
    public static DisasmComparison? Run(string rathenaRoot, string outDir, string? rathenaLog, string? digestPath, TextWriter log)
    {
        Directory.CreateDirectory(outDir);
        var load = ScriptCheck.Load(rathenaRoot, null);
        var ours = FromLoad(load);
        WriteBlocks(Path.Combine(outDir, "ours.txt"), ours);
        log.WriteLine($"ours: {ours.Count} script/function definitions -> {Path.Combine(outDir, "ours.txt")}");
        if (rathenaLog is null) return null;

        var theirs = ParseRathenaLog(File.ReadAllBytes(rathenaLog));
        WriteBlocks(Path.Combine(outDir, "rathena.txt"), theirs);
        log.WriteLine($"rathena: {theirs.Count} npc blocks -> {Path.Combine(outDir, "rathena.txt")}");
        var cmp = Compare(theirs, ours);
        var byKey = ours.ToDictionary(b => b.Key, StringComparer.Ordinal);
        using (var w = new StreamWriter(Path.Combine(outDir, "diff.txt"), false, Encoding.Latin1))
        {
            foreach (var k in cmp.OnlyRathena) w.WriteLine($"only rathena: {k}");
            foreach (var k in cmp.OnlyOurs) w.WriteLine($"only ours: {k}");
            foreach (var k in cmp.Different)
            {
                var a = theirs.First(b => b.Key == k).Text.Split('\n');
                var b = byKey[k].Text.Split('\n');
                var i = 0;
                while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
                w.WriteLine($"different: {k} (line {i + 1})");
                for (var j = Math.Max(0, i - 3); j < Math.Min(Math.Max(a.Length, b.Length), i + 4); j++)
                    w.WriteLine($"  {(j < a.Length ? a[j] : ""),-50} | {(j < b.Length ? b[j] : "")}");
            }
        }
        if (digestPath is not null)
        {
            File.WriteAllText(digestPath, WriteDigest(theirs,
                "rathena DEBUG_DISASM digest for M0-9 (docs/4-status/42-coverage/427-script-disassembly.md).\n" +
                "Each line: file, TAB, then line=hash per script/function definition; hash = first 16 hex of SHA-256\n" +
                "of the normalised block" +
                " (ScriptDisassemblyDump.Normalize). Regenerate with ro_server --script-disasm."), Encoding.ASCII);
            log.WriteLine($"digest -> {digestPath}");
        }
        var oursExact = FromLoad(load, foldNames: false);
        WriteBlocks(Path.Combine(outDir, "ours-exact.txt"), oursExact);
        var exact = Compare(ParseRathenaLog(File.ReadAllBytes(rathenaLog), foldNames: false), oursExact);
        log.WriteLine($"without folding name case: {exact.Different.Count} definitions differ");
        log.WriteLine($"compared {cmp.Compared}: {cmp.Different.Count} different, {cmp.OnlyRathena.Count} only rathena, {cmp.OnlyOurs.Count} only ours");
        return cmp;
    }

    private static void WriteBlocks(string path, IEnumerable<DisasmBlock> blocks)
    {
        using var w = new StreamWriter(path, false, Encoding.Latin1) { NewLine = "\n" };
        foreach (var b in blocks)
        {
            w.Write(Header);
            w.WriteLine(b.Key);
            w.Write(b.Text);
        }
    }
}
