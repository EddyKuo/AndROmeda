// sprintf and sscanf (Scripting/Commands/Sprintf.cs, Sscanf.cs) against what rathena gets from the C library.
// rathena src/map/script.cpp:17415-17549 (BUILDIN_FUNC(sprintf)) hands each "%conversion + text" piece to printf with one
// argument; script.cpp:17555-17660 (BUILDIN_FUNC(sscanf)) calls sscanf once per target and wants exactly 1 assigned
// (commit 1c33058). The expected texts are glibc printf / sscanf results (C99 7.19.6.1, 7.19.6.2).
using System.Text;
using RoServer.Scripting.Commands;

namespace RoServer.Scripting.Tests;

public sealed class FormatCommandTests
{
    private static string Sprintf(string args)
    {
        var t = new NpcTestApi();
        t.Click("{ $@r$ = sprintf(" + args + "); end; }");
        Assert.Empty(t.Errors);
        return t.GlobalStr("$@r$");
    }

    [Theory]
    [InlineData("\"%+d|% d|%+5d|%-+5d|\", 5, 5, 5, -5", "+5| 5|   +5|-5   |")]
    [InlineData("\"%05d|%-05d|%5.3d|%.0d|%.0d\", -42, 42, 7, 0, 3", "-0042|42   |  007||3")] // %.0d of 0 prints no digits
    [InlineData("\"%#o|%#x|%#X|%#x|%#o\", 8, 255, 255, 0, 0", "010|0xff|0XFF|0|0")]
    [InlineData("\"%5x|%-6X|%08o|%.4x\", 255, 255, 8, 10", "   ff|FF    |00000010|000a")]
    [InlineData("\"%u|%i|%c|%c\", 7, -9, 65, \"Bee\"", "7|-9|A|B")]
    [InlineData("\"%f|%.2f|%#.0f|%.0f|%10.1f|%-8.1f|%08.2f|%+.1f\", 3, -3, 5, 5, 12, 12, -1, 2",
        "3.000000|-3.00|5.|5|      12.0|12.0    |-0001.00|+2.0")]
    [InlineData("\"%e|%.2E|%e|%.0e\", 1500, -123456, 0, 5", "1.500000e+03|-1.23E+05|0.000000e+00|5e+00")]
    [InlineData("\"%g|%G|%g|%.3g|%#g|%.0g|%g\", 100, 1234567, 0, 1234, 7, 5, -100000", "100|1.23457E+06|0|1.23e+03|7.00000|5|-100000")]
    [InlineData("\"% f|%+e|%F\", 1, 1, 2", " 1.000000|+1.000000e+00|2.000000")]
    [InlineData("\"%a|%a|%a|%A|%a\", 255, 1, -3, 255, 0", "0x1.fep+7|0x1p+0|-0x1.8p+1|0X1.FEP+7|0x0p+0")]
    public void NumberConversionsPrintLikeCPrintf(string args, string expected) => Assert.Equal(expected, Sprintf(args));

    [Theory]
    // the length modifiers cut the value like printf's va_arg of that type
    [InlineData("\"%hhd|%hd|%hhu|%hu|%u\", 300, 70000, -1, -1, -1", "44|4464|255|65535|4294967295")]
    [InlineData("\"%lu|%lld|%lx|%jd|%zd|%td|%qd|%Ld\", -1, -5, -1, 6, 7, 8, 9, 10",
        "18446744073709551615|-5|ffffffffffffffff|6|7|8|9|10")]
    public void LengthModifiersCutTheValue(string args, string expected) => Assert.Equal(expected, Sprintf(args));

    [Theory]
    [InlineData("\"%.2s|%-5s|%5s|%s\", \"abcdef\", \"ab\", \"ab\", 42", "ab|ab   |   ab|42")] // a number to %s: its decimal text
    [InlineData("\"%d|%d|%d\", \"  -12abc\", \"+7\", \"x\"", "-12|7|0")] // a string to %d: atoi of it
    [InlineData("\"%%%d%%\", 5", "%5%")]
    [InlineData("\"[%*d]\", 3", "[3]")] // '*' would read another argument (undefined in C): taken as width 0
    [InlineData("\"[%.*d]\", 3", "[3]")]
    [InlineData("\"%y|%d\", 1, 2", "%y|2")] // an unknown conversion is printed as written, with its argument used
    [InlineData("\"%5\", 1", "%5")] // no conversion letter: printed as written
    public void StringsAndOddPiecesFollowTheAdapterRules(string args, string expected) => Assert.Equal(expected, Sprintf(args));

    [Fact]
    public void VariablesAreReadByTheirType()
    {
        var t = new NpcTestApi();
        t.Click("""{ .@s$ = "hi"; .@n = 12; setarray .@a$[0], "x", "y"; $@r$ = sprintf("%s-%d-%s", .@s$, .@n, .@a$[1]); end; }""");
        Assert.Equal("hi-12-y", t.GlobalStr("$@r$"));
    }

    [Fact]
    public void NoArgumentsOrAnEmptyFormatNeedNoParsing()
    {
        var t = new NpcTestApi();
        t.Click("""{ $@a$ = sprintf(""); $@b$ = sprintf("100%%"); end; }""");
        // script.cpp:17432-17443: an empty format pushes "", no arguments pushes the format itself (%% stays)
        Assert.Equal(("", "100%%"), (t.GlobalStr("$@a$"), t.GlobalStr("$@b$")));
    }

    [Fact]
    public void PercentNIsSkippedAndUnusedArgumentsAreReported()
    {
        var t = new NpcTestApi();
        t.Click("""{ $@a$ = sprintf("%n<%d>", 4); $@b$ = sprintf("%d", 1, 2); end; }""");
        Assert.Equal(("<4>", "1"), (t.GlobalStr("$@a$"), t.GlobalStr("$@b$")));
        Assert.Contains(t.Errors, e => e.Contains("Format %n not supported! Skipping...")); // script.cpp:17469
        Assert.Contains(t.Errors, e => e.Contains("Unused arguments passed.")); // script.cpp:17536
    }

    [Fact]
    public void TooFewArgumentsFailTheCommand()
    {
        var t = new NpcTestApi();
        t.Click("""{ $@a$ = "old"; $@a$ = sprintf("%d %d", 1); end; }""");
        Assert.Contains(t.Errors, e => e.Contains("Not enough arguments passed!")); // script.cpp:17476-17480: "" and SCRIPT_CMD_FAILURE
        Assert.Equal("", t.GlobalStr("$@a$"));
    }

    [Fact]
    public void FloatingAlternateFormKeepsTheDecimalPoint()
    {
        // C99 7.19.6.1 '#': e, E, f, F, g, G always have a decimal-point character, even if no digits follow it;
        // glibc printf("%#.0e|%#.0E|%#.0g|%#.1g", 5.0, 5.0, 5.0, 1234567.0) is "5.e+00|5.E+00|5.|1.e+06"
        Assert.Equal("5.e+00|5.E+00|5.|1.e+06", Sprintf("\"%#.0e|%#.0E|%#.0g|%#.1g\", 5, 5, 5, 1234567"));
    }

    // ------------------------------------------------------------------ sscanf

    private static (bool Ok, long Num, string? Text) Scan(string format, string input)
    {
        var ok = CScanf.ScanOne(Encoding.Latin1.GetBytes(format), Encoding.Latin1.GetBytes(input), out var num, out var text);
        return (ok, num, text is null ? null : Encoding.Latin1.GetString(text));
    }

    [Theory]
    [InlineData("%d", "  42", 42)]
    [InlineData("%i", "0x1f", 31)]
    [InlineData("%i", "017", 15)]
    [InlineData("%i", "-9", -9)]
    [InlineData("%x", "ff", 255)]
    [InlineData("%X", "0XFF", 255)]
    [InlineData("%x", "0x", 0)] // strtol: "0" then the x is left
    [InlineData("%o", "17", 15)]
    [InlineData("%u", "+5", 5)]
    [InlineData("%3d", "12345", 123)]
    [InlineData("%hd", "7", 7)]
    [InlineData("%lld", "-8", -8)]
    [InlineData("%*d %d", "1 2", 2)]
    [InlineData("a%d", "a5", 5)]
    [InlineData("%%%d", "% 7", 7)] // %% skips white space before the '%' it matches
    [InlineData("%*s %*c%d", "ab x9", 9)]
    public void IntegerConversionsReadLikeStrtol(string format, string input, long expected) =>
        Assert.Equal((true, expected, (string?)null), Scan(format, input));

    [Theory]
    [InlineData("%s", "  hello world", "hello")]
    [InlineData("%3s", "abcdef", "abc")]
    [InlineData("%c", " x", " ")] // %c does not skip white space
    [InlineData("%2c", "ab", "ab")]
    [InlineData("%[a-c]", "abcd", "abc")]
    [InlineData("%[^,]", "ab,c", "ab")]
    [InlineData("%[]a]", "]]a!", "]]a")] // a ']' first in the set is a member
    [InlineData("%[a-]", "a-b", "a-")] // a '-' last in the set is a member
    [InlineData("%2[a-z]", "abc", "ab")]
    [InlineData("%*d,%s", "1,two", "two")]
    public void TextConversionsReadLikeSscanf(string format, string input, string expected) =>
        Assert.Equal((true, 0L, expected), Scan(format, input));

    [Theory]
    [InlineData("%d", "abc")] // matching failure
    [InlineData("%d", "-")]
    [InlineData("%d", "")] // input failure
    [InlineData("%3c", "ab")]
    [InlineData("%[a]", "b")]
    [InlineData("a%d", "b5")] // the literal does not match
    [InlineData("%", "5")] // no conversion
    [InlineData("%y", "5")] // unknown conversion
    [InlineData("%*s%n", "abc")] // %n is not an assignment: nothing assigned, sscanf returns 0
    [InlineData("%d %d", "1 2")] // two assigned: rathena wants exactly 1
    public void ScansThatDoNotAssignExactlyOneFail(string format, string input) => Assert.False(Scan(format, input).Ok);

    [Fact]
    public void SscanfSetsEachVariableInTurn()
    {
        var t = new NpcTestApi();
        t.Click("""
            {
                $@n = sscanf("12,abc 0x10 %", "%d,%s %i %%", .@a, .@b$, .@c);
                $@a = .@a; $@b$ = .@b$; $@c = .@c;
                $@skip = sscanf("5 6", "%*d %d", .@d);
                $@d = .@d;
                end;
            }
            """);
        Assert.Equal((3, 12, "abc", 16), (t.Global("$@n"), t.Global("$@a"), t.GlobalStr("$@b$"), t.Global("$@c")));
        Assert.Equal((1, 6), (t.Global("$@skip"), t.Global("$@d")));
        Assert.Empty(t.Errors);
    }

    [Fact]
    public void SscanfErrorsPushMinusOne()
    {
        var t = new NpcTestApi();
        t.Click("""
            {
                $@empty = sscanf("", "%d", .@a);        // C: input failure before the first conversion
                $@few = sscanf("1 2", "%d %d", .@a);    // not enough arguments
                $@type = sscanf("abc", "%d", .@s$);     // a string variable for %d
                $@lit = sscanf("1", "%d", 5);           // not a variable
                $@none = sscanf("", "");                // an empty format with an empty string: 0
                end;
            }
            """);
        Assert.Equal((-1, -1, -1, -1, 0), (t.Global("$@empty"), t.Global("$@few"), t.Global("$@type"), t.Global("$@lit"), t.Global("$@none")));
        Assert.Contains(t.Errors, e => e.Contains("buildin_sscanf: Not enough arguments passed!")); // script.cpp:17592
        Assert.Contains(t.Errors, e => e.Contains("sscanf failed to scan value for string variable")); // script.cpp:17641
        Assert.Contains(t.Errors, e => e.Contains("Target argument is not a variable!")); // script.cpp:17605
    }
}
