// gettime and gettimetick read the script host's clocks (ScriptHost.cs IScriptClock): NpcRuntime.WallClock (the world's,
// set by NpcSetup) and the scheduler's game clock, so a test can set them (05-rathena-diff §7.3, cov49).
// rathena src/map/script.cpp:10862-10917 and src/map/date.cpp (commit 1c33058).
namespace RoServer.Scripting.Tests;

public sealed class ScriptClockTests
{
    private sealed class FixedWallClock(DateTimeOffset now, TimeZoneInfo zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
        public override TimeZoneInfo LocalTimeZone => zone;
    }

    // 2026-03-04 22:30:15 at UTC+8, a Wednesday
    private static readonly DateTimeOffset At = new(2026, 3, 4, 22, 30, 15, TimeSpan.FromHours(8));
    private static readonly TimeZoneInfo Plus8 = TimeZoneInfo.CreateCustomTimeZone("test+8", TimeSpan.FromHours(8), "test+8", "test+8");

    [Fact]
    public void GettimeAndGettimetickReadTheRuntimesClocks()
    {
        var t = new NpcTestApi();
        t.Runtime.WallClock = new FixedWallClock(At, Plus8);
        t.Scheduler.Advance(5_000);
        t.Click("""
            {
                $@unix = gettimetick(2);
                $@day = gettimetick(1);
                $@tick = gettimetick(0);
                $@year = gettime(DT_YEAR);
                $@wday = gettime(DT_DAYOFWEEK);
                $@hour = gettime(DT_HOUR);
                $@str$ = gettimestr("%Y-%m-%d %H:%M:%S", 20);
                end;
            }
            """);
        Assert.Equal(At.ToUnixTimeSeconds(), t.Global("$@unix")); // time(nullptr)
        Assert.Equal(22 * 3600 + 30 * 60 + 15, t.Global("$@day")); // localtime: seconds since midnight
        Assert.Equal(t.Scheduler.NowMs, t.Global("$@tick")); // gettick()
        Assert.Equal((2026, 3, 22), (t.Global("$@year"), t.Global("$@wday"), t.Global("$@hour")));
        Assert.Equal("2026-03-04 22:30:15", t.GlobalStr("$@str$"));
    }

    [Fact]
    public void ATestCanStillPinTheLocalTime()
    {
        var t = new NpcTestApi();
        t.Runtime.WallClock = new FixedWallClock(At, Plus8);
        t.Runtime.LocalNow = () => new DateTime(2030, 1, 2, 3, 4, 5); // the MCP clock tool and the clock-event tests do this
        t.Click("""{ $@year = gettime(DT_YEAR); $@unix = gettimetick(2); end; }""");
        Assert.Equal((2030, At.ToUnixTimeSeconds()), (t.Global("$@year"), t.Global("$@unix")));
    }

    [Fact]
    public void AHostWithoutAServerUsesTheSystemClocks()
    {
        Assert.Same(TimeProvider.System, SystemScriptClock.Instance.WallClock);
        var r = new ScriptRunner();
        var before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var (st, _) = r.Run("""{ $@unix = gettimetick(2); end; }""");
        Assert.InRange(r.Num(VarScope.GlobalTemp, "$@unix"), before, before + 5);
        Assert.NotNull(st);
    }
}

public sealed class GettimestrTests
{
    private sealed class Utc8 : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 3, 4, 14, 30, 15, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("test+8", TimeSpan.FromHours(8), "test+8", "test+8");
    }

    private static NpcTestApi Run(string body)
    {
        var t = new NpcTestApi();
        t.Runtime.WallClock = new Utc8();
        t.Click(body);
        return t;
    }

    [Fact]
    public void StrftimeConversionsInTheCLocale()
    {
        // 2026-03-04 22:30:15 local (Wednesday, day 63); strftime in the C locale (C99 7.23.3.5)
        var t = Run("""
            {
                $@a$ = gettimestr("%Y|%y|%m|%d|%e|%H|%I|%M|%S|%j|%w", 64);
                $@b$ = gettimestr("%a|%A|%b|%h|%B|%p|%F|%T|%D|%%|%Q|%", 80);
                $@c$ = gettimestr("%I %p %e", 32, 1767225600 + 3600);  // 2026-01-01 01:00 UTC = 09:00 local
                end;
            }
            """);
        Assert.Equal("2026|26|03|04| 4|22|10|30|15|063|3", t.GlobalStr("$@a$"));
        Assert.Equal("Wed|Wednesday|Mar|Mar|March|PM|2026-03-04|22:30:15|03/04/26|%|%Q|%", t.GlobalStr("$@b$")); // unknown ones copied
        Assert.Equal("09 AM  1", t.GlobalStr("$@c$"));
    }

    [Fact]
    public void TooShortABufferWritesNothing()
    {
        // script.cpp:10941-10947 strftime(tmpstr, maxlen, ...): 0 (nothing) when the text and its zero do not fit
        var t = Run("""{ $@a$ = gettimestr("%Y", 5); $@b$ = gettimestr("%Y", 4); $@c$ = gettimestr("%Y", 0); end; }""");
        Assert.Equal(("2026", "", ""), (t.GlobalStr("$@a$"), t.GlobalStr("$@b$"), t.GlobalStr("$@c$")));
    }

    [Fact]
    public void ANegativeTickIsRefused()
    {
        var t = Run("""{ $@a$ = "x"; $@a$ = gettimestr("%Y", 10, -1); end; }""");
        Assert.Contains(t.Errors, e => e.Contains("a positive value must be supplied to be valid")); // script.cpp:10932-10935
    }
}
