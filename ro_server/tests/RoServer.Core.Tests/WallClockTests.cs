// GameWorld.WallClock (Core/Time.cs WallClock): the game rules that read time(nullptr) and localtime take it from the
// world, so a test can set the date (05-rathena-diff §7.3, cov49). Expected values follow rathena (commit 1c33058).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

/// <summary>A wall clock fixed at one instant in one time zone.</summary>
public sealed class FixedWallClock(DateTimeOffset now, TimeZoneInfo? zone = null) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    public override TimeZoneInfo LocalTimeZone { get; } = zone ?? TimeZoneInfo.Utc;
}

public sealed class WallClockTests
{
    private static int _nextAid = 2_760_000;

    // 2026-03-04 22:30:00 at UTC+8 (a Wednesday, day of year 63 counted from 0)
    private static readonly TimeZoneInfo Taipei = TimeZoneInfo.CreateCustomTimeZone("test+8", TimeSpan.FromHours(8), "test+8", "test+8");
    private static readonly DateTimeOffset At = new(2026, 3, 4, 22, 30, 0, TimeSpan.FromHours(8));

    private static (GameWorld World, MapInstance Map, Player P) New(QuestDb? quests = null)
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 20), 20).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Quests = quests ?? new QuestDb(),
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false, WallClock = new FixedWallClock(At, Taipei) };
        var map = world.Map("test")!;
        map.Actor.Pump();
        var aid = Interlocked.Increment(ref _nextAid);
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "W" + aid, Class = 0, BaseLevel = 10, JobLevel = 10,
            LastMap = "test", LastX = 5, LastY = 5, InventorySlots = 100, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1,
        };
        var p = new Player(new FakeClient(), aid, 0, row);
        p.Status = world.Data.Status.Calc(p);
        Assert.True(world.TryAddOnline(p));
        map.Actor.Post(() => map.Add(p));
        map.Actor.Pump();
        return (world, map, p);
    }

    [Fact]
    public void ATimedQuestEndsAfterItsSecondsOnTheWorldClock()
    {
        var quests = new QuestDb();
        quests.Add(new QuestData { Id = 7001, Title = "timed", Time = 3600 });
        var (_, _, p) = New(quests);
        Assert.Equal(0, QuestPort.Add(p, p.Map!.Data!, 7001));
        // quest.cpp:559-560: time(nullptr) + qi->time
        Assert.Equal((uint)(At.ToUnixTimeSeconds() + 3600), QuestLog.Of(p).Entries.Single(e => e.QuestId == 7001).Time);
    }

    [Theory]
    [InlineData(23 * 3600, -1, 30 * 60)] // 23:00 today: half an hour later
    [InlineData(6 * 3600, -1, 7 * 3600 + 30 * 60)] // 06:00 has passed: tomorrow (day_shift 1)
    [InlineData(6 * 3600, 5, 7 * 3600 + 30 * 60 + 86400)] // Friday 06:00 from Wednesday 22:30
    [InlineData(23 * 3600, 3, 30 * 60)] // Wednesday 23:00: today
    [InlineData(6 * 3600, 3, 7 * 3600 + 30 * 60 + 6 * 86400)] // Wednesday 06:00 has passed: next week
    public void ATimeOfDayQuestUsesTheWorldsLocalTime(long timeOfDay, int week, long after)
    {
        var quests = new QuestDb();
        quests.Add(new QuestData { Id = 7002, Title = "at", Time = timeOfDay, TimeAt = true, TimeWeek = week });
        var (_, _, p) = New(quests);
        Assert.Equal(0, QuestPort.Add(p, p.Map!.Data!, 7002));
        // quest.cpp:561-578: localtime of time(nullptr), day_shift by tm_wday
        Assert.Equal((uint)(At.ToUnixTimeSeconds() + after), QuestLog.Of(p).Entries.Single(e => e.QuestId == 7002).Time);
    }

    [Fact]
    public void TheDailyMailCountStartsOnTheWorldsDayOfYear()
    {
        var (world, _, p) = New();
        Mail.RefreshRemaining(p);
        // mail.cpp:526-534 with date_get_dayofyear (tm_yday): 2026-03-04 local is day 62 counted from 0
        Assert.Equal(62, p.Sc.Get(Mail.ScDailySendMailCnt)!.Val1);
        // 2026-03-04 20:00 UTC is already 03-05 04:00 at UTC+8: another day, the count starts again
        ((FixedWallClock)world.WallClock).Now = new DateTimeOffset(2026, 3, 4, 20, 0, 0, TimeSpan.Zero);
        Mail.RefreshRemaining(p);
        Assert.Equal(63, p.Sc.Get(Mail.ScDailySendMailCnt)!.Val1);
    }

    [Fact]
    public void IdleTimeIsCountedOnTheWorldClock()
    {
        var (world, _, p) = New();
        Assert.Equal(At.ToUnixTimeSeconds(), PlayerIdle.Now(p));
        ((FixedWallClock)world.WallClock).Now = At.AddSeconds(90);
        Assert.Equal(At.ToUnixTimeSeconds() + 90, PlayerIdle.Now(p));
        Assert.Equal(At.ToUnixTimeSeconds() + 90, WallClock.Of(p).UnixSeconds());
    }

    [Fact]
    public void OutsideAWorldTheSystemClockIsUsed()
    {
        Assert.Same(TimeProvider.System, WallClock.Of((MapInstance?)null));
        Assert.Equal(new DateTime(2026, 3, 4, 22, 30, 0), new FixedWallClock(At, Taipei).LocalNow());
    }
}
