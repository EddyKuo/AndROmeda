// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0:
//   190-202   script_buf, GETVALUE, SETVALUE
//   339-370   struct syntax, curly_type, e_arglist
//   588-597   disp_error_message2, disp_warning_message
//   757-890   add_scriptb, add_scriptc, add_scripti, add_scriptl, set_label
//   892-970   skip_space, skip_word, add_word
//   2479-2622 parse_script_
// See ScriptParser.Expr.cs and ScriptParser.Syntax.cs for the rest of the parser.
//
// Differences on purpose:
// - C pointers become indexes into the current buffer (_b). Code that rAthena
//   generates with sprintf and feeds back to parse_line ("goto __IF0_FIN;" etc.)
//   is parsed from its own buffer; ParseGenerated swaps _b and restores it.
// - setjmp/longjmp error handling becomes ScriptParseException.
// - parse_script_ clears and finalises every str_data entry at the start and end of
//   each parse (two loops over the whole table). Here an entry is reset lazily the
//   first time a parse touches it (generation counter), and only touched entries
//   are finalised. The result per parse is the same; untouched entries are not
//   observable by the parser.
// - The bytecode keeps a line table (bytecode position -> source line) for reports.
using System.Text;

namespace RoServer.Scripting.Rathena;

[Flags]
public enum ParseOptions
{
    None = 0,
    UseLabelDb = 0x1, // SCRIPT_USE_LABEL_DB
    IgnoreExternalBrackets = 0x2, // SCRIPT_IGNORE_EXTERNAL_BRACKETS
    ReturnEmptyScript = 0x4, // SCRIPT_RETURN_EMPTY_SCRIPT
}

public sealed class ScriptParseException(string message, int line, string lineText) : Exception(message)
{
    public int SourceLine { get; } = line;
    public string LineText { get; } = lineText;
}

/// <summary>The outcome of one parse_script call.</summary>
public sealed record ParseResult(ScriptCode? Code, ScriptParseException? Error, IReadOnlyList<string> Warnings);

public sealed partial class ScriptParser
{
    private enum CurlyType { Null = 0, If, Switch, While, For, Do, UserFunc, ArgList }

    private const int ArglistUndefined = 0, ArglistNoParen = 1, ArglistParen = 2;
    private const int ScriptBlockSize = 512;

    private struct Curly
    {
        public CurlyType Type;
        public int Index;
        public int Count;
        public int Flag;
        public HashSet<long>? CaseLabels;
    }

    private sealed class ParseError(string message, byte[] buffer, int pos) : Exception(message)
    {
        public byte[] Buffer { get; } = buffer;
        public int Pos { get; } = pos;
    }

    private readonly ScriptEnvironment _env;
    private StringTable Str => _env.Str;

    // current parse
    private SourceText _src = null!;
    private byte[] _b = [];
    private int _mainPos; // position in the main buffer while a generated line is parsed
    private byte[] _code = new byte[ScriptBlockSize];
    private int _pos;
    private readonly Curly[] _curly = new Curly[256];
    private int _curlyCount;
    private int _syntaxIndex;
    private int _forFlag;
    private ParseOptions _options;
    private readonly List<ScriptLabel> _labelDb = [];
    private readonly List<string> _warnings = [];
    private readonly List<int> _linePos = [];
    private readonly List<int> _lineNo = [];

    // lazy reset of str_data per parse (see header)
    private int _gen;
    private readonly List<int> _touched = [];
    private int[] _entryGen = [];

    public ScriptParser(ScriptEnvironment env) => _env = env;

    public ScriptEnvironment Environment => _env;

    /// <summary>
    /// parse_script_: compiles the script that starts at <paramref name="start"/> in
    /// <paramref name="src"/> ('{' ... '}' unless IgnoreExternalBrackets). <paramref name="line"/>
    /// is only used for messages. A null Code without Error means an empty script.
    /// </summary>
    public ParseResult Parse(SourceText src, int start, ParseOptions options)
    {
        _src = src;
        _b = src.Bytes;
        _warnings.Clear();
        _linePos.Clear();
        _lineNo.Clear();
        _curly.AsSpan().Clear();
        _curlyCount = 0;
        _syntaxIndex = 0;
        _code = new byte[ScriptBlockSize];
        _pos = 0;
        NewGeneration();
        ParseNextLine(true, -1);
        if ((options & ParseOptions.UseLabelDb) != 0) _labelDb.Clear();
        _options = options;

        var p = 0;
        try
        {
            _forFlag = 0;
            p = SkipSpace(start);
            byte end;
            if ((options & ParseOptions.IgnoreExternalBrackets) != 0)
            {
                if (At(p) == 0 && (options & ParseOptions.ReturnEmptyScript) == 0) return Empty();
                end = 0;
            }
            else
            {
                if (At(p) != '{') Error("not found '{'", p);
                p = SkipSpace(p + 1);
                if (At(p) == '}' && (options & ParseOptions.ReturnEmptyScript) == 0) return Empty();
                end = (byte)'}';
            }

            // "clear references of labels, variables and internal functions": done lazily by D()

            while (_curlyCount != 0 || At(p) != end)
            {
                if (At(p) == 0) Error("unexpected end of script", p);
                MarkLine(p);
                // Special handling only label
                var tmpp = SkipSpace(SkipWord(p));
                if (At(tmpp) == ':' && !(CType.StartsWithNoCase(_b.AsSpan(p), "default:") && p + 7 == tmpp))
                {
                    var i = AddWord(p);
                    SetLabel(i, _pos, p);
                    if ((_options & ParseOptions.UseLabelDb) != 0) LabelDbPut(Str.GetStr(i), _pos);
                    p = tmpp + 1;
                    p = SkipSpace(p);
                    continue;
                }

                // All other lumped
                p = ParseLine(p);
                p = SkipSpace(p);

                ParseNextLine(false, p);
            }

            AddScriptC(COp.C_NOP);

            var code = _code.AsSpan(0, _pos).ToArray();

            // default unknown references to variables
            var unresolved = false;
            foreach (var i in _touched)
            {
                var d = Str[i];
                if (d.Type == COp.C_NOP)
                {
                    d.Type = COp.C_NAME;
                    d.Label = i;
                    for (var j = d.Backpatch; j >= 0 && j != 0x00ffffff;)
                    {
                        var next = GetValue(code, j);
                        SetValue(code, j, i);
                        j = next;
                    }
                }
                else if (d.Type == COp.C_USERFUNC)
                {
                    _warnings.Add($"parse_script: function '{Str.GetString(i)}' declared but not defined.");
                    unresolved = true;
                }
            }
            if (unresolved) Error("parse_script: unresolved function references", p);

            var result = new ScriptCode
            {
                Code = code,
                File = src.Path,
                Line = src.LineAt(start),
                Labels = (_options & ParseOptions.UseLabelDb) != 0 ? _labelDb.ToList() : [],
                LinePositions = [.. _linePos],
                LineNumbers = [.. _lineNo],
            };
            if (ScriptCoverage.On) ScriptCoverage.Register(result, Str.Search("jump_zero")); // PRD §9.4 V4
            return new ParseResult(result, null, _warnings.ToList());
        }
        catch (ParseError e)
        {
            // Restore program state when script has problems: C_NOP entries become C_NAME
            foreach (var i in _touched)
                if (Str[i].Type == COp.C_NOP) Str[i].Type = COp.C_NAME;
            var errPos = e.Buffer == src.Bytes ? e.Pos : _mainPos;
            var line = src.LineAt(errPos);
            var text = src.LineText(line);
            if (e.Buffer != src.Bytes) text += "  (in generated code: " + CType.Latin1(e.Buffer.AsSpan(0, Math.Max(0, e.Buffer.Length - 1))) + ")";
            return new ParseResult(null, new ScriptParseException(e.Message, line, text), _warnings.ToList());
        }
        finally
        {
            foreach (ref var c in _curly.AsSpan()) c.CaseLabels = null;
        }
    }

    /// <summary>Parses a whole string as one script (tests, item scripts).</summary>
    public ParseResult Parse(string latin1, ParseOptions options = ParseOptions.None) =>
        Parse(SourceText.FromString(latin1), 0, options);

    private ParseResult Empty() => new(null, null, _warnings.ToList());

    private void MarkLine(int p)
    {
        var line = _src.LineAt(p);
        if (_lineNo.Count > 0 && _lineNo[^1] == line && _linePos[^1] == _pos) return;
        _linePos.Add(_pos);
        _lineNo.Add(line);
    }

    private void LabelDbPut(byte[] name, int pos)
    {
        // strdb_iput: keys are unique (case-sensitive); a later put replaces the position
        for (var i = 0; i < _labelDb.Count; i++)
            if (_labelDb[i].Name.AsSpan().SequenceEqual(name)) { _labelDb[i] = new ScriptLabel(name, pos); return; }
        _labelDb.Add(new ScriptLabel(name, pos));
    }

    // ------------------------------------------------------------------ str_data access

    private void NewGeneration()
    {
        _gen++;
        _touched.Clear();
    }

    /// <summary>str_data[id], reset to C_NOP the first time this parse touches a label/variable entry.</summary>
    private StrData D(int id)
    {
        var d = Str[id];
        if (id < StringTable.LabelStart) return d;
        if (_entryGen.Length <= id) Array.Resize(ref _entryGen, Math.Max(id + 1, _entryGen.Length * 2));
        if (_entryGen[id] != _gen)
        {
            _entryGen[id] = _gen;
            if (d.Type is COp.C_POS or COp.C_NAME or COp.C_USERFUNC or COp.C_USERFUNC_POS or COp.C_NOP)
            {
                d.Type = COp.C_NOP;
                d.Backpatch = -1;
                d.Label = -1;
                _touched.Add(id);
            }
        }
        return d;
    }

    // ------------------------------------------------------------------ errors

    private void Error(string message, int p) => throw new ParseError(message, _b, p);

    private void Warning(string message, int p) =>
        _warnings.Add($"{message} (line {(_b == _src.Bytes ? _src.LineAt(p) : _src.LineAt(_mainPos))})");

    // ------------------------------------------------------------------ bytecode output

    private static int GetValue(byte[] buf, int i) => buf[i] | (buf[i + 1] << 8) | (buf[i + 2] << 16);

    private static void SetValue(byte[] buf, int i, int n)
    {
        buf[i] = (byte)n;
        buf[i + 1] = (byte)(n >> 8);
        buf[i + 2] = (byte)(n >> 16);
    }

    /// <summary>add_scriptb: appends 1 byte.</summary>
    private void AddScriptB(int a)
    {
        if (_pos + 1 >= _code.Length) Array.Resize(ref _code, _code.Length + ScriptBlockSize);
        _code[_pos++] = (byte)a;
    }

    /// <summary>add_scriptc: c_op value, ( 01?????? )* 00??????, LSB first.</summary>
    private void AddScriptC(COp op) => AddScriptC((int)op);

    private void AddScriptC(int a)
    {
        while (a >= 0x40)
        {
            AddScriptB((a & 0x3f) | 0x40);
            a = (a - 0x40) >> 6;
        }
        AddScriptB(a);
    }

    /// <summary>add_scripti: integer, ( 11?????? )* 10??????, LSB first.</summary>
    private void AddScriptI(long a)
    {
        while (a > 0x3f)
        {
            AddScriptB((int)((a & 0x3f) | 0xc0));
            a >>= 6;
        }
        AddScriptB((int)((a & 0x3f) | 0x80));
    }

    /// <summary>add_scriptl: a str_data object (label/function/variable/integer).</summary>
    private void AddScriptL(int l)
    {
        var d = D(l);
        var backpatch = d.Backpatch;
        switch (d.Type)
        {
            case COp.C_POS:
            case COp.C_USERFUNC_POS:
                AddScriptC(COp.C_POS);
                AddScriptB(d.Label);
                AddScriptB(d.Label >> 8);
                AddScriptB(d.Label >> 16);
                break;
            case COp.C_NOP:
            case COp.C_USERFUNC:
                // Embedded data backpatch there is a possibility of label
                AddScriptC(COp.C_NAME);
                d.Backpatch = _pos;
                AddScriptB(backpatch);
                AddScriptB(backpatch >> 8);
                AddScriptB(backpatch >> 16);
                break;
            case COp.C_INT:
                AddScriptI(d.Val < 0 ? unchecked(-d.Val) : d.Val); // std::abs
                if (d.Val < 0) AddScriptC(COp.C_NEG); // Notice that this is negative, from jA (Rayce)
                break;
            default: // assume C_NAME
                AddScriptC(COp.C_NAME);
                AddScriptB(l);
                AddScriptB(l >> 8);
                AddScriptB(l >> 16);
                break;
        }
    }

    /// <summary>set_label: resolves the label and its back-patch chain.</summary>
    private void SetLabel(int l, int pos, int p)
    {
        var d = D(l);
        if (d.Type is COp.C_INT or COp.C_PARAM or COp.C_FUNC)
        {
            // Prevent overwriting constants values, parameters and built-in functions [Skotlex]
            Error("set_label: invalid label name", p);
            return;
        }
        if (d.Label != -1)
        {
            Error("set_label: dup label ", p);
            return;
        }
        d.Type = d.Type == COp.C_USERFUNC ? COp.C_USERFUNC_POS : COp.C_POS;
        d.Label = pos;
        for (var i = d.Backpatch; i >= 0 && i != 0x00ffffff;)
        {
            var next = GetValue(_code, i);
            _code[i - 1] = (byte)(d.Type == COp.C_USERFUNC ? COp.C_USERFUNC_POS : COp.C_POS); // always C_POS
            SetValue(_code, i, pos);
            i = next;
        }
    }

    // ------------------------------------------------------------------ lexing

    private byte At(int i) => (uint)i < (uint)_b.Length ? _b[i] : (byte)0;

    /// <summary>skip_space: spaces and/or comments.</summary>
    private int SkipSpace(int p)
    {
        if (p < 0) return p;
        for (; ; )
        {
            while (CType.IsSpace(At(p))) ++p;
            if (At(p) == '/' && At(p + 1) == '/')
            {
                // line comment
                while (At(p) != 0 && At(p) != '\n') ++p;
            }
            else if (At(p) == '/' && At(p + 1) == '*')
            {
                // block comment
                p += 2;
                for (; ; )
                {
                    if (At(p) == 0)
                    {
                        Warning("script:script->skip_space: end of file while parsing block comment. expected */", p);
                        return p;
                    }
                    if (At(p) == '*' && At(p + 1) == '/')
                    {
                        p += 2;
                        break;
                    }
                    ++p;
                }
            }
            else break;
        }
        return p;
    }

    /// <summary>skip_word: undercores and/or alphanumeric characters, and valid variable prefixes/postfixes.</summary>
    private int SkipWord(int p)
    {
        switch (At(p))
        {
            case (byte)'@': ++p; break; // temporary char variable
            case (byte)'#': p += At(p + 1) == '#' ? 2 : 1; break; // account variable
            case (byte)'\'': ++p; break; // instance variable
            case (byte)'.': p += At(p + 1) == '@' ? 2 : 1; break; // npc variable
            case (byte)'$': p += At(p + 1) == '@' ? 2 : 1; break; // global variable
        }
        while (CType.IsAlnum(At(p)) || At(p) == '_') ++p;
        if (At(p) == '$') p++; // string
        return p;
    }

    /// <summary>add_word: adds the word at <paramref name="p"/> to str_data.</summary>
    private int AddWord(int p)
    {
        var len = SkipWord(p) - p;
        if (len == 0)
            Error("script:add_word: invalid word. A word consists of undercores and/or alphanumeric characters, and valid variable prefixes/postfixes.", p);
        return Str.Add(_b.AsSpan(p, Math.Min(len, _b.Length - p)));
    }

    private bool IsUserFunction(int strId) => _env.UserFunctions.ContainsKey(CType.Latin1(Str.GetStr(strId)));

    // ------------------------------------------------------------------ generated lines

    /// <summary>
    /// parse_line on a sprintf'd line ("goto __IF0_FIN;" ...), parsed <paramref name="times"/> times in a row
    /// from its own buffer. <paramref name="p"/> is where the parser is, for error messages.
    /// </summary>
    private void ParseGenerated(int p, string text, int times = 1)
    {
        var saved = _b;
        if (saved == _src.Bytes) _mainPos = p;
        _b = Encoding.Latin1.GetBytes(text + "\0");
        try
        {
            var q = 0;
            for (var i = 0; i < times; i++) q = ParseLine(q);
        }
        finally
        {
            _b = saved;
        }
    }
}
