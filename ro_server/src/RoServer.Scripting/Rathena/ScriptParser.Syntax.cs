// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0:
//   1550-1606 parse_curly_close
//   1608-2037 parse_syntax (break, case, continue, default, do, for, function, if, switch, while)
//   2039-2050 parse_syntax_close
//   2052-2226 parse_syntax_close_sub
// The sprintf'd helper lines are parsed with ParseGenerated (see ScriptParser.cs).
namespace RoServer.Scripting.Rathena;

public sealed partial class ScriptParser
{
    /// <summary>parse_line(label) with a TYPE_NULL curly pushed around it, as rAthena does.</summary>
    private void ParseNullLine(int p, string label, int times = 1)
    {
        _curly[_curlyCount++].Type = CurlyType.Null;
        ParseGenerated(p, label, times);
        _curlyCount--;
    }

    private void Label(string name, int p) => SetLabel(Str.Add(name), _pos, p);

    /// <summary>parse_curly_close: '}'.</summary>
    private int ParseCurlyClose(int p)
    {
        if (_curlyCount <= 0)
        {
            Error("parse_curly_close: unexpected string", p);
            return p + 1;
        }
        if (_curly[_curlyCount - 1].Type == CurlyType.Null)
        {
            _curlyCount--;
            // Close decision  if, for , while
            return ParseSyntaxClose(p + 1);
        }
        if (_curly[_curlyCount - 1].Type == CurlyType.Switch)
        {
            // Closing switch()
            var pos = _curlyCount - 1;
            var idx = _curly[pos].Index;
            // Remove temporary variables
            ParseNullLine(p, $"set $@__SW{idx:x}_VAL,0;");
            // Go to the end pointer unconditionally
            ParseNullLine(p, $"goto __SW{idx:x}_FIN;");
            // You are here labeled
            Label($"__SW{idx:x}_{_curly[pos].Count:x}", p);
            if (_curly[pos].Flag != 0)
            {
                // Exists default
                ParseNullLine(p, $"goto __SW{idx:x}_DEF;");
            }
            // Label end
            Label($"__SW{idx:x}_FIN", p);
            _curly[pos].CaseLabels = null; // free the list of case label
            _curlyCount--;
            // Closing decision if, for , while
            return ParseSyntaxClose(p + 1);
        }
        Error("parse_curly_close: unexpected string", p);
        return p + 1;
    }

    /// <summary>parse_syntax: break, case, continue, default, do, for, function, if, switch, while. -1 when none.</summary>
    private int ParseSyntax(int p)
    {
        var p2 = SkipWord(p);
        var word = _b.AsSpan(p, Math.Max(0, Math.Min(p2, _b.Length) - p));

        switch (At(p))
        {
            case (byte)'B':
            case (byte)'b':
                if (p2 - p == 5 && CType.EqualsNoCase(word, "break"))
                {
                    // break Processing
                    string? label = null;
                    var pos = _curlyCount - 1;
                    while (pos >= 0)
                    {
                        var c = _curly[pos];
                        if (c.Type == CurlyType.Do) { label = $"goto __DO{c.Index:x}_FIN;"; break; }
                        if (c.Type == CurlyType.For) { label = $"goto __FR{c.Index:x}_FIN;"; break; }
                        if (c.Type == CurlyType.While) { label = $"goto __WL{c.Index:x}_FIN;"; break; }
                        if (c.Type == CurlyType.Switch) { label = $"goto __SW{c.Index:x}_FIN;"; break; }
                        pos--;
                    }
                    if (pos < 0) Error("parse_syntax: unexpected 'break'", p);
                    else ParseNullLine(p, label!);
                    p = SkipSpace(p2);
                    if (At(p) != ';') Error("parse_syntax: expected ';'", p);
                    // Closing decision if, for , while
                    return ParseSyntaxClose(p + 1);
                }
                break;
            case (byte)'c':
            case (byte)'C':
                if (p2 - p == 4 && CType.EqualsNoCase(word, "case"))
                {
                    //Processing case
                    var pos = _curlyCount - 1;
                    if (pos < 0 || _curly[pos].Type != CurlyType.Switch)
                    {
                        Error("parse_syntax: unexpected 'case' ", p);
                        return p + 1;
                    }
                    var idx = _curly[pos].Index;
                    if (_curly[pos].Count != 1)
                    {
                        //Jump for FALLTHRU
                        ParseNullLine(p, $"goto __SW{idx:x}_{_curly[pos].Count:x}J;");
                        // You are here labeled
                        Label($"__SW{idx:x}_{_curly[pos].Count:x}", p);
                    }
                    //Decision statement switch
                    p = SkipSpace(p2);
                    if (p == p2) Error("parse_syntax: expected a space ' '", p);
                    long v;
                    // check whether case label is integer or not
                    if (IsNumber(p))
                    {
                        //Numeric value
                        v = (int)StrToLL(p, out var np, out _); // (int32)strtol
                        if ((At(p) == '-' || At(p) == '+') && CType.IsDigit(At(p + 1))) // pre-skip because '-' can not skip_word
                            p++;
                        p = SkipWord(p);
                        if (np != p) Error("parse_syntax: 'case' label is not an integer", np);
                    }
                    else
                    {
                        //Check for constants
                        p2 = SkipWord(p);
                        if (!_env.TryGetConstant(_b.AsSpan(p, p2 - p), out v))
                            Error("parse_syntax: 'case' label is not an integer", p);
                        p = SkipWord(p);
                    }
                    p = SkipSpace(p);
                    if (At(p) != ':') Error("parse_syntax: expect ':'", p);
                    // Bad I do not parse twice
                    ParseNullLine(p, $"if({v} != $@__SW{idx:x}_VAL) goto __SW{idx:x}_{_curly[pos].Count + 1:x};", times: 2);
                    if (_curly[pos].Count != 1)
                    {
                        // Label after the completion of FALLTHRU
                        Label($"__SW{idx:x}_{_curly[pos].Count:x}J", p);
                    }
                    // check duplication of case label [Rayce]
                    _curly[pos].CaseLabels ??= [];
                    if (!_curly[pos].CaseLabels!.Add(v)) Error("parse_syntax: dup 'case'", p);

                    ParseNullLine(p, $"set $@__SW{idx:x}_VAL,0;");
                    _curly[pos].Count++;
                    return p + 1;
                }
                else if (p2 - p == 8 && CType.EqualsNoCase(word, "continue"))
                {
                    // Processing continue
                    string? label = null;
                    var pos = _curlyCount - 1;
                    while (pos >= 0)
                    {
                        var c = _curly[pos];
                        if (c.Type == CurlyType.Do)
                        {
                            label = $"goto __DO{c.Index:x}_NXT;";
                            _curly[pos].Flag = 1; //Flag put the link for continue
                            break;
                        }
                        if (c.Type == CurlyType.For) { label = $"goto __FR{c.Index:x}_NXT;"; break; }
                        if (c.Type == CurlyType.While) { label = $"goto __WL{c.Index:x}_NXT;"; break; }
                        pos--;
                    }
                    if (pos < 0) Error("parse_syntax: unexpected 'continue'", p);
                    else ParseNullLine(p, label!);
                    p = SkipSpace(p2);
                    if (At(p) != ';') Error("parse_syntax: expected ';'", p);
                    //Closing decision if, for , while
                    return ParseSyntaxClose(p + 1);
                }
                break;
            case (byte)'d':
            case (byte)'D':
                if (p2 - p == 7 && CType.EqualsNoCase(word, "default"))
                {
                    // Switch - default processing
                    var pos = _curlyCount - 1;
                    if (pos < 0 || _curly[pos].Type != CurlyType.Switch)
                        Error("parse_syntax: unexpected 'default'", p);
                    else if (_curly[pos].Flag != 0)
                        Error("parse_syntax: dup 'default'", p);
                    else
                    {
                        var idx = _curly[pos].Index;
                        // Put the label location
                        p = SkipSpace(p2);
                        if (At(p) != ':') Error("parse_syntax: expected ':'", p);
                        Label($"__SW{idx:x}_{_curly[pos].Count:x}", p);

                        // Skip to the next link w/o condition
                        ParseNullLine(p, $"goto __SW{idx:x}_{_curly[pos].Count + 1:x};");

                        // The default label
                        Label($"__SW{idx:x}_DEF", p);

                        _curly[_curlyCount - 1].Flag = 1;
                        _curly[pos].Count++;
                    }
                    return p + 1;
                }
                else if (p2 - p == 2 && CType.EqualsNoCase(word, "do"))
                {
                    p = SkipSpace(p2);
                    ref var c = ref _curly[_curlyCount];
                    c.Type = CurlyType.Do;
                    c.Count = 1;
                    c.Index = _syntaxIndex++;
                    c.Flag = 0;
                    // Label of the (do) form here
                    Label($"__DO{c.Index:x}_BGN", p);
                    _curlyCount++;
                    return p;
                }
                break;
            case (byte)'f':
            case (byte)'F':
                if (p2 - p == 3 && CType.EqualsNoCase(word, "for"))
                {
                    var pos = _curlyCount;
                    _curly[pos].Type = CurlyType.For;
                    _curly[pos].Count = 1;
                    _curly[pos].Index = _syntaxIndex++;
                    _curly[pos].Flag = 0;
                    _curlyCount++;
                    var idx = _curly[pos].Index;

                    p = SkipSpace(p2);

                    if (At(p) != '(') Error("parse_syntax: expected '('", p);
                    p++;

                    // Execute the initialization statement
                    _curly[_curlyCount++].Type = CurlyType.Null;
                    p = ParseLine(p);
                    _curlyCount--;

                    // Form the start of label decision
                    Label($"__FR{idx:x}_J", p);

                    p = SkipSpace(p);
                    if (At(p) == ';')
                    {
                        // For (; Because the pattern of always true ;)
                    }
                    else
                    {
                        // Skip to the end point if the condition is false
                        AddScriptL(Str.Add("jump_zero"));
                        AddScriptC(COp.C_ARG);
                        p = ParseExpr(p);
                        p = SkipSpace(p);
                        AddScriptL(Str.Add($"__FR{idx:x}_FIN"));
                        AddScriptC(COp.C_FUNC);
                    }
                    if (At(p) != ';') Error("parse_syntax: expected ';'", p);
                    p++;

                    // Skip to the beginning of the loop
                    ParseNullLine(p, $"goto __FR{idx:x}_BGN;");

                    // Labels to form the next loop
                    Label($"__FR{idx:x}_NXT", p);

                    // Process the next time you enter the loop
                    // A ')' last for; flag to be treated as'
                    _forFlag = 1;
                    _curly[_curlyCount++].Type = CurlyType.Null;
                    p = ParseLine(p);
                    _curlyCount--;
                    _forFlag = 0;

                    // Skip to the determination process conditions
                    ParseNullLine(p, $"goto __FR{idx:x}_J;");

                    // Loop start labeling
                    Label($"__FR{idx:x}_BGN", p);
                    return p;
                }
                else if (p2 - p == 8 && CType.EqualsNoCase(word, "function"))
                {
                    // internal script function
                    var funcName = SkipSpace(p2);
                    p = SkipWord(funcName);
                    if (p == funcName) Error("parse_syntax:function: function name is missing or invalid", p);
                    p2 = SkipSpace(p);
                    if (At(p2) == ';')
                    {
                        // function <name> ;
                        // function declaration - just register the name
                        var l = AddWord(funcName);
                        var d = D(l);
                        if (d.Type == COp.C_NOP) d.Type = COp.C_USERFUNC; // register only, if the name was not used by something else
                        else if (d.Type == COp.C_USERFUNC) { } // already registered
                        else Error("parse_syntax:function: function name is invalid", funcName);

                        // Close condition of if, for, while
                        return ParseSyntaxClose(p2 + 1);
                    }
                    if (At(p2) == '{')
                    {
                        // function <name> <line/block of code>
                        ref var c = ref _curly[_curlyCount];
                        c.Type = CurlyType.UserFunc;
                        c.Count = 1;
                        c.Index = _syntaxIndex++;
                        c.Flag = 0;
                        ++_curlyCount;

                        // Jump over the function code
                        _curly[_curlyCount].Type = CurlyType.Null;
                        ++_curlyCount;
                        ParseGenerated(p, $"goto __FN{_curly[_curlyCount - 2].Index:x}_FIN;");
                        --_curlyCount;

                        // Set the position of the function (label)
                        var l = AddWord(funcName);
                        var d = D(l);
                        if (d.Type is COp.C_NOP or COp.C_USERFUNC) // register only, if the name was not used by something else
                        {
                            d.Type = COp.C_USERFUNC;
                            SetLabel(l, _pos, p);
                            if ((_options & ParseOptions.UseLabelDb) != 0) LabelDbPut(Str.GetStr(l), _pos);
                        }
                        else Error("parse_syntax:function: function name is invalid", funcName);

                        return SkipSpace(p);
                    }
                    Error("expect ';' or '{' at function syntax", p);
                }
                break;
            case (byte)'i':
            case (byte)'I':
                if (p2 - p == 2 && CType.EqualsNoCase(word, "if"))
                {
                    // If process
                    p = SkipSpace(p2);
                    if (At(p) != '(') Error("need '('", p); //Prevent if this {} non-c syntax. from Rayce (jA)
                    ref var c = ref _curly[_curlyCount];
                    c.Type = CurlyType.If;
                    c.Count = 1;
                    c.Index = _syntaxIndex++;
                    c.Flag = 0;
                    var label = $"__IF{c.Index:x}_{c.Count:x}";
                    _curlyCount++;
                    AddScriptL(Str.Add("jump_zero"));
                    AddScriptC(COp.C_ARG);
                    p = ParseExpr(p);
                    p = SkipSpace(p);
                    AddScriptL(Str.Add(label));
                    AddScriptC(COp.C_FUNC);
                    return p;
                }
                break;
            case (byte)'s':
            case (byte)'S':
                if (p2 - p == 6 && CType.EqualsNoCase(word, "switch"))
                {
                    // Processing of switch ()
                    p = SkipSpace(p2);
                    if (At(p) != '(') Error("need '('", p);
                    ref var c = ref _curly[_curlyCount];
                    c.Type = CurlyType.Switch;
                    c.Count = 1;
                    c.Index = _syntaxIndex++;
                    c.Flag = 0;
                    var label = $"$@__SW{c.Index:x}_VAL";
                    _curlyCount++;
                    AddScriptL(Str.Add("set"));
                    AddScriptC(COp.C_ARG);
                    AddScriptL(Str.Add(label));
                    p = ParseExpr(p);
                    p = SkipSpace(p);
                    if (At(p) != '{') Error("parse_syntax: expected '{'", p);
                    AddScriptC(COp.C_FUNC);
                    return p + 1;
                }
                break;
            case (byte)'w':
            case (byte)'W':
                if (p2 - p == 5 && CType.EqualsNoCase(word, "while"))
                {
                    p = SkipSpace(p2);
                    if (At(p) != '(') Error("need '('", p);
                    ref var c = ref _curly[_curlyCount];
                    c.Type = CurlyType.While;
                    c.Count = 1;
                    c.Index = _syntaxIndex++;
                    c.Flag = 0;
                    // Form the start of label decision
                    Label($"__WL{c.Index:x}_NXT", p);

                    // Skip to the end point if the condition is false
                    var label = $"__WL{c.Index:x}_FIN";
                    _curlyCount++;
                    AddScriptL(Str.Add("jump_zero"));
                    AddScriptC(COp.C_ARG);
                    p = ParseExpr(p);
                    p = SkipSpace(p);
                    AddScriptL(Str.Add(label));
                    AddScriptC(COp.C_FUNC);
                    return p;
                }
                break;
        }
        return -1;
    }

    /// <summary>parse_syntax_close: closes if/for/while/do as often as they end here.</summary>
    private int ParseSyntaxClose(int p)
    {
        // If (...) for (...) hoge (); as to make sure closed closed once again
        bool flag;
        do
        {
            p = ParseSyntaxCloseSub(p, out flag);
        } while (flag);
        return p;
    }

    /// <summary>parse_syntax_close_sub: flag true when a block was closed.</summary>
    private int ParseSyntaxCloseSub(int p, out bool flag)
    {
        var pos = _curlyCount - 1;
        flag = true;

        if (_curlyCount <= 0)
        {
            flag = false;
            return p;
        }
        if (_curly[pos].Type == CurlyType.If)
        {
            var bp = p;
            var idx = _curly[pos].Index;

            // if-block and else-block end is a new line
            ParseNextLine(false, p);

            // Skip to the last location if
            ParseNullLine(p, $"goto __IF{idx:x}_FIN;");

            // Put the label of the location
            Label($"__IF{idx:x}_{_curly[pos].Count:x}", p);

            _curly[pos].Count++;
            p = SkipSpace(p);
            var p2 = SkipWord(p);
            if (_curly[pos].Flag == 0 && p2 - p == 4 && CType.EqualsNoCase(_b.AsSpan(p, 4), "else"))
            {
                // else  or else - if
                p = SkipSpace(p2);
                p2 = SkipWord(p);
                if (p2 - p == 2 && CType.EqualsNoCase(_b.AsSpan(p, 2), "if"))
                {
                    // else - if
                    p = SkipSpace(p2);
                    if (At(p) != '(') Error("need '('", p);
                    var label = $"__IF{idx:x}_{_curly[pos].Count:x}";
                    AddScriptL(Str.Add("jump_zero"));
                    AddScriptC(COp.C_ARG);
                    p = ParseExpr(p);
                    p = SkipSpace(p);
                    AddScriptL(Str.Add(label));
                    AddScriptC(COp.C_FUNC);
                    flag = false;
                    return p;
                }
                // else
                if (_curly[pos].Flag == 0)
                {
                    _curly[pos].Flag = 1;
                    flag = false;
                    return p;
                }
            }
            // Close if
            _curlyCount--;
            // Put the label of the final location
            Label($"__IF{idx:x}_FIN", p);
            if (_curly[pos].Flag == 1)
            {
                // Because the position of the pointer is the same if not else for this
                return bp;
            }
            return p;
        }
        if (_curly[pos].Type == CurlyType.Do)
        {
            var idx = _curly[pos].Index;
            if (_curly[pos].Flag != 0)
            {
                // (Come here continue) to form the label here
                Label($"__DO{idx:x}_NXT", p);
            }

            // Skip to the end point if the condition is false
            p = SkipSpace(p);
            var p2 = SkipWord(p);
            if (p2 - p != 5 || !CType.EqualsNoCase(_b.AsSpan(p, 5), "while"))
                Error("parse_syntax: expected 'while'", p);

            p = SkipSpace(p2);
            if (At(p) != '(') Error("need '('", p);

            // do-block end is a new line
            ParseNextLine(false, p);

            AddScriptL(Str.Add("jump_zero"));
            AddScriptC(COp.C_ARG);
            p = ParseExpr(p);
            p = SkipSpace(p);
            AddScriptL(Str.Add($"__DO{idx:x}_FIN"));
            AddScriptC(COp.C_FUNC);

            // Skip to the starting point
            ParseNullLine(p, $"goto __DO{idx:x}_BGN;");

            // Form label of the end point conditions
            Label($"__DO{idx:x}_FIN", p);
            p = SkipSpace(p);
            if (At(p) != ';')
            {
                Error("parse_syntax: expected ';'", p);
                return p + 1;
            }
            p++;
            _curlyCount--;
            return p;
        }
        if (_curly[pos].Type == CurlyType.For)
        {
            var idx = _curly[pos].Index;
            // for-block end is a new line
            ParseNextLine(false, p);

            // Skip to the next loop
            ParseNullLine(p, $"goto __FR{idx:x}_NXT;");

            // End for labeling
            Label($"__FR{idx:x}_FIN", p);
            _curlyCount--;
            return p;
        }
        if (_curly[pos].Type == CurlyType.While)
        {
            var idx = _curly[pos].Index;
            // while-block end is a new line
            ParseNextLine(false, p);

            // Skip to the decision while
            ParseNullLine(p, $"goto __WL{idx:x}_NXT;");

            // End while labeling
            Label($"__WL{idx:x}_FIN", p);
            _curlyCount--;
            return p;
        }
        if (_curly[_curlyCount - 1].Type == CurlyType.UserFunc)
        {
            var pos2 = _curlyCount - 1;
            // Back
            ParseNullLine(p, "return;");

            // Put the label of the location
            Label($"__FN{_curly[pos2].Index:x}_FIN", p);
            _curlyCount--;
            return p;
        }
        flag = false;
        return p;
    }
}
