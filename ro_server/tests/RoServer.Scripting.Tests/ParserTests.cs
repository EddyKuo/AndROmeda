using System.Text;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

/// <summary>Parser behaviour, checked through the bytecode and by running it.</summary>
public sealed class ParserTests
{
    [Theory]
    [InlineData("2 + 3 * 4 - 5", 9)]
    [InlineData("10 - 4 - 3", 3)] // left to right
    [InlineData("7 % 3 * 2", 2)]
    [InlineData("1 << 2 + 1", 8)] // + binds tighter than <<
    [InlineData("1 | 2 ^ 3 & 4", 3)] // & before ^ before |
    [InlineData("5 > 3 == 1", 1)] // relational before equality
    [InlineData("1 || 0 && 0", 1)] // && before ||
    [InlineData("-2 * 3", -6)]
    [InlineData("!0 + 1", 2)]
    [InlineData("~0", -1)]
    [InlineData("0 ? 1 : 2 ? 3 : 4", 3)]
    [InlineData("1 ? 2 : 3 + 10", 2)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("0x10 + 010", 26)] // strtoll base 0: hex and octal
    [InlineData("9223372036854775807 + 0", long.MaxValue)]
    public void OperatorsAndPrecedence(string expr, long expected)
    {
        var r = new ScriptRunner();
        r.Run($"{{ $@prec_r = {expr}; end; }}");
        Assert.Equal(expected, r.Global("$@prec_r"));
    }

    [Fact]
    public void StringConcatenationAndComparison()
    {
        var r = new ScriptRunner();
        r.Run("""{ $@cat_s$ = "a" + 1 + "b"; $@cat_lt = "abc" < "abd"; $@cat_eq = "x" == "x"; end; }""");
        Assert.Equal("a1b", r.GlobalStr("$@cat_s$"));
        Assert.Equal(1, r.Global("$@cat_lt"));
        Assert.Equal(1, r.Global("$@cat_eq"));
    }

    /// <summary>
    /// if (a) || (b): the condition does not stop at the first ')'; the whole a || b is tested
    /// (parse_simpleexpr only ends an argument list at ')', and if is not one).
    /// </summary>
    [Fact]
    public void IfConditionContinuesAfterTheParenthesis()
    {
        var r = new ScriptRunner();
        r.Run("{ .@a = 0; .@b = 1; if (.@a) || (.@b) $@ifor = 1; end; }");
        Assert.Equal(1, r.Global("$@ifor"));
    }

    /// <summary>
    /// ARGLIST_UNDEFINED: "cmd (x), y" parenthesises only the first argument, "cmd (x, y)" is the
    /// argument list, and "cmd (x) + y" is one expression.
    /// </summary>
    [Fact]
    public void ParenthesisAfterACommandIsDecidedByWhatFollows()
    {
        var r = new ScriptRunner();
        r.Run("{ set ($@paren_a), 5; set ($@paren_b, 6); set $@paren_c, (1) + 2; end; }");
        Assert.Equal(5, r.Global("$@paren_a"));
        Assert.Equal(6, r.Global("$@paren_b"));
        Assert.Equal(3, r.Global("$@paren_c"));
        Assert.Contains("C_ADD", ScriptTestEnv.Disasm("""{ mes ("a") + "b"; }"""));
    }

    [Fact]
    public void VariablesAreCaseInsensitive()
    {
        var r = new ScriptRunner();
        r.Run("{ .@CaseTestVar = 5; $@CASETESTOUT = .@casetestvar; end; }");
        Assert.Equal(5, r.Global("$@casetestout"));
        // the string table keeps the first spelling
        Assert.Equal("$@CASETESTOUT", ScriptTestEnv.Env.Str.GetString(ScriptTestEnv.Env.Str.Search("$@casetestout")));
    }

    [Fact]
    public void LabelsGotoAndLabelDb()
    {
        var r = new ScriptRunner();
        r.Run("{ goto L_LabelSkip; $@label_a = 1; L_LabelSkip: $@label_b = 2; end; }");
        Assert.Equal(0, r.Global("$@label_a"));
        Assert.Equal(2, r.Global("$@label_b"));

        var code = ScriptTestEnv.Compile("{ end; OnInit: end; OnTimer1000: end; }", ParseOptions.UseLabelDb);
        Assert.Equal(["OnInit", "OnTimer1000"], code.Labels.Select(l => l.NameText));
        Assert.True(code.Labels[0].Pos > 0 && code.Labels[1].Pos > code.Labels[0].Pos);
    }

    [Fact]
    public void DuplicateLabelIsAnError()
    {
        var res = ScriptTestEnv.WithParser(p => p.Parse("{ L_DupLabel: end; L_DupLabel: end; }"));
        Assert.NotNull(res.Error);
        Assert.Contains("dup label", res.Error!.Message);
    }

    /// <summary>Menu/select strings stay raw bytes; a '\' after a byte above 0x7e (Big5 second byte) is not an escape.</summary>
    [Fact]
    public void MenuAndSelectStringsAreByteExact()
    {
        var latin1 = Encoding.Latin1;
        var big5 = latin1.GetString([0xA4, 0xA4, 0xB3, 0x5C, 0xBB, 0xA1]); // 中許說, 許 ends in 0x5C
        var code = ScriptTestEnv.Compile($$"""{ select "{{big5}}:B\"q\":C\x41\n"; end; }""");
        var expected = new byte[] { 0xA4, 0xA4, 0xB3, 0x5C, 0xBB, 0xA1, (byte)':', (byte)'B', (byte)'"', (byte)'q', (byte)'"', (byte)':', (byte)'C', 0x41, 0x0A, 0 };
        Assert.True(code.Code.AsSpan().IndexOf(expected) > 0, "string bytes not found in the bytecode");
    }

    [Fact]
    public void SwitchCaseAndDefault()
    {
        var r = new ScriptRunner();
        r.Run("""
            {
                for (.@i = 0; .@i < 4; .@i++) {
                    switch (.@i) {
                    case 0: $@sw_r$ += "a"; break;
                    case 1: $@sw_r$ += "b"; // falls through
                    case 2: $@sw_r$ += "c"; break;
                    default: $@sw_r$ += "d";
                    }
                }
                end;
            }
            """);
        Assert.Equal("abccd", r.GlobalStr("$@sw_r$"));
    }

    [Fact]
    public void ScopesGoToTheirStores()
    {
        var r = new ScriptRunner();
        r.Host.InstanceId = 7;
        var code = ScriptTestEnv.Compile("""
            {
                .@scope_a = 1; .scope_b = 2; 'scope_c = 3; $scope_d = 4; $@scope_e = 5;
                @scope_f = 6; #scope_g = 7; ##scope_h = 8; scope_i = 9; scope_j$ = "s";
                $@scope_seen = .@scope_a;
                end;
            }
            """);
        r.Vm.RunScript(code, 0, ScriptRunner.Player);
        Assert.Equal(1, r.Global("$@scope_seen"));
        Assert.Equal(2, code.Local.GetNum(RegDb.Uid(ScriptTestEnv.Env.Str.Search(".scope_b"), 0)));
        Assert.Equal(3, r.Num(VarScope.Instance, "'scope_c"));
        Assert.Equal(4, r.Num(VarScope.Global, "$scope_d"));
        Assert.Equal(5, r.Num(VarScope.GlobalTemp, "$@scope_e"));
        Assert.Equal(6, r.Num(VarScope.CharacterTemp, "@scope_f"));
        Assert.Equal(7, r.Num(VarScope.Account, "#scope_g"));
        Assert.Equal(8, r.Num(VarScope.AccountGlobal, "##scope_h"));
        Assert.Equal(9, r.Num(VarScope.Character, "scope_i"));
        Assert.Equal("s", r.Str(VarScope.Character, "scope_j$"));
        // .@ lives in the script state only
        Assert.Equal(0, r.Num(VarScope.Character, ".@scope_a"));
    }

    [Fact]
    public void PlayerVariableWithoutPlayerEndsTheScript()
    {
        var r = new ScriptRunner(attachPlayer: false);
        var (st, res) = r.Run("{ $@noplayer_a = 1; noplayer_x = 2; $@noplayer_b = 3; end; }", attach: false);
        Assert.Equal(RunStatus.Ended, res.Status);
        Assert.Equal(1, r.Global("$@noplayer_a"));
        Assert.Equal(0, r.Global("$@noplayer_b"));
        Assert.NotNull(st.LastError);
    }

    [Fact]
    public void CallsubWithArguments()
    {
        var r = new ScriptRunner();
        r.Run("""
            {
                $@callsub_r = callsub(S_Add, 2, 3);
                $@callsub_n = callsub(S_Count, 1, 2, 3, 4);
                end;
            S_Add:
                .@x = getarg(0) + getarg(1);
                return .@x;
            S_Count:
                return getargcount() * 10 + getarg(9, 1);
            }
            """);
        Assert.Equal(5, r.Global("$@callsub_r"));
        Assert.Equal(41, r.Global("$@callsub_n"));
    }

    [Fact]
    public void FunctionDefinitionsInsideAScript()
    {
        var r = new ScriptRunner();
        r.Run("""
            {
                function Twice;
                $@fn_r = Twice(21);
                end;
                function Twice { return getarg(0) * 2; }
            }
            """);
        Assert.Equal(42, r.Global("$@fn_r"));
    }

    [Fact]
    public void FunctionDeclaredButNotDefinedIsAnError()
    {
        var res = ScriptTestEnv.WithParser(p => p.Parse("{ function NeverDefined; NeverDefined(); end; }"));
        Assert.NotNull(res.Error);
    }

    [Fact]
    public void CallingAnUnknownGlobalFunctionIsAParseError()
    {
        var res = ScriptTestEnv.WithParser(p => p.Parse("{ F_DoesNotExistAnywhere(1); end; }"));
        Assert.NotNull(res.Error);
        Assert.Contains("undeclared function", res.Error!.Message);
    }

    [Fact]
    public void ErrorsReportTheSourceLine()
    {
        var res = ScriptTestEnv.WithParser(p => p.Parse("{\n    end;\n    .@x = ;\n}"));
        Assert.NotNull(res.Error);
        Assert.Equal(3, res.Error!.SourceLine);
    }
}
