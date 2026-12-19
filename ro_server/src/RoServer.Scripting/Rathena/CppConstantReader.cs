// Reads the constants rathena registers in script_hardcoded_constants
// (src/map/script.cpp:2396-2398, which includes src/map/script_constants.hpp)
// (commit 1c33058), GPL-3.0.
//
// script_constants.hpp is a list of export_constant(X) calls whose values are C++
// enum members and #defines spread over rAthena's headers. Instead of copying a
// generated table into this repo (F10), this file runs a small C preprocessor and
// enum evaluator over the headers through the ro_server/rathena junction:
// - follows #include "..." and <common/...>, <config/...>, <map/...> from
//   src/map/script.cpp, each file once; system headers are skipped;
// - keeps #if/#ifdef/#elif/#else/#endif with object-like #defines; function-like
//   macros are only known as "defined";
// - evaluates enum members in declaration order (implicit = previous + 1) and
//   top-level "const T NAME = expr;" with C integer arithmetic.
// Names it cannot evaluate are reported in Unresolved so a header change upstream
// shows up instead of silently giving a wrong value.
using System.Text;
using System.Text.RegularExpressions;

namespace RoServer.Scripting.Rathena;

public sealed record ScriptConstant(string Name, long Value, bool IsParameter, bool Deprecated, string? ReplacementName);

public sealed partial class CppConstantReader
{
    private readonly string _src;
    private readonly Dictionary<string, string> _macros = new(StringComparer.Ordinal);
    private readonly HashSet<string> _funcMacros = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seenFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _evaluating = new(StringComparer.Ordinal);

    public List<string> Unresolved { get; } = [];

    private CppConstantReader(string rathenaRoot, int packetVer, bool pcreSupport)
    {
        _src = Path.Combine(rathenaRoot, "src");
        _macros["PACKETVER"] = packetVer.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (pcreSupport) _macros["PCRE_SUPPORT"] = "1";
        // <climits>/<cstdint> values the headers use (LP64, as the reference build).
        foreach (var (k, v) in new[]
        {
            ("INT_MIN", "(-2147483647-1)"), ("INT_MAX", "2147483647"), ("UINT_MAX", "4294967295"),
            ("SHRT_MIN", "(-32767-1)"), ("SHRT_MAX", "32767"), ("USHRT_MAX", "65535"),
            ("CHAR_MAX", "127"), ("UCHAR_MAX", "255"), ("SCHAR_MAX", "127"),
            ("INT8_MAX", "127"), ("INT16_MAX", "32767"), ("INT16_MIN", "(-32767-1)"), ("INT32_MAX", "2147483647"),
            ("INT32_MIN", "(-2147483647-1)"), ("INT64_MAX", "9223372036854775807"), ("INT64_MIN", "(-9223372036854775807-1)"),
            ("UINT8_MAX", "255"), ("UINT16_MAX", "65535"), ("UINT32_MAX", "4294967295"),
            ("LLONG_MAX", "9223372036854775807"), ("LLONG_MIN", "(-9223372036854775807-1)"),
        })
            _macros[k] = v;
    }

    /// <summary>
    /// The constants in registration order. <paramref name="packetVer"/> is the PACKETVER the
    /// reference server is built with (20260219, docs/1-guide/106-version-matrix.md).
    /// </summary>
    public static List<ScriptConstant> Read(string rathenaRoot, int packetVer, bool pcreSupport, out List<string> unresolved)
    {
        var r = new CppConstantReader(rathenaRoot, packetVer, pcreSupport);
        r.Process(Path.Combine(r._src, "map", "script.cpp"), stopAt: "script_constants.hpp");
        var list = r.Exports();
        unresolved = r.Unresolved;
        return list;
    }

    // ---------------------------------------------------------------- preprocessor

    private void Process(string path, string? stopAt = null)
    {
        path = Path.GetFullPath(path);
        if (!_seenFiles.Add(path)) return;
        var text = StripComments(File.ReadAllText(path, Encoding.Latin1));
        var lines = text.Split('\n');
        var body = new StringBuilder();
        var stack = new Stack<(bool Parent, bool Taken)>();
        var active = true;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            while (line.TrimEnd().EndsWith('\\') && i + 1 < lines.Length)
                line = line.TrimEnd()[..^1] + " " + lines[++i];
            var s = line.Trim();
            if (!s.StartsWith('#'))
            {
                if (active) body.Append(line).Append('\n');
                continue;
            }
            var m = DirectiveRe().Match(s);
            if (!m.Success) continue;
            var d = m.Groups[1].Value;
            var rest = m.Groups[2].Value.Trim();
            switch (d)
            {
                case "if" or "ifdef" or "ifndef":
                    if (!active) { stack.Push((false, true)); break; }
                    var c = d switch
                    {
                        "if" => EvalCondition(rest),
                        "ifdef" => IsDefined(FirstWord(rest)),
                        _ => !IsDefined(FirstWord(rest)),
                    };
                    stack.Push((active, c));
                    active = c;
                    break;
                case "elif":
                    {
                        var (parent, taken) = stack.Pop();
                        var c2 = parent && !taken && EvalCondition(rest);
                        stack.Push((parent, taken || c2));
                        active = c2;
                        break;
                    }
                case "else":
                    {
                        var (parent, taken) = stack.Pop();
                        active = parent && !taken;
                        stack.Push((parent, true));
                        break;
                    }
                case "endif":
                    active = stack.Count > 0 ? stack.Pop().Parent : true;
                    break;
                default:
                    if (!active) break;
                    if (d == "define")
                    {
                        var dm = DefineRe().Match(rest);
                        if (!dm.Success) break;
                        if (dm.Groups[2].Success) { _funcMacros.Add(dm.Groups[1].Value); _macros.Remove(dm.Groups[1].Value); }
                        else { _macros[dm.Groups[1].Value] = dm.Groups[3].Value.Trim(); _funcMacros.Remove(dm.Groups[1].Value); }
                    }
                    else if (d == "undef")
                    {
                        _macros.Remove(FirstWord(rest));
                        _funcMacros.Remove(FirstWord(rest));
                    }
                    else if (d == "include")
                    {
                        var im = IncludeRe().Match(rest);
                        if (!im.Success) break;
                        if (stopAt is not null && im.Groups[2].Value.EndsWith(stopAt, StringComparison.Ordinal)) break;
                        var inc = ResolveInclude(Path.GetDirectoryName(path)!, im.Groups[2].Value, im.Groups[1].Value == "<");
                        if (inc is null) break;
                        Collect(body.ToString());
                        body.Clear();
                        Process(inc);
                    }
                    break;
            }
        }
        Collect(body.ToString());
    }

    private string? ResolveInclude(string dir, string name, bool angle)
    {
        if (!angle)
        {
            var p = Path.Combine(dir, name);
            if (File.Exists(p)) return p;
        }
        var q = Path.Combine(_src, name);
        return File.Exists(q) ? q : null;
    }

    private bool IsDefined(string name) => _macros.ContainsKey(name) || _funcMacros.Contains(name);

    private static string FirstWord(string s) => WordRe().Match(s).Value;

    private bool EvalCondition(string expr)
    {
        try { return new Expr(this, expr, preprocessor: true).Evaluate() != 0; }
        catch (FormatException) { return false; }
    }

    // ---------------------------------------------------------------- enums and consts

    private void Collect(string text)
    {
        foreach (Match m in EnumRe().Matches(text))
        {
            var open = m.Index + m.Length - 1;
            var depth = 1;
            var j = open + 1;
            while (j < text.Length && depth > 0)
            {
                if (text[j] == '{') depth++;
                else if (text[j] == '}') depth--;
                j++;
            }
            long prev = -1; // the first implicit member is 0
            var prevOk = true;
            foreach (var raw in text[(open + 1)..(j - 1)].Split(','))
            {
                var item = raw.Trim();
                if (item.Length == 0) continue;
                var im = EnumItemRe().Match(item);
                if (!im.Success) { prevOk = false; continue; }
                long v;
                bool ok;
                if (im.Groups[2].Success) ok = TryEval(im.Groups[2].Value, out v);
                else { v = prev + 1; ok = prevOk; }
                if (ok) _values.TryAdd(im.Groups[1].Value, v);
                prev = v;
                prevOk = ok;
            }
        }
        foreach (Match m in ConstRe().Matches(text))
            if (!_values.ContainsKey(m.Groups[1].Value) && TryEval(m.Groups[2].Value, out var v))
                _values[m.Groups[1].Value] = v;
    }

    private bool TryEval(string expr, out long value)
    {
        try { value = new Expr(this, expr, preprocessor: false).Evaluate(); return true; }
        catch (FormatException) { value = 0; return false; }
        catch (KeyNotFoundException) { value = 0; return false; }
    }

    /// <summary>Value of an identifier: enum member, const, or object-like macro.</summary>
    private bool TryResolve(string name, out long value)
    {
        if (_values.TryGetValue(name, out value)) return true;
        if (_macros.TryGetValue(name, out var body) && body.Length > 0 && _evaluating.Add(name))
        {
            try { return TryEval(body, out value); }
            finally { _evaluating.Remove(name); }
        }
        value = 0;
        return false;
    }

    // ---------------------------------------------------------------- script_constants.hpp

    private List<ScriptConstant> Exports()
    {
        var path = Path.Combine(_src, "map", "script_constants.hpp");
        var text = StripComments(File.ReadAllText(path, Encoding.Latin1));
        text = string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
        var list = new List<ScriptConstant>();
        foreach (Match m in ExportRe().Matches(text))
        {
            if (m.Groups["loop"].Success)
            {
                ExportLoop(m, list);
                continue;
            }
            var kind = m.Groups[1].Value;
            var args = SplitTopLevel(m.Groups[2].Value);
            string name, expr;
            string? replacement = null;
            var param = kind == "export_parameter";
            var deprecated = kind.StartsWith("export_deprecated", StringComparison.Ordinal);
            switch (kind)
            {
                case "export_constant" or "export_deprecated_constant":
                    name = expr = args[0];
                    break;
                case "export_constant_npc": // export_constant_offset(a,3), script_constants.hpp:7486
                    name = args[0][3..];
                    expr = args[0];
                    break;
                case "export_constant_offset":
                    name = args[0][int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture)..];
                    expr = args[0];
                    break;
                default: // export_constant2, export_parameter, export_deprecated_constant2/3
                    name = StringArg(args[0]);
                    expr = args[1];
                    if (kind == "export_deprecated_constant3") replacement = StringArg(args[2]);
                    break;
            }
            if (TryEval(expr, out var v)) list.Add(new ScriptConstant(name, v, param, deprecated, replacement));
            else Unresolved.Add(name);
        }
        return list;
    }

    // for( int32 i = CD_ENABLED_GUARDIAN00, j = 0; i < CD_MAX; i++, j++ ){ sprintf( constant, "CD_ENABLED_GUARDIAN%02d", j ); ... }
    private void ExportLoop(Match m, List<ScriptConstant> list)
    {
        if (!TryResolve(m.Groups["from"].Value, out var from) || !TryResolve(m.Groups["to"].Value, out var to))
        {
            Unresolved.Add(m.Groups["fmt"].Value + "*");
            return;
        }
        for (long i = from, j = 0; i < to; i++, j++)
            list.Add(new ScriptConstant(m.Groups["fmt"].Value + j.ToString("00", System.Globalization.CultureInfo.InvariantCulture), i, false, false, null));
    }

    private string StringArg(string arg)
    {
        arg = arg.Trim();
        if (arg.StartsWith('"')) return arg.Trim('"');
        return _macros.TryGetValue(arg, out var body) ? body.Trim().Trim('(', ')').Trim().Trim('"') : arg;
    }

    private static List<string> SplitTopLevel(string s)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] is '(' or '<') depth++;
            else if (s[i] is ')' or '>') depth--;
            else if (s[i] == ',' && depth == 0) { parts.Add(s[start..i].Trim()); start = i + 1; }
        }
        parts.Add(s[start..].Trim());
        return parts;
    }

    private static string StripComments(string text) => CommentRe().Replace(text, m =>
        m.Value.StartsWith("/*", StringComparison.Ordinal) ? new string('\n', m.Value.Count(c => c == '\n'))
        : m.Value.StartsWith("//", StringComparison.Ordinal) ? "" : m.Value);

    // ---------------------------------------------------------------- C integer expressions

    private sealed class Expr
    {
        private readonly CppConstantReader _r;
        private readonly bool _pp;
        private readonly List<string> _t = [];
        private int _i;

        public Expr(CppConstantReader r, string text, bool preprocessor)
        {
            _r = r;
            _pp = preprocessor;
            text = StaticCastRe().Replace(text, "");
            text = ScopeRe().Replace(text, "");
            foreach (Match m in TokenRe().Matches(text)) _t.Add(m.Value);
        }

        public long Evaluate()
        {
            var v = Ternary();
            if (_i != _t.Count) throw new FormatException("trailing tokens");
            return v;
        }

        private string Peek(int k = 0) => _i + k < _t.Count ? _t[_i + k] : "";
        private string Next() => _i < _t.Count ? _t[_i++] : throw new FormatException("unexpected end");
        private void Expect(string s) { if (Next() != s) throw new FormatException("expected " + s); }

        private long Ternary()
        {
            var c = Binary(0);
            if (Peek() != "?") return c;
            _i++;
            var a = Ternary();
            Expect(":");
            var b = Ternary();
            return c != 0 ? a : b;
        }

        private static readonly string[][] Levels =
        [
            ["||"], ["&&"], ["|"], ["^"], ["&"], ["==", "!="], ["<", "<=", ">", ">="], ["<<", ">>"], ["+", "-"], ["*", "/", "%"],
        ];

        private long Binary(int level)
        {
            if (level == Levels.Length) return Unary();
            var left = Binary(level + 1);
            while (Array.IndexOf(Levels[level], Peek()) >= 0)
            {
                var op = Next();
                var right = Binary(level + 1);
                left = op switch
                {
                    "||" => left != 0 || right != 0 ? 1 : 0,
                    "&&" => left != 0 && right != 0 ? 1 : 0,
                    "|" => left | right,
                    "^" => left ^ right,
                    "&" => left & right,
                    "==" => left == right ? 1 : 0,
                    "!=" => left != right ? 1 : 0,
                    "<" => left < right ? 1 : 0,
                    "<=" => left <= right ? 1 : 0,
                    ">" => left > right ? 1 : 0,
                    ">=" => left >= right ? 1 : 0,
                    "<<" => left << (int)right,
                    ">>" => left >> (int)right,
                    "+" => left + right,
                    "-" => left - right,
                    "*" => left * right,
                    "/" => right == 0 ? throw new FormatException("div0") : left / right,
                    _ => right == 0 ? throw new FormatException("div0") : left % right,
                };
            }
            return left;
        }

        private long Unary()
        {
            switch (Peek())
            {
                case "-": _i++; return -Unary();
                case "+": _i++; return Unary();
                case "!": _i++; return Unary() == 0 ? 1 : 0;
                case "~": _i++; return ~Unary();
                case "(":
                    {
                        // (type) cast: identifiers that are not values, then ')'
                        var k = 1;
                        while (IsIdent(Peek(k)) || Peek(k) == "*") k++;
                        if (k > 1 && Peek(k) == ")" && !_r.TryResolve(Peek(1), out _) && Peek(k + 1) != "" && !IsBinaryOp(Peek(k + 1)) && Peek(k + 1) != ")")
                        {
                            var type = string.Join(' ', _t.GetRange(_i + 1, k - 1));
                            _i += k + 1;
                            return Cast(type, Unary());
                        }
                        _i++;
                        var v = Ternary();
                        Expect(")");
                        return v;
                    }
            }
            return Primary();
        }

        private static bool IsBinaryOp(string s) => s is "||" or "&&" or "|" or "^" or "&" or "==" or "!=" or "<" or "<=" or ">" or ">=" or "<<" or ">>" or "*" or "/" or "%" or "?" or ":" or ",";

        private static long Cast(string type, long v) => type.Replace("_t", "", StringComparison.Ordinal) switch
        {
            "uint8" or "unsigned char" => (byte)v,
            "int8" or "char" or "signed char" => (sbyte)v,
            "uint16" or "unsigned short" => (ushort)v,
            "int16" or "short" => (short)v,
            "uint32" or "unsigned int" or "unsigned" => (uint)v,
            "int32" or "int" => (int)v,
            _ => v,
        };

        private long Primary()
        {
            var t = Next();
            if (t.Length > 0 && char.IsDigit(t[0])) return Number(t);
            if (t.Length >= 3 && t[0] == '\'') return t[1] == '\\' ? t[2] switch { 'n' => 10, 't' => 9, '0' => 0, _ => t[2] } : t[1];
            if (!IsIdent(t)) throw new FormatException("unexpected " + t);
            if (_pp && t == "defined")
            {
                var paren = Peek() == "(";
                if (paren) _i++;
                var name = Next();
                if (paren) Expect(")");
                return _r.IsDefined(name) ? 1 : 0;
            }
            if (t is "true") return 1;
            if (t is "false") return 0;
            if (_r.TryResolve(t, out var v)) return v;
            if (_pp)
            {
                if (Peek() == "(") SkipParens(); // __has_builtin(...) and other function-like macros
                return 0;
            }
            throw new KeyNotFoundException(t);
        }

        private void SkipParens()
        {
            var depth = 0;
            do
            {
                var t = Next();
                if (t == "(") depth++;
                else if (t == ")") depth--;
            } while (depth > 0);
        }

        private static bool IsIdent(string s) => s.Length > 0 && (char.IsLetter(s[0]) || s[0] == '_');

        private static long Number(string t)
        {
            var s = t.TrimEnd('u', 'U', 'l', 'L');
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return (long)Convert.ToUInt64(s[2..], 16);
            if (s.Length > 1 && s[0] == '0') return Convert.ToInt64(s, 8);
            return (long)ulong.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    [GeneratedRegex(@"^#\s*(\w+)\s*(.*)$")]
    private static partial Regex DirectiveRe();

    [GeneratedRegex(@"^(\w+)(\([^)]*\))?\s*(.*)$")]
    private static partial Regex DefineRe();

    [GeneratedRegex(@"^([<""])([^>""]+)[>""]")]
    private static partial Regex IncludeRe();

    [GeneratedRegex(@"\w+")]
    private static partial Regex WordRe();

    [GeneratedRegex(@"/\*.*?\*/|//[^\n]*|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'", RegexOptions.Singleline)]
    private static partial Regex CommentRe();

    [GeneratedRegex(@"\benum\s+(?:class\s+|struct\s+)?(?:\w+)?\s*(?::\s*[\w:\s]+?)?\s*\{")]
    private static partial Regex EnumRe();

    [GeneratedRegex(@"^\s*(\w+)\s*(?:=\s*(.+))?$", RegexOptions.Singleline)]
    private static partial Regex EnumItemRe();

    [GeneratedRegex(@"^[ \t]*(?:static\s+)?(?:constexpr|const)\s+[\w:]+\s+(\w+)\s*=\s*([^;{}\n]+);", RegexOptions.Multiline)]
    private static partial Regex ConstRe();

    [GeneratedRegex(@"\b(export_constant2|export_constant_offset|export_constant_npc|export_constant|export_parameter|export_deprecated_constant3|export_deprecated_constant2|export_deprecated_constant)\s*\(((?:[^()]|\([^()]*\))*)\)\s*;|(?<loop>for\s*\(\s*int32\s+i\s*=\s*(?<from>\w+)\s*,\s*j\s*=\s*0\s*;\s*i\s*<\s*(?<to>\w+)[^{]*\{[^}]*?""(?<fmt>\w+)%02d""[^}]*\})")]
    private static partial Regex ExportRe();

    [GeneratedRegex(@"static_cast\s*<[^>]*>")]
    private static partial Regex StaticCastRe();

    [GeneratedRegex(@"\b(?:\w+::)+")]
    private static partial Regex ScopeRe();

    [GeneratedRegex(@"0[xX][0-9A-Fa-f]+[uUlL]*|\d+[uUlL]*|'(?:\\.|[^'])'|[A-Za-z_]\w*|<<|>>|<=|>=|==|!=|&&|\|\||[-+*/%&|^~!<>?:(),]")]
    private static partial Regex TokenRe();
}
