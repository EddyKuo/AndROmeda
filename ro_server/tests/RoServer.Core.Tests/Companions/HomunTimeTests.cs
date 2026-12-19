// SC_HOMUN_TIME (Core/Units/HomunTime.cs): the master's 30 minute "homunculus summoned" status. Expected behaviour from
// rathena homunculus.cpp:1161-1163, 1223-1225, 1326-1328, 245-247, 285-287 and status.cpp:13999-14002 (commit 1c33058);
// the duration is AM_CALLHOMUN's Duration1 in db/re/skill_db.yml (1800000).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Companions;

public sealed class HomunTimeTests
{
    private const int Lif = 6001;
    private static readonly Lazy<HomunculusDb> Homs = new(() => HomunculusDb.Load(TestData.Paths, TestData.Items));

    private sealed class Env
    {
        private int _nextId = 140_000_000;

        public Env()
        {
            var d = TestData.Data();
            Data = new GameData
            {
                Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
                AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
                Homunculi = Homs.Value, Skills = SkillData_.Skills, StatusChanges = SkillData_.StatusChanges,
            };
            Clock = new ManualClock(10_000);
            Map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()), Clock) { Data = Data, Random = new SeededRandom(3) };
        }

        public GameData Data { get; }
        public ManualClock Clock { get; }
        public MapInstance Map { get; }
        public int NewId() => _nextId++;

        public T Run<T>(Func<T> f)
        {
            T result = default!;
            Map.Actor.Post(() => { result = f(); });
            Map.Actor.Pump();
            return result;
        }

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

        public Player AddPlayer(out FakeClient client)
        {
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = 160_001, AccountId = 2_160_001, Name = "Alche", Class = 18, BaseLevel = 50, JobLevel = 1, LastMap = "test",
                LastX = 20, LastY = 20, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1, SaveMap = "test", SaveX = 20, SaveY = 20,
            };
            var p = new Player(client, row.AccountId, 0, row);
            p.Status = Data.Status.Calc(p);
            row.MaxHp = row.Hp = p.Status.MaxHp;
            row.MaxSp = row.Sp = p.Status.MaxSp;
            Map.Actor.Post(() => Map.Add(p));
            Map.Actor.Pump();
            return p;
        }
    }

    [Fact]
    public void ACreatedHomunculusStartsTheThirtyMinuteIconAndRestsWhenItRunsOut()
    {
        var env = new Env();
        var type = HomunTime.Type(env.Data);
        Assert.True(type >= 0);
        var p = env.AddPlayer(out var client);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        Assert.True(p.Sc.Has(type));
        var icon = env.Data.StatusChanges.Get(type)!.Icon;
        Assert.Contains(client.Of<ZcMsgStateChange3>(), s => s.Index == icon && s.State == 1 && s.Total == 1_800_000);

        env.Advance(1_800_000 - 1_000);
        Assert.True(hd.IsActive);
        env.Advance(2_000);
        Assert.False(p.Sc.Has(type));
        Assert.Equal(HomState.Rest, hd.Vaporize); // hom_vaporize(sd, HOM_ST_REST)
        Assert.Null(hd.Map);

        // calling it back starts the timer again; resting it by hand ends it
        Assert.True(env.Run(() => HomunculusPort.Call(env.Map, p, env.Data, env.NewId, env.Map.Random)));
        Assert.True(p.Sc.Has(type));
        Assert.True(env.Run(() => HomunculusPort.Vaporize(env.Map, p, HomState.Rest, env.Data)));
        Assert.False(p.Sc.Has(type));
    }

    [Fact]
    public void ADeadHomunculusEndsTheTimer()
    {
        var env = new Env();
        var type = HomunTime.Type(env.Data);
        var p = env.AddPlayer(out _);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        Assert.True(p.Sc.Has(type));
        env.Run(() => { HomunculusPort.Dead(env.Map, hd); return 0; });
        Assert.False(p.Sc.Has(type));
    }

    [Fact]
    public void StartingTheTimerAgainKeepsTheHomunculusOut()
    {
        // status_change_start on an active status overwrites it (status.cpp:13198-13215) and never runs
        // status_change_end's SC_HOMUN_TIME case; the 2026-12-15 comparison saw ro_server vaporize a homunculus made
        // by @makehomun while an older timer was still on the master
        var env = new Env();
        var type = HomunTime.Type(env.Data);
        var p = env.AddPlayer(out _);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        env.Advance(60_000);
        env.Run(() => { HomunTime.Start(env.Map, p, env.Data); return 0; });
        Assert.True(p.Sc.Has(type));
        Assert.True(hd.IsActive);
        Assert.NotNull(hd.Map);
    }

    // pc_jobchange (pc.cpp:11043-11044): a job without AM_CALLHOMUN sends the active homunculus to rest. Found in the
    // 2026-12-15 Light of Regene comparison (438-ro-server-acceptance.md batch 17): rAthena vanished the Eira on @jobchange, ro_server kept it.
    [Fact]
    public void AJobChangeWithoutCallHomunculusSendsItToRest()
    {
        var env = new Env();
        var p = env.AddPlayer(out _);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        Assert.True(hd.IsActive);
        env.Run(() => Skills.SkillTree.JobChange(env.Map, p, env.Data, 0 /* Novice */, -1));
        Assert.Equal(0, p.Character.Class);
        Assert.Equal(HomState.Rest, hd.Vaporize);
        Assert.Null(hd.Map);
    }
}
