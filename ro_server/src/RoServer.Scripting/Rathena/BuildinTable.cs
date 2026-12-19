// Reads rathena src/map/script.cpp:27928-28660 (buildin_func[], the BUILDIN_DEF*
// macros at script.cpp:4909-4912) and src/custom/script_def.inc through the
// ro_server/rathena junction, and ports add_buildin_func (script.cpp:2231-2265)
// (commit 1c33058), GPL-3.0.
//
// The table is read from the C++ source at start-up instead of being copied,
// so the command order (and with it the string ids) follows upstream (F10, §6.3).
// Only the name and the argument pattern are used; the C functions are not.
using System.Text.RegularExpressions;

namespace RoServer.Scripting.Rathena;

/// <summary>One buildin_func[] entry.</summary>
public sealed record BuildinDef(int Index, string CFunction, string Name, string Args, string? Deprecated);

public static partial class BuildinTable
{
    /// <summary>
    /// Entries of buildin_func[] in table order. <paramref name="pcreSupport"/> keeps the
    /// <c>#ifdef PCRE_SUPPORT</c> block (script.cpp:28243-28248); the reference rAthena
    /// image is built with it (server/rathena.Dockerfile installs libpcre3-dev).
    /// </summary>
    public static List<BuildinDef> Read(string rathenaRoot, bool pcreSupport = true)
    {
        var path = Path.Combine(rathenaRoot, "src", "map", "script.cpp");
        var text = File.ReadAllText(path);
        var start = text.IndexOf("struct script_function buildin_func[] = {", StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException($"buildin_func[] not found in {path}");
        var end = text.IndexOf("\n};", start, StringComparison.Ordinal);
        var list = new List<BuildinDef>();
        ReadEntries(StripComments(text[start..end]), rathenaRoot, pcreSupport, list);
        return list;
    }

    private static void ReadEntries(string body, string rathenaRoot, bool pcreSupport, List<BuildinDef> list)
    {
        var skip = new Stack<bool>();
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("#ifdef", StringComparison.Ordinal))
            {
                var sym = line[6..].Trim();
                skip.Push(sym == "PCRE_SUPPORT" ? !pcreSupport : true);
                continue;
            }
            if (line.StartsWith("#ifndef", StringComparison.Ordinal) || line.StartsWith("#if", StringComparison.Ordinal))
            {
                skip.Push(true); // no other conditionals exist in the table today; fail closed
                continue;
            }
            if (line.StartsWith("#else", StringComparison.Ordinal)) { skip.Push(!skip.Pop()); continue; }
            if (line.StartsWith("#endif", StringComparison.Ordinal)) { skip.Pop(); continue; }
            if (skip.Any(s => s)) continue;
            if (line.StartsWith("#include", StringComparison.Ordinal))
            {
                var inc = IncludeRe().Match(line);
                if (inc.Success)
                {
                    var file = Path.Combine(rathenaRoot, "src", inc.Groups[1].Value.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(file)) ReadEntries(StripComments(File.ReadAllText(file)), rathenaRoot, pcreSupport, list);
                }
                continue;
            }
            var code = line;
            var cut = code.IndexOf("//", StringComparison.Ordinal);
            if (cut >= 0) code = code[..cut];
            foreach (Match m in DefRe().Matches(code))
            {
                var kind = m.Groups[1].Value;
                var a = SplitArgs(m.Groups[2].Value);
                BuildinDef def = kind switch
                {
                    "BUILDIN_DEF" => new(list.Count, a[0], a[0], Unquote(a[1]), null),
                    "BUILDIN_DEF2" => new(list.Count, a[0], Unquote(a[1]), Unquote(a[2]), null),
                    "BUILDIN_DEF_DEPRECATED" => new(list.Count, a[0], a[0], Unquote(a[1]), Unquote(a[2])),
                    "BUILDIN_DEF2_DEPRECATED" => new(list.Count, a[0], Unquote(a[1]), Unquote(a[2]), Unquote(a[3])),
                    _ => throw new InvalidDataException(kind),
                };
                list.Add(def);
            }
        }
    }

    private static string StripComments(string s) => BlockComment().Replace(s, "");

    private static string[] SplitArgs(string s) => s.Split(',').Select(x => x.Trim()).ToArray();

    private static string Unquote(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;

    /// <summary>add_buildin_func's check of the argument pattern: (v|s|i|r|l)*\?*\*?</summary>
    public static bool ValidArgs(string arg)
    {
        var p = 0;
        while (p < arg.Length && "vsirl".Contains(arg[p])) ++p;
        while (p < arg.Length && arg[p] == '?') ++p;
        if (p < arg.Length && arg[p] == '*') ++p;
        return p == arg.Length;
    }

    [GeneratedRegex(@"\b(BUILDIN_DEF2_DEPRECATED|BUILDIN_DEF_DEPRECATED|BUILDIN_DEF2|BUILDIN_DEF)\s*\(([^()]*)\)")]
    private static partial Regex DefRe();

    [GeneratedRegex(@"#include\s*<([^>]+)>")]
    private static partial Regex IncludeRe();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex BlockComment();
}
