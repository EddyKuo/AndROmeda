// debugmes, freeloop, basicskillcheck, insertchar, delchar, explode, implode and sprintf (Scripting/Commands/*.cs),
// checked against rathena src/map/script.cpp (commit 1c33058) behaviour.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class StringUtilCommandTests
{
    [Fact]
    public void InsertcharClampsTheIndex()
    {
        var t = new NpcTestApi();
        t.Click("""
            {
                $@a$ = insertchar("abc", "X", 1);
                $@b$ = insertchar("abc", "XY", 9);
                $@c$ = insertchar("abc", "X", 0);
                $@d$ = insertchar("abc", "X", -1);
                end;
            }
            """);
        Assert.Equal("aXbc", t.GlobalStr("$@a$"));
        Assert.Equal("abcX", t.GlobalStr("$@b$")); // index > len: at the end; only c[0]
        Assert.Equal("Xabc", t.GlobalStr("$@c$"));
        Assert.Equal("abcX", t.GlobalStr("$@d$")); // size_t: -1 is huge, so the end
    }

    [Fact]
    public void DelcharRemovesOneCharacter()
    {
        var t = new NpcTestApi();
        t.Click("""
            {
                $@a$ = delchar("abcd", 1);
                $@b$ = delchar("abcd", 0);
                $@c$ = delchar("abcd", -1);
                $@d$ = delchar("abcd", 9);
                end;
            }
            """);
        Assert.Equal(("acd", "bcd", "abcd", "abcd"), (t.GlobalStr("$@a$"), t.GlobalStr("$@b$"), t.GlobalStr("$@c$"), t.GlobalStr("$@d$")));
    }

    [Fact]
    public void ExplodeThenImplodeRoundTrips()
    {
        var t = new NpcTestApi();
        t.Click("""
            {
                explode $@parts$, "a,bb,,c", ",";
                $@n = getarraysize($@parts$);
                $@second$ = $@parts$[1];
                $@joined$ = implode($@parts$, "-");
                $@plain$ = implode($@parts$);
                $@none$ = implode($@empty$);
                end;
            }
            """);
        Assert.Equal(4, t.Global("$@n"));
        Assert.Equal("bb", t.GlobalStr("$@second$"));
        Assert.Equal("a-bb--c", t.GlobalStr("$@joined$"));
        Assert.Equal("abbc", t.GlobalStr("$@plain$"));
        Assert.Equal("NULL", t.GlobalStr("$@none$")); // array length = 0
    }

    [Fact]
    public void ExplodeIntoANumberArrayFails()
    {
        var t = new NpcTestApi();
        t.Click("""{ $@a = 1; explode $@nums, "1,2", ","; $@a = 2; end; }""");
        Assert.Contains(t.Errors, e => e.Contains("not string array"));
    }

    [Fact]
    public void SprintfFormatsLikeC()
    {
        var t = new NpcTestApi();
        t.Click("""
            {
                $@a$ = sprintf("%d-%s-%05d-%.2s", 42, "x", -7, "abc");
                $@b$ = sprintf("%x|%X|%o|%c", 255, 255, 8, "Q");
                $@c$ = sprintf("%-4d|%4s|100%%", 7, "ab");
                $@d$ = sprintf("no args");
                end;
            }
            """);
        Assert.Equal("42-x--0007-ab", t.GlobalStr("$@a$"));
        Assert.Equal("ff|FF|10|Q", t.GlobalStr("$@b$"));
        Assert.Equal("7   |  ab|100%", t.GlobalStr("$@c$"));
        Assert.Equal("no args", t.GlobalStr("$@d$"));
    }

    [Fact]
    public void FreeloopSetsAndReadsTheFlag()
    {
        var t = new NpcTestApi();
        t.Click("""{ $@before = freeloop(); $@on = freeloop(1); $@after = freeloop(); freeloop(0); $@off = freeloop(); end; }""");
        Assert.Equal((0, 1, 1, 0), (t.Global("$@before"), t.Global("$@on"), t.Global("$@after"), t.Global("$@off")));
    }

    [Fact]
    public void DebugmesGoesToTheLog()
    {
        var t = new NpcTestApi();
        t.Click("""{ debugmes "hello " + 5; end; }""");
        Assert.Contains(t.Errors, e => e.Contains("script debug :") && e.EndsWith(": hello 5"));
    }

    [Fact]
    public void BasicskillcheckReadsTheBattleConfig()
    {
        var t = new NpcTestApi();
        var (world, wf) = FakeGroup.Create<IWorldApi>();
        t.Game.Handlers["get_World"] = _ => world;
        wf.Handlers["BattleFlag"] = a => (string)a[1]! == "basic_skill_check" ? ApiResult<int>.Success(0) : (ApiResult<int>)ResultCode.NotFound;
        t.Click("""{ $@v = basicskillcheck(); end; }""");
        Assert.Equal(0, t.Global("$@v"));
        wf.Handlers["BattleFlag"] = _ => (ApiResult<int>)ResultCode.NotFound;
        t.Click("""{ $@v = basicskillcheck(); end; }""");
        Assert.Equal(1, t.Global("$@v")); // battle.cpp default
    }
}
