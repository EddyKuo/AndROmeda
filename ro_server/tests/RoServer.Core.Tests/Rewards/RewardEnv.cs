// Shared setup for the reward tests: a 60x60 open map on a manual clock, players
// with recording clients, and a scripted random source.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests.Rewards;

/// <summary>Returns the queued values in order (rnd() % n), then 0.</summary>
public sealed class ScriptedRandom(params int[] values) : IBattleRandom
{
    private readonly Queue<int> _values = new(values);
    public int Calls { get; private set; }
    public int Next(int n)
    {
        Calls++;
        var v = _values.Count > 0 ? _values.Dequeue() : 0;
        Assert.InRange(v, 0, n - 1);
        return v;
    }
}

public sealed class RewardEnv
{
    private static int _nextAid = 2_100_000;

    /// <summary>map: the map's name (db/map_drops.yml goes by it).</summary>
    public RewardEnv(BattleConfig? battle = null, string map = "test")
    {
        Data = TestData.Data(battle);
        Clock = new ManualClock(10_000);
        Map = new MapInstance(new MapCells(map, 60, 60, new byte[60 * 60]), Clock);
    }

    public GameData Data { get; }
    public ManualClock Clock { get; }
    public MapInstance Map { get; }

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

    public void Advance(long ms)
    {
        Clock.Advance(ms);
        Map.Actor.Pump();
    }

    /// <summary>Lets a walk finish one timer at a time (each step schedules the next from the clock).</summary>
    public void WalkTo(Units.Player p, int x, int y)
    {
        Run(() => Assert.True(Map.WalkTo(p, x, y)));
        for (var i = 0; i < 400 && (p.X != x || p.Y != y); i++) Advance(50);
        Assert.Equal((x, y), (p.X, p.Y));
    }

    /// <summary>A player standing on the map (class 0 = Novice), HP and SP full.</summary>
    public Player AddPlayer(int x, int y, out FakeClient client, short job = 0, short baseLevel = 1, short jobLevel = 1, bool clear = true)
    {
        var aid = Interlocked.Increment(ref _nextAid);
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "P" + aid, Class = job, BaseLevel = baseLevel, JobLevel = jobLevel,
            LastMap = "test", LastX = (short)x, LastY = (short)y, StatusPoint = 48,
        };
        var p = new Player(client, aid, 0, row);
        p.Status = Data.Status.Calc(p);
        row.MaxHp = row.Hp = p.Status.MaxHp;
        row.MaxSp = row.Sp = p.Status.MaxSp;
        Run(() => Map.Add(p));
        if (clear) client.Clear();
        return p;
    }
}
