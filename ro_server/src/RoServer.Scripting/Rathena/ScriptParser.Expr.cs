// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0:
//   960-1060  parse_callfunc
//   1062-1078 parse_nextline
//   1080-1105 parse_variable_sub_push
//   1107-1265 parse_variable
//   1267-1291 is_number
//   1293-1416 parse_simpleexpr (strtoll(p, &np, 0) is ported as StrToLL)
//   1418-1479 parse_subexpr
//   1481-1493 parse_expr
//   1495-1548 parse_line
// Positions are indexes into _b (see ScriptParser.cs); "nullptr" results are -1.
namespace RoServer.Scripting.Rathena;

public sealed partial class ScriptParser
{
    /// <summary>parse_callfunc: a function call; the argument list can have parenthesis or not.</summary>
    private int ParseCallfunc(int p, bool requireParen, bool isCustom)
    {
        string arg;
        var ai = 0;
        char A(int i) => i < arg.Length ? arg[i] : '\0';

        var func = AddWord(p);
        var d = D(func);
        if (d.Type == COp.C_FUNC)
        {
            // buildin function
            AddScriptL(func);
            AddScriptC(COp.C_ARG);
            arg = _env.Buildins[(int)d.Val].Args;
            // SCRIPT_COMMAND_DEPRECATION is off by default: no warning
        }
        else if (d.Type is COp.C_USERFUNC or COp.C_USERFUNC_POS)
        {
            // script defined function
            AddScriptL(_env.CallsubRef);
            AddScriptC(COp.C_ARG);
            AddScriptL(func);
            arg = _env.Buildins[(int)D(_env.CallsubRef).Val].Args;
            if (arg.Length == 0) Error("parse_callfunc: callsub has no arguments, please review its definition", p);
            if (A(ai) != '*') ++ai; // count func as argument
        }
        else
        {
            var name = Str.GetStr(func);
            if (!isCustom && !_env.UserFunctions.ContainsKey(CType.Latin1(name)))
            {
                Error("parse_line: expect command, missing function name or calling undeclared function", p);
                return p;
            }
            AddScriptL(_env.CallfuncRef);
            AddScriptC(COp.C_ARG);
            AddScriptC(COp.C_STR);
            foreach (var ch in name) AddScriptB(ch);
            AddScriptB(0);
            arg = _env.Buildins[(int)D(_env.CallfuncRef).Val].Args;
            if (A(ai) != '*') ++ai;
        }

        p = SkipWord(p);
        p = SkipSpace(p);
        ref var cur = ref _curly[_curlyCount];
        cur.Type = CurlyType.ArgList;
        cur.Count = 0;
        int p2;
        if (At(p) == ';')
        {
            // <func name> ';'
            cur.Flag = ArglistNoParen;
        }
        else if (At(p) == '(' && At(p2 = SkipSpace(p + 1)) == ')')
        {
            // <func name> '(' ')'
            cur.Flag = ArglistParen;
            p = p2;
        }
        else
        {
            // <func name> <arg list>
            if (requireParen)
            {
                if (At(p) != '(') Error("need '('", p);
                ++p; // skip '('
                cur.Flag = ArglistParen;
            }
            else if (At(p) == '(')
                cur.Flag = ArglistUndefined;
            else
                cur.Flag = ArglistNoParen;
            ++_curlyCount;
            while (A(ai) != '\0')
            {
                p2 = ParseSubexpr(p, -1);
                if (p == p2) break; // not an argument
                if (A(ai) != '*') ++ai; // next argument

                p = SkipSpace(p2);
                if (A(ai) == '\0' || At(p) != ',') break; // no more arguments
                ++p; // skip comma
            }
            --_curlyCount;
        }
        if (A(ai) != '\0' && A(ai) != '?' && A(ai) != '*')
            Error("parse_callfunc: not enough arguments, expected ','", p);
        if (_curly[_curlyCount].Type != CurlyType.ArgList)
            Error("parse_callfunc: DEBUG last curly is not an argument list", p);
        if (_curly[_curlyCount].Flag == ArglistParen)
        {
            if (At(p) != ')') Error("parse_callfunc: expected ')' to close argument list", p);
            ++p;
        }
        AddScriptC(COp.C_FUNC);
        return p;
    }

    /// <summary>parse_nextline: end of a logical line; fixes up '-' labels.</summary>
    private void ParseNextLine(bool first, int p)
    {
        if (!first)
        {
            AddScriptC(COp.C_EOL); // mark end of line for stack cleanup
            SetLabel(StringTable.LabelNextLine, _pos, p); // fix up '-' labels
        }

        // initialize data for new '-' label fix up scheduling
        var d = Str[StringTable.LabelNextLine];
        d.Type = COp.C_NOP;
        d.Backpatch = -1;
        d.Label = -1;
    }

    /// <summary>parse_variable_sub_push: pushes a variable, with getelementofarray when indexed.</summary>
    private void ParseVariableSubPush(int word, int p2)
    {
        if (p2 >= 0)
        {
            // Process the variable index
            AddScriptL(_env.GetElementOfArrayRef);
            AddScriptC(COp.C_ARG);
            AddScriptL(word);

            var p3 = ParseSubexpr(p2 + 1, 1);
            p3 = SkipSpace(p3);
            if (At(p3) != ']') Error("Missing closing ']' parenthesis for the variable assignment.", p3);
            AddScriptC(COp.C_FUNC);
        }
        else AddScriptL(word); // No array index, simply push the variable or value onto the stack
    }

    /// <summary>parse_variable: an assignment with =, +=, ++ etc. Returns -1 when this is not one.</summary>
    private int ParseVariable(int p)
    {
        var type = COp.C_NOP;
        var p2 = -1;
        var var_ = p;

        if (At(p) == '+' && At(p + 1) == '+') type = COp.C_ADD_PRE; // pre ++
        else if (At(p) == '-' && At(p + 1) == '-') type = COp.C_SUB_PRE; // pre --

        if (type != COp.C_NOP) var_ = p = SkipSpace(p + 2);

        // skip the variable where applicable
        p = SkipWord(p);
        p = SkipSpace(p);

        if (At(p) == '[')
        {
            // array variable so process the array as appropriate
            var j = 1;
            for (p2 = p; ; )
            {
                if (At(p) == 0) Error("Missing right expression or closing bracket for variable.", p); // rAthena reads on past the buffer here
                if (At(p++) == ']' && --j == 0) break;
                if (At(p) == '[') ++j;
            }
            p = SkipSpace(p);
        }

        if (type == COp.C_NOP)
        {
            byte c0 = At(p), c1 = At(p + 1);
            if (c0 == '=' && c1 != '=') type = COp.C_EQ; // =
            else if (c0 == '+' && c1 == '=') type = COp.C_ADD; // +=
            else if (c0 == '-' && c1 == '=') type = COp.C_SUB; // -=
            else if (c0 == '^' && c1 == '=') type = COp.C_XOR; // ^=
            else if (c0 == '|' && c1 == '=') type = COp.C_OR; // |=
            else if (c0 == '&' && c1 == '=') type = COp.C_AND; // &=
            else if (c0 == '*' && c1 == '=') type = COp.C_MUL; // *=
            else if (c0 == '/' && c1 == '=') type = COp.C_DIV; // /=
            else if (c0 == '%' && c1 == '=') type = COp.C_MOD; // %=
            else if (c0 == '~' && c1 == '=') type = COp.C_NOT; // ~=
            else if (c0 == '+' && c1 == '+') type = COp.C_ADD_POST; // post ++
            else if (c0 == '-' && c1 == '-') type = COp.C_SUB_POST; // post --
            else if (c0 == '<' && c1 == '<' && At(p + 2) == '=') type = COp.C_L_SHIFT; // <<=
            else if (c0 == '>' && c1 == '>' && At(p + 2) == '=') type = COp.C_R_SHIFT; // >>=
            else return -1; // failed to find a matching operator combination so invalid
        }

        switch (type)
        {
            case COp.C_ADD_PRE:
            case COp.C_SUB_PRE:
                break;
            case COp.C_EQ:
                p = SkipSpace(p + 1);
                break;
            case COp.C_L_SHIFT:
            case COp.C_R_SHIFT:
                p = SkipSpace(p + 3);
                break;
            default:
                p = SkipSpace(p + 2);
                break;
        }

        // push the set function onto the stack
        AddScriptL(_env.SetRef);
        AddScriptC(COp.C_ARG);

        // always append parenthesis to avoid errors
        _curly[_curlyCount].Type = CurlyType.ArgList;
        _curly[_curlyCount].Count = 0;
        _curly[_curlyCount].Flag = ArglistParen;
        ++_curlyCount;

        // parse the variable currently being modified
        var word = AddWord(var_);

        if (D(word).Type is COp.C_FUNC or COp.C_USERFUNC or COp.C_USERFUNC_POS)
            Error("Cannot modify a variable which has the same name as a function or label.", p);

        ParseVariableSubPush(word, p2);

        if (type != COp.C_EQ)
            ParseVariableSubPush(word, p2); // Push variable onto the stack once again (first argument of setr)

        if (type is COp.C_ADD_POST or COp.C_SUB_POST)
        {
            AddScriptI(1);
            AddScriptC(type == COp.C_ADD_POST ? COp.C_ADD : COp.C_SUB);
            ParseVariableSubPush(word, p2); // Push variable onto the stack (third argument of setr)
        }
        else if (type is COp.C_ADD_PRE or COp.C_SUB_PRE)
        {
            AddScriptI(1);
            AddScriptC(type == COp.C_ADD_PRE ? COp.C_ADD : COp.C_SUB);
        }
        else
        {
            // Process the value as an expression
            p = ParseSubexpr(p, -1);
            if (type != COp.C_EQ) AddScriptC(type); // push the type of modifier onto the stack
        }

        --_curlyCount;
        AddScriptC(COp.C_FUNC);
        return p;
    }

    /// <summary>is_number: a number literal, not an NPC name constant that starts with a digit.</summary>
    private bool IsNumber(int p)
    {
        if (At(p) is (byte)'-' or (byte)'+') p++;
        var np = p;
        if (At(p) == '0' && At(p + 1) == 'x')
        {
            p += 2;
            np = p;
            while (CType.IsXDigit(At(np))) np++; // Hexadecimal
        }
        else
        {
            while (CType.IsDigit(At(np))) np++; // Decimal
        }
        return p != np && At(np) != '_' && !CType.IsAlpha(At(np));
    }

    /// <summary>strtoll(p, &amp;np, 0) on the current buffer; <paramref name="range"/> is errno == ERANGE.</summary>
    private long StrToLL(int p, out int np, out bool range)
    {
        range = false;
        var s = p;
        while (CType.IsSpace(At(s))) s++;
        var neg = false;
        if (At(s) is (byte)'+' or (byte)'-') { neg = At(s) == '-'; s++; }
        var radix = 10;
        if (At(s) == '0' && (At(s + 1) | 0x20) == 'x' && CType.IsXDigit(At(s + 2))) { radix = 16; s += 2; }
        else if (At(s) == '0') radix = 8;
        var start = s;
        ulong acc = 0;
        var limit = neg ? (ulong)long.MaxValue + 1 : long.MaxValue;
        for (; ; s++)
        {
            int digit;
            var c = At(s);
            if (CType.IsDigit(c)) digit = c - '0';
            else if (CType.IsAlpha(c)) digit = (c | 0x20) - 'a' + 10;
            else break;
            if (digit >= radix) break;
            if (range) continue;
            if (acc > (limit - (ulong)digit) / (ulong)radix) { range = true; continue; }
            acc = acc * (ulong)radix + (ulong)digit;
        }
        if (s == start) { np = p; return 0; }
        np = s;
        if (range) return neg ? long.MinValue : long.MaxValue;
        return neg ? unchecked(-(long)acc) : (long)acc;
    }

    /// <summary>parse_simpleexpr: a parenthesised expression, number, string, or name.</summary>
    private int ParseSimpleexpr(int p)
    {
        int i;
        p = SkipSpace(p);

        if (At(p) is (byte)';' or (byte)',') Error("parse_simpleexpr: unexpected end of expression", p);
        if (At(p) == '(')
        {
            if ((i = _curlyCount - 1) >= 0 && _curly[i].Type == CurlyType.ArgList)
                ++_curly[i].Count;
            p = ParseSubexpr(p + 1, -1);
            p = SkipSpace(p);
            if ((i = _curlyCount - 1) >= 0 && _curly[i].Type == CurlyType.ArgList &&
                _curly[i].Flag == ArglistUndefined && --_curly[i].Count == 0)
            {
                if (At(p) == ',')
                {
                    _curly[i].Flag = ArglistParen;
                    return p;
                }
                _curly[i].Flag = ArglistNoParen;
            }
            if (At(p) != ')') Error("parse_simpleexpr: unmatched ')'", p);
            ++p;
        }
        else if (IsNumber(p))
        {
            // Skip leading zeroes
            while (At(p) == '0' && CType.IsDigit(At(p + 1))) p++;

            var v = StrToLL(p, out var np, out var range);
            if (range && v == long.MinValue) Warning("parse_simpleexpr: underflow detected, capping value to SCRIPT_INT_MIN", p);
            else if (range && v == long.MaxValue) Warning("parse_simpleexpr: overflow detected, capping value to SCRIPT_INT_MAX", p);

            AddScriptI(v);
            p = np;
        }
        else if (At(p) == '"')
        {
            AddScriptC(COp.C_STR);
            p++;
            while (At(p) != 0 && At(p) != '"')
            {
                if (At(p - 1) <= 0x7e && At(p) == '\\')
                {
                    var len = CType.SkipEscapedC(_b, p) - p;
                    var buf = CType.UnescapeC(_b, p, len);
                    if (buf.Count != 1)
                        Warning($"parse_simpleexpr: unexpected length {buf.Count} after unescape", p);
                    p += len;
                    AddScriptB(buf.Count > 0 ? buf[0] : 0);
                    continue;
                }
                if (At(p) == '\n') Error("parse_simpleexpr: unexpected newline @ string", p);
                AddScriptB(At(p++));
            }
            if (At(p) == 0) Error("parse_simpleexpr: unexpected eof @ string", p);
            AddScriptB(0);
            p++; // '"'
        }
        else
        {
            // label , register , function etc
            if (SkipWord(p) == p) Error("parse_simpleexpr: unexpected character", p);

            var l = AddWord(p);
            if (D(l).Type is COp.C_FUNC or COp.C_USERFUNC or COp.C_USERFUNC_POS)
                return ParseCallfunc(p, true, false);
            if (IsUserFunction(l))
                return ParseCallfunc(p, true, true);

            var pv = ParseVariable(p);
            if (pv >= 0) return pv; // successfully processed a variable assignment

            // SCRIPT_CONSTANT_DEPRECATION is off by default: no warning
            p = SkipWord(p);
            if (At(p) == '[')
            {
                // array(name[i] => getelementofarray(name,i) )
                AddScriptL(_env.GetElementOfArrayRef);
                AddScriptC(COp.C_ARG);
                AddScriptL(l);

                p = ParseSubexpr(p + 1, -1);
                p = SkipSpace(p);
                if (At(p) != ']') Error("parse_simpleexpr: unmatched ']'", p);
                ++p;
                AddScriptC(COp.C_FUNC);
            }
            else AddScriptL(l);
        }
        return p;
    }

    /// <summary>parse_subexpr: operators with precedence above <paramref name="limit"/>.</summary>
    private int ParseSubexpr(int p, int limit)
    {
        p = SkipSpace(p);

        if (At(p) == '-')
        {
            var tmpp = SkipSpace(p + 1);
            if (At(tmpp) is (byte)';' or (byte)',')
            {
                AddScriptL(StringTable.LabelNextLine);
                p++;
                return p;
            }
        }

        if ((At(p) == '+' && At(p + 1) == '+') || (At(p) == '-' && At(p + 1) == '-')) // Pre ++ -- operators
        {
            p = ParseVariable(p);
            if (p < 0) Error("parse_subexpr: expected a variable after ++/--", 0); // rAthena dereferences nullptr here
        }
        else if (At(p) is (byte)'-' or (byte)'!' or (byte)'~') // Unary - ! ~ operators
        {
            var op = At(p) switch { (byte)'-' => COp.C_NEG, (byte)'!' => COp.C_LNOT, _ => COp.C_NOT };
            p = ParseSubexpr(p + 1, 11);
            AddScriptC(op);
        }
        else p = ParseSimpleexpr(p);
        p = SkipSpace(p);
        for (; ; )
        {
            COp op;
            int opl, len;
            byte c = At(p), c1 = At(p + 1);
            if (c == '?') { op = COp.C_OP3; opl = 0; len = 1; }
            else if (c == '+' && c1 != '+') { op = COp.C_ADD; opl = 9; len = 1; }
            else if (c == '-' && c1 != '-') { op = COp.C_SUB; opl = 9; len = 1; }
            else if (c == '*') { op = COp.C_MUL; opl = 10; len = 1; }
            else if (c == '/') { op = COp.C_DIV; opl = 10; len = 1; }
            else if (c == '%') { op = COp.C_MOD; opl = 10; len = 1; }
            else if (c == '&' && c1 == '&') { op = COp.C_LAND; opl = 2; len = 2; }
            else if (c == '&') { op = COp.C_AND; opl = 5; len = 1; }
            else if (c == '|' && c1 == '|') { op = COp.C_LOR; opl = 1; len = 2; }
            else if (c == '|') { op = COp.C_OR; opl = 3; len = 1; }
            else if (c == '^') { op = COp.C_XOR; opl = 4; len = 1; }
            else if (c == '=' && c1 == '=') { op = COp.C_EQ; opl = 6; len = 2; }
            else if (c == '!' && c1 == '=') { op = COp.C_NE; opl = 6; len = 2; }
            else if (c == '>' && c1 == '>') { op = COp.C_R_SHIFT; opl = 8; len = 2; }
            else if (c == '>' && c1 == '=') { op = COp.C_GE; opl = 7; len = 2; }
            else if (c == '>') { op = COp.C_GT; opl = 7; len = 1; }
            else if (c == '<' && c1 == '<') { op = COp.C_L_SHIFT; opl = 8; len = 2; }
            else if (c == '<' && c1 == '=') { op = COp.C_LE; opl = 7; len = 2; }
            else if (c == '<') { op = COp.C_LT; opl = 7; len = 1; }
            else break;
            if (opl <= limit) break;

            p += len;
            if (op == COp.C_OP3)
            {
                p = ParseSubexpr(p, -1);
                p = SkipSpace(p);
                if (At(p++) != ':') Error("parse_subexpr: expected ':'", p - 1);
                p = ParseSubexpr(p, -1);
            }
            else p = ParseSubexpr(p, opl);
            AddScriptC(op);
            p = SkipSpace(p);
        }
        return p; // return first untreated operator
    }

    /// <summary>parse_expr.</summary>
    private int ParseExpr(int p)
    {
        switch (At(p))
        {
            case (byte)')' or (byte)';' or (byte)':' or (byte)'[' or (byte)']' or (byte)'}':
                Error("parse_expr: unexpected character", p);
                break;
        }
        return ParseSubexpr(p, -1);
    }

    /// <summary>parse_line: one statement.</summary>
    private int ParseLine(int p)
    {
        p = SkipSpace(p);
        if (At(p) == ';')
        {
            // Close decision for if(); for(); while();
            return ParseSyntaxClose(p + 1);
        }
        if (At(p) == ')' && _forFlag != 0) return p + 1;

        p = SkipSpace(p);
        if (At(p) == '{')
        {
            _curly[_curlyCount].Type = CurlyType.Null;
            _curly[_curlyCount].Count = -1;
            _curly[_curlyCount].Index = -1;
            _curlyCount++;
            return p + 1;
        }
        if (At(p) == '}') return ParseCurlyClose(p);

        // Syntax-related processing
        var p2 = ParseSyntax(p);
        if (p2 >= 0) return p2;

        // attempt to process a variable assignment
        p2 = ParseVariable(p);
        if (p2 >= 0) return ParseSyntaxClose(p2 + 1); // variable assignment processed so leave the method

        p = ParseCallfunc(p, false, false);
        p = SkipSpace(p);

        if (_forFlag != 0)
        {
            if (At(p) != ')') Error("parse_line: expected ')'", p);
        }
        else if (At(p) != ';') Error("parse_line: expected ';'", p);

        // Binding decision for if(), for(), while()
        return ParseSyntaxClose(p + 1);
    }
}
