// sc_type / skill id / efst_type constant audit. Every integer constant in ro_server/src that names an
// rAthena status, skill or status icon is checked against the authoritative value:
//   sc_type    upstream/rathena/src/map/status.hpp "enum sc_type" (handles "SC_D_MACHINE = SC_AXE_STOMP + 2")
//   efst_type  status.hpp "enum efst_type"
//   skill id   db/re/skill_db.yml (Id / Name)
// Which constants count (source scan, comments and strings blanked):
//   - a name equal to a skill_db Name (WM_LESSON) is a skill id; an SC_ name that is also a Shadow Chaser
//     skill (SC_FATALMENACE) may hold either value
//   - SC_xxx, or Scxxx (ScAssumptio), or any constant in a class named Sc / *Sc (MinstrelSc.SoundBlend) is an sc_type,
//     compared case-insensitively without underscores
//   - EFST_xxx, Efstxxx (EfstSit), or a constant in class Efst is an efst_type
// Names that do not resolve go in Aliases with the rAthena name they stand for.
// Found by this audit before it existed: MinstrelSc.SoundBlend 836 (status.hpp skips 836 after SC_AXE_STOMP),
// ScAssumptio 114, RA_UNLIMIT 2250.
using System.Text;
using System.Text.RegularExpressions;
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed partial class ConstantAuditTests
{
    /// <summary>
    /// C# names that do not spell their rAthena name (class.name or bare name → rAthena name); "" for constants
    /// that only look like one (SCSTART_* flags).
    /// </summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["GeneticSc.CartBoost"] = "SC_GN_CARTBOOST",
        ["ScBlindSc"] = "SC_BLIND",
        ["Devotion.Sc"] = "SC_DEVOTION",
        ["StatusCommand.ScStartNoAvoid"] = "",
        ["StatusCommand.ScStartNoTickDef"] = "",
    };

    /// <summary>Scan the server sources and return every constant whose value disagrees with rAthena.</summary>
    internal static (List<string> Mismatches, List<string> Unresolved, int Checked) Audit()
    {
        var root = TestData.Paths.Root;
        var hpp = Path.Combine(root, "src", "map", "status.hpp");
        var sc = RathenaConstants.ReadEnum(hpp, "enum sc_type : int16 {");
        var efst = RathenaConstants.ReadEnum(hpp, "enum efst_type : int16{");
        var skills = new Dictionary<string, long>(StringComparer.Ordinal);
        var yml = File.ReadAllText(Path.Combine(root, "db", "re", "skill_db.yml"));
        foreach (Match m in SkillEntry().Matches(yml)) skills[m.Groups[2].Value] = long.Parse(m.Groups[1].Value);
        var scNorm = Normalize(sc, "SC_");
        var efstNorm = Normalize(efst, "EFST_");
        var skillNorm = Normalize(skills, "");

        var mismatches = new List<string>();
        var unresolved = new List<string>();
        var count = 0;
        var src = Path.Combine(TestData.ServerRoot, "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, file).Replace('\\', '/');
            if (rel.Contains("/obj/", StringComparison.Ordinal) || rel.Contains("/bin/", StringComparison.Ordinal) ||
                rel.Contains("/Generated/", StringComparison.Ordinal)) continue;
            foreach (var (cls, name, value, line) in Constants(File.ReadAllText(file)))
            {
                var where = $"{rel}:{line} {cls}.{name} = {value}";
                Aliases.TryGetValue($"{cls}.{name}", out var alias);
                alias ??= Aliases.GetValueOrDefault(name);
                List<long>? expected = null;
                string kind;
                if (alias == "") continue;
                if (alias is not null)
                {
                    kind = alias;
                    expected = [];
                    if (sc.TryGetValue(alias, out var a1)) expected.Add(a1);
                    if (efst.TryGetValue(alias, out var a2)) expected.Add(a2);
                    if (skills.TryGetValue(alias, out var a3)) expected.Add(a3);
                }
                else if (skills.TryGetValue(name, out var skillId))
                {
                    kind = "skill_db " + name;
                    expected = [skillId];
                    if (sc.TryGetValue(name, out var both)) expected.Add(both);
                }
                else if (name.StartsWith("SC_", StringComparison.Ordinal))
                {
                    kind = "sc_type " + name;
                    expected = sc.TryGetValue(name, out var v) ? [v] : null;
                }
                else if (name.StartsWith("EFST_", StringComparison.Ordinal))
                {
                    kind = "efst_type " + name;
                    expected = efst.TryGetValue(name, out var v) ? [v] : null;
                }
                else if (cls == "Efst" || PascalPrefix(name, "Efst"))
                {
                    var key = cls == "Efst" ? name : name[4..];
                    kind = "efst_type " + key;
                    expected = efstNorm.GetValueOrDefault(Squash(key));
                }
                else if (cls == "Sc" || cls.EndsWith("Sc", StringComparison.Ordinal) || PascalPrefix(name, "Sc"))
                {
                    if (name is "None" or "Max") continue;
                    var key = PascalPrefix(name, "Sc") && cls != "Sc" && !cls.EndsWith("Sc", StringComparison.Ordinal) ? name[2..] : name;
                    kind = "sc_type " + key;
                    expected = scNorm.GetValueOrDefault(Squash(key));
                }
                else if (PascalPrefix(name, "") && name.EndsWith("Sc", StringComparison.Ordinal) && name.Length > 2)
                {
                    kind = "sc_type " + name[..^2];
                    expected = scNorm.GetValueOrDefault(Squash(name[..^2]));
                }
                else if (char.IsUpper(name[0]) && name.Any(char.IsLower) && skillNorm.TryGetValue(Squash(name), out var pascalSkill))
                {
                    // TkHpTime, AlHolyLight: a skill name in Pascal case
                    kind = "skill_db " + name;
                    expected = pascalSkill;
                }
                else continue;
                count++;
                if (expected is null || expected.Count == 0) unresolved.Add($"{where} ({kind} not in rAthena)");
                else if (!expected.Contains(value)) mismatches.Add($"{where}, rAthena {kind} = {string.Join(" or ", expected)}");
            }
        }
        return (mismatches, unresolved, count);
    }

    [Fact]
    public void StatusSkillAndIconConstantsMatchRathena()
    {
        var (mismatches, unresolved, count) = Audit();
        Assert.True(count > 500, $"only {count} constants found; the scanner is broken");
        Assert.True(mismatches.Count == 0 && unresolved.Count == 0,
            $"{mismatches.Count} wrong, {unresolved.Count} unresolved:\n" + string.Join("\n", mismatches.Concat(unresolved)));
    }

    [Fact]
    public void StatusHppGapsAreFollowed()
    {
        var sc = RathenaConstants.ReadEnum(Path.Combine(TestData.Paths.Root, "src", "map", "status.hpp"), "enum sc_type : int16 {");
        Assert.Equal(sc["SC_AXE_STOMP"] + 2, sc["SC_D_MACHINE"]);
        Assert.Equal(837, sc["SC_SOUNDBLEND"]);
        Assert.Equal(115, sc["SC_ASSUMPTIO"]);
    }

    private static bool PascalPrefix(string name, string prefix) =>
        name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.Ordinal) && char.IsUpper(name[prefix.Length]);

    private static string Squash(string s) => s.Replace("_", "", StringComparison.Ordinal).ToUpperInvariant();

    private static Dictionary<string, List<long>> Normalize(Dictionary<string, long> values, string prefix)
    {
        var result = new Dictionary<string, List<long>>(StringComparer.Ordinal);
        foreach (var (k, v) in values)
        {
            if (!k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var key = Squash(k[prefix.Length..]);
            if (!result.TryGetValue(key, out var list)) result[key] = list = [];
            list.Add(v);
        }
        return result;
    }

    /// <summary>(enclosing class, name, value, line) of every "const int/short/..." declarator with a literal value.</summary>
    private static IEnumerable<(string Class, string Name, long Value, int Line)> Constants(string text)
    {
        var code = Blank(text);
        // class spans: the name before the '{' that opens it
        var spans = new List<(int Start, int End, string Name)>();
        var stack = new Stack<(int Start, string? Name)>();
        string? pending = null;
        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];
            if (c == '{') { stack.Push((i, pending)); pending = null; }
            else if (c == '}') { if (stack.Count > 0) { var (s, n) = stack.Pop(); if (n is not null) spans.Add((s, i, n)); } }
            else if (c == ';') pending = null;
            else if (char.IsLetter(c) && (i == 0 || !char.IsLetterOrDigit(code[i - 1]) && code[i - 1] != '_'))
            {
                var m = TypeDecl().Match(code, i);
                if (m.Success && m.Index == i) { pending = m.Groups[1].Value; i = m.Index + m.Length - 1; }
            }
        }
        foreach (Match m in ConstDecl().Matches(code))
        {
            var cls = spans.Where(s => s.Start < m.Index && m.Index < s.End).OrderBy(s => s.End - s.Start).Select(s => s.Name).FirstOrDefault() ?? "";
            var pos = m.Groups[1].Index;
            foreach (var part in SplitTop(m.Groups[1].Value))
            {
                var d = Declarator().Match(part.Text);
                if (d.Success && ParseLiteral(d.Groups[2].Value) is { } v)
                    yield return (cls, d.Groups[1].Value, v, LineOf(text, pos + part.Offset + d.Index));
            }
        }
    }

    private static int LineOf(string text, int index)
    {
        var line = 1;
        for (var i = 0; i < index && i < text.Length; i++) if (text[i] == '\n') line++;
        return line;
    }

    private static long? ParseLiteral(string s)
    {
        s = s.Trim().Replace("_", "", StringComparison.Ordinal);
        var neg = s.StartsWith('-');
        if (neg) s = s[1..].Trim();
        long v;
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { if (!long.TryParse(s[2..], System.Globalization.NumberStyles.HexNumber, null, out v)) return null; }
        else if (!long.TryParse(s, out v)) return null;
        return neg ? -v : v;
    }

    private static IEnumerable<(string Text, int Offset)> SplitTop(string s)
    {
        int depth = 0, start = 0;
        for (var i = 0; i <= s.Length; i++)
        {
            if (i == s.Length || s[i] == ',' && depth == 0) { yield return (s[start..i], start); start = i + 1; continue; }
            if (s[i] is '(' or '[' or '{' or '<') depth++;
            else if (s[i] is ')' or ']' or '}' or '>') depth--;
        }
    }

    /// <summary>Comments, strings and chars replaced by spaces (newlines kept), so braces and positions stay right.</summary>
    private static string Blank(string text)
    {
        var sb = new StringBuilder(text);
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') sb[i++] = ' ';
            }
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                for (; i < end; i++) if (text[i] != '\n') sb[i] = ' ';
            }
            else if (text[i] == '"' || text[i] == '\'')
            {
                var q = text[i];
                var verbatim = q == '"' && i > 0 && (text[i - 1] == '@' || i > 1 && text[i - 2] == '@');
                var raw = q == '"' && i + 2 < text.Length && text[i + 1] == '"' && text[i + 2] == '"';
                if (raw)
                {
                    var end = text.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
                    end = end < 0 ? text.Length : end + 3;
                    for (; i < end; i++) if (text[i] != '\n') sb[i] = ' ';
                    continue;
                }
                sb[i++] = ' ';
                while (i < text.Length)
                {
                    if (!verbatim && text[i] == '\\') { sb[i++] = ' '; if (i < text.Length) sb[i++] = ' '; continue; }
                    if (text[i] == q)
                    {
                        if (verbatim && i + 1 < text.Length && text[i + 1] == q) { sb[i++] = ' '; sb[i++] = ' '; continue; }
                        sb[i++] = ' ';
                        break;
                    }
                    if (text[i] == '\n' && !verbatim) break;
                    if (text[i] != '\n') sb[i] = ' ';
                    i++;
                }
            }
            else i++;
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"^\s*-\s*Id:\s*(\d+)\s*\r?\n\s*Name:\s*(\w+)", RegexOptions.Multiline)] private static partial Regex SkillEntry();
    [GeneratedRegex(@"\G(?:class|struct|record|interface)\s+(\w+)")] private static partial Regex TypeDecl();
    [GeneratedRegex(@"\bconst\s+(?:int|short|ushort|uint|long|sbyte|byte)\s+([^;]+);")] private static partial Regex ConstDecl();
    [GeneratedRegex(@"^\s*(\w+)\s*=\s*(-?\s*(?:0x[0-9A-Fa-f_]+|[0-9_]+))\s*$")] private static partial Regex Declarator();
}
