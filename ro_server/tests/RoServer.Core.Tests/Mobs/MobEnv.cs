// Shared setup for monster tests: an open 60x60 map on a manual clock with a seeded random
// source, game data from rAthena, players with recording clients, monsters placed by hand.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests.Mobs;

public sealed class MobEnv
{
    private static int _nextAid = 2_300_000;
    private int _nextMobId = 110_000_000;

    /// <param name="battle">Battle settings to change: a fresh copy of the conf is loaded for this env.</param>
    /// <param name="startAi">False leaves MobAi.Start out (the caller adds its own AI timers).</param>
    /// <param name="statuses">True adds the skill and status tables (SkillData_), so StatusChange.Start works.</param>
    public MobEnv(IReadOnlyList<SpawnData>? spawns = null, string[]? rows = null, int seed = 1,
        IReadOnlyDictionary<string, string>? battle = null, bool startAi = true, bool statuses = false)
    {
        var d = TestData.Data();
        var conf = d.Battle;
        if (battle is not null)
        {
            conf = BattleConfig.Load(TestData.Paths);
            foreach (var (k, v) in battle) Assert.True(conf.Set(k, v), k);
        }
        Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = conf, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Spawns = spawns ?? [],
            Skills = statuses ? SkillData_.Skills : new(), StatusChanges = statuses ? SkillData_.StatusChanges : new(),
        };
        Clock = new ManualClock(10_000);
        Map = new MapInstance(TestData.Grid(rows ?? Enumerable.Repeat(new string('.', 60), 60).ToArray()), Clock)
        {
            Data = Data,
            Random = new SeededRandom(seed),
        };
        if (startAi) Run(() => MobAi.Start(Map)); // the hard (100 ms) and lazy (1 s) AI timers
    }

    public GameData Data { get; }
    public ManualClock Clock { get; }
    public MapInstance Map { get; }
    public int NewId() => _nextMobId++;

    public void Run(Action a)
    {
        Map.Actor.Post(a);
        Map.Actor.Pump();
    }

    public T Run<T>(Func<T> f)
    {
        T result = default!;
        Run(() => { result = f(); });
        return result;
    }

    /// <summary>Moves the clock forward timer by timer so every timer fires at its exact due time.</summary>
    public void Advance(long ms)
    {
        var until = Clock.NowMs + ms;
        while (Map.Actor.NextDue is { } due && due <= until)
        {
            if (due > Clock.NowMs) Clock.Advance(due - Clock.NowMs);
            Map.Actor.Pump();
        }
        if (until > Clock.NowMs) Clock.Advance(until - Clock.NowMs);
        Map.Actor.Pump();
    }

    /// <summary>Advances in small steps until the condition holds; false when it never did.</summary>
    public bool AdvanceUntil(Func<bool> condition, long maxMs, long stepMs = 50)
    {
        for (long t = 0; t <= maxMs; t += stepMs)
        {
            if (Run(condition)) return true;
            Advance(stepMs);
        }
        return false;
    }

    public Player AddPlayer(int x, int y, out FakeClient client)
    {
        var aid = Interlocked.Increment(ref _nextAid);
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "P" + aid, Class = 0, BaseLevel = 1, JobLevel = 1,
            LastMap = "test", LastX = (short)x, LastY = (short)y, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1,
            SaveMap = "test", SaveX = (short)x, SaveY = (short)y,
        };
        var p = new Player(client, aid, 0, row);
        p.Status = Data.Status.Calc(p);
        row.MaxHp = row.Hp = p.Status.MaxHp;
        row.MaxSp = row.Sp = p.Status.MaxSp;
        Run(() => Map.Add(p));
        return p;
    }

    /// <summary>A one-time monster (no spawn line) placed by mob_spawn at (x, y).</summary>
    public Mob AddMob(string aegis, int x, int y)
    {
        var data = Data.Mobs.Get(aegis) ?? throw new ArgumentException(aegis);
        var md = new Mob(NewId(), data, null, data.Name, -1, x, y);
        Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
        return md;
    }

    public static SpawnData Line(int mobId, int x, int y, int xs, int ys, int amount, int delay1 = 5000, int delay2 = 0, bool boss = false) =>
        new("test", x, y, xs, ys, "--en--", mobId, amount, delay1, delay2, "", -1, 0, -1, boss, "test.txt", 1);
}
