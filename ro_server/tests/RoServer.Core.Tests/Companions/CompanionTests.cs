// Homunculus and mercenary rules (Core/Units/HomunculusPort.cs, MercenaryPort.cs, CompanionAi.cs) on a manual
// clock. Expected numbers come from rathena db/re/homunculus_db.yml (Lif), exp_homun.yml, mercenary_db.yml and the
// formulas of homunculus.cpp / mercenary.cpp (commit 1c33058).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Tests.Mobs;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Companions;

public sealed class CompanionTests
{
    private const int Lif = 6001;
    private const int ArcherMerc01 = 6017;

    private static readonly Lazy<HomunculusDb> Homs = new(() => HomunculusDb.Load(TestData.Paths, TestData.Items));
    private static readonly Lazy<MercenaryDb> Mercs = new(() => MercenaryDb.Load(TestData.Paths));

    /// <summary>Always the top (or bottom) of the range, so growth is known.</summary>
    private sealed class EdgeRandom(bool max) : IRandom
    {
        public int Next(int maxExclusive) => max ? maxExclusive - 1 : 0;
        public int Between(int min, int maxValue) => max ? maxValue : min;
    }

    private sealed class Env
    {
        private static int _nextAid = 2_600_000;
        private int _nextId = 130_000_000;

        public Env()
        {
            var d = TestData.Data();
            Data = new GameData
            {
                Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
                AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
                Homunculi = Homs.Value, Mercenaries = Mercs.Value, CompanionServerAi = true, // the follow / assist tests use it
            };
            Clock = new ManualClock(10_000);
            Map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 60), 60).ToArray()), Clock)
            {
                Data = Data,
                Random = new SeededRandom(7),
            };
            Run(() => MobAi.Start(Map));
        }

        public GameData Data { get; }
        public ManualClock Clock { get; }
        public MapInstance Map { get; }
        public int NewId() => _nextId++;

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
            var until = Clock.NowMs + ms;
            while (Map.Actor.NextDue is { } due && due <= until)
            {
                if (due > Clock.NowMs) Clock.Advance(due - Clock.NowMs);
                Map.Actor.Pump();
            }
            if (until > Clock.NowMs) Clock.Advance(until - Clock.NowMs);
            Map.Actor.Pump();
        }

        public bool AdvanceUntil(Func<bool> condition, long maxMs, long stepMs = 100)
        {
            for (long t = 0; t <= maxMs; t += stepMs)
            {
                if (Run(condition)) return true;
                Advance(stepMs);
            }
            return false;
        }

        public Player AddPlayer(int x, int y, out FakeClient client, int baseLevel = 1)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "C" + aid, Class = 0, BaseLevel = (short)baseLevel, JobLevel = 1,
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

        public Mob AddMob(string aegis, int x, int y)
        {
            var data = Data.Mobs.Get(aegis) ?? throw new ArgumentException(aegis);
            var md = new Mob(NewId(), data, null, data.Name, -1, x, y);
            Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
            return md;
        }
    }

    [Fact]
    public void Database_loads_lif_and_the_exp_table()
    {
        var lif = Homs.Value.Search(Lif);
        Assert.NotNull(lif);
        Assert.Equal(150, lif!.Base.Hp);
        Assert.Equal(17, lif.Base.Str);
        Assert.Equal(60, lif.GrowthMin.Hp);
        Assert.Equal(100, lif.GrowthMax.Hp);
        Assert.Equal(6009, lif.EvoClass); // Lif_H
        Assert.Equal(60000, lif.HungryDelay);
        Assert.Same(lif, Homs.Value.Search(6009)); // homun_search finds the evolved class too
        Assert.Equal(101, Homs.Value.NextExp(1));
        Assert.Equal(177, Homs.Value.NextExp(2));
        Assert.NotNull(Mercs.Value.Get(ArcherMerc01));
    }

    [Fact]
    public void Create_gives_level_1_with_the_base_stats_and_full_hp()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        Assert.Same(hd, p.Homun);
        Assert.Equal(1, hd.HomLevel);
        Assert.Equal(32, hd.Hunger);
        Assert.Equal(2100, hd.Intimacy);
        Assert.Equal(170, hd.Str10);
        Assert.Equal(350, hd.Int10);
        Assert.Equal(150, hd.MaxHp);
        Assert.Equal(150, hd.Hp); // status_percent_heal(100, 100)
        Assert.Equal(40, hd.Sp);
        Assert.Equal(101, hd.ExpNext);
        Assert.Same(env.Map, hd.Map); // spawned next to its master
        // status_calc_homunculus_ (Renewal), level 1, statweight 0: hit = lv + dex + 150, flee = lv + agi
        Assert.Equal(1 + 24 + 150, hd.Status.Hit);
        Assert.Equal(1 + 20, hd.Status.Flee);
        Assert.Equal(2 * 1 + 17, hd.Status.Batk);
        Assert.Equal((17 + 24) / 5, hd.Status.Rhw.Atk);
        Assert.Equal((12 + 17 + 24) / 3, hd.Status.Rhw.Atk2);
        // hom_recv_data -> clif_send_homdata(SP_ACK), clif_hominfo twice, the skill list
        Assert.Contains(client.Of<ZcChangestateMer>(), s => s.State == HomunculusPort.StateAck && s.Gid == (uint)hd.Id);
        Assert.Equal(2, client.Of<ZcPropertyHomun>().Count());
        Assert.NotEmpty(client.Of<ZcHoskillinfoList>()); // status_calc_homunculus (hom_calc_skilltree) and the spawn both send it
        Assert.Null(env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))); // one per player
    }

    [Fact]
    public void Level_up_adds_growth_without_the_stat_decimals()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        var top = new EdgeRandom(max: true);
        // hom_gainexp levels while exp > exp_next: exactly exp_next does not level (rathena's loop)
        env.Run(() => HomunculusPort.GainExp(env.Map, hd, 101, env.Data, top));
        Assert.Equal(1, hd.HomLevel);
        env.Run(() => HomunculusPort.GainExp(env.Map, hd, 1, env.Data, top));
        Assert.Equal(2, hd.HomLevel);
        Assert.Equal(1, hd.Exp);
        Assert.Equal(177, hd.ExpNext);
        Assert.Equal(150 + 100, hd.BaseMaxHp);
        Assert.Equal(40 + 9, hd.BaseMaxSp);
        Assert.Equal(170 + 10, hd.Str10); // max 19 -> 19 - 19 % 10
        Assert.Equal(200 + 10, hd.Agi10);
        Assert.Equal(150 + 10, hd.Vit10);
        Assert.Equal(350 + 20, hd.Int10);
        Assert.Equal(240 + 20, hd.Dex10);
        Assert.Equal(120 + 20, hd.Luk10);
        Assert.Equal(250, hd.Hp); // full heal after the level up

        var low = new EdgeRandom(max: false);
        hd.Exp = hd.ExpNext;
        Assert.True(env.Run(() => HomunculusPort.LevelUp(env.Map, hd, env.Data, low)));
        Assert.Equal(3, hd.HomLevel);
        Assert.Equal(1, hd.SkillPoints); // one point every 3 levels
        Assert.Equal(250 + 60, hd.BaseMaxHp);
        Assert.Equal(180, hd.Str10); // min 5 -> 0
        Assert.Equal(370, hd.Int10); // min 4 -> 0
    }

    [Fact]
    public void Evolution_needs_an_evolution_class_and_resets_intimacy()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        Assert.True(env.Run(() => HomunculusPort.Evolution(env.Map, hd, env.Data, new EdgeRandom(max: false))));
        Assert.Equal(6009, hd.Class);
        Assert.Equal(1000, hd.Intimacy); // homunculus_evo_intimacy_reset
        Assert.Equal(150 + 800, hd.BaseMaxHp);
        Assert.Equal(170 + 100, hd.Str10); // 10 * EvolutionMinimum
        Assert.Contains(client.Of<ZcNpcspriteChange>(), s => s.ClassId == 6009);
        Assert.False(env.Run(() => HomunculusPort.Evolution(env.Map, hd, env.Data, new EdgeRandom(max: false)))); // already evolved
    }

    [Fact]
    public void Hunger_drops_on_the_map_clock_and_starving_costs_intimacy()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        env.Advance(59_900);
        Assert.Equal(32, hd.Hunger);
        env.Advance(200);
        Assert.Equal(31, hd.Hunger); // HungryDelay 60000
        Assert.Contains(client.Of<ZcChangestateMer>(), s => s.State == HomunculusPort.StateHungry && s.Data == 31);

        env.Run(() => hd.Hunger = 11);
        env.Advance(60_000);
        Assert.Equal(10, hd.Hunger);
        env.Advance(20_000); // homunculus_starving_rate 10: homunculus_starving_delay 20000
        Assert.Equal(9, hd.Hunger);

        env.Run(() => { hd.Hunger = 0; hd.Intimacy = 150; });
        env.Advance(20_000);
        Assert.Equal(0, hd.Hunger);
        Assert.Equal(50, hd.Intimacy); // -100 when it starves
        env.Advance(20_000);
        Assert.Null(p.Homun); // intimacy 0: the homunculus leaves (hom_delete)
        Assert.Null(hd.Map);
    }

    [Fact]
    public void Feeding_raises_intimacy_by_hunger_and_eats_the_food()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        env.Run(() => HomunculusPort.Menu(env.Map, p, 1, env.Data));
        Assert.Contains(client.Of<ZcFeedMer>(), f => f.Result == 0 && f.ItemId == hd.Db.FoodId); // no food
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = hd.Db.FoodId }, 2)));
        env.Run(() => HomunculusPort.Menu(env.Map, p, 1, env.Data));
        Assert.Equal(2100 + 75, hd.Intimacy); // hunger 32: +75
        Assert.Equal(42, hd.Hunger);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == hd.Db.FoodId).Amount);
        env.Run(() => hd.Hunger = 95);
        env.Run(() => HomunculusPort.Menu(env.Map, p, 1, env.Data));
        Assert.Equal(2175 - 50, hd.Intimacy); // overfed: -50
        Assert.Equal(100, hd.Hunger);
    }

    [Fact]
    public void Rest_and_call_check_the_homunculus_at_cast_begin()
    {
        // skill_check_condition_castbegin (skill.cpp:8701-8712): AM_REST needs an active homunculus with 80 % HP,
        // AM_CALLHOMUN fails while one is out
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var rest = Skills.SkillImpls.Get(Skills.SkillIds.AM_REST)!;
        var call = Skills.SkillImpls.Get(Skills.SkillIds.AM_CALLHOMUN)!;
        Assert.False(env.Run(() => rest.CheckCastBegin(env.Map, p, 1))); // no homunculus
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        Assert.False(env.Run(() => call.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => hd.SetVitals(119, hd.Sp)); // 79 % of 150
        Assert.False(env.Run(() => rest.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => hd.SetVitals(120, hd.Sp));
        Assert.True(env.Run(() => rest.CheckCastBegin(env.Map, p, 1)));
        Assert.True(env.Run(() => HomunculusPort.Vaporize(env.Map, p, HomState.Rest, env.Data)));
        Assert.False(env.Run(() => rest.CheckCastBegin(env.Map, p, 1))); // already resting
        Assert.True(env.Run(() => call.CheckCastBegin(env.Map, p, 1)));
    }

    [Fact]
    public void Vaporize_needs_80_percent_hp_and_call_brings_it_back()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        env.Run(() => hd.SetVitals(100, hd.Sp)); // 66 %
        Assert.False(env.Run(() => HomunculusPort.Vaporize(env.Map, p, HomState.Rest, env.Data)));
        env.Run(() => hd.SetVitals(150, hd.Sp));
        Assert.True(env.Run(() => HomunculusPort.Vaporize(env.Map, p, HomState.Rest, env.Data)));
        Assert.Null(hd.Map);
        Assert.Equal(HomState.Rest, hd.Vaporize);
        var hunger = hd.Hunger;
        env.Advance(120_000);
        Assert.Equal(hunger, hd.Hunger); // no hunger while resting
        Assert.True(env.Run(() => HomunculusPort.Call(env.Map, p, env.Data, env.NewId, env.Map.Random)));
        Assert.Same(env.Map, hd.Map);
        Assert.True(hd.IsActive);
    }

    [Fact]
    public void Homunculus_follows_its_master_attacks_the_masters_target_and_gets_exp()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _, baseLevel: 1);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        env.Run(() => env.Map.WalkTo(p, 30, 20));
        Assert.True(env.AdvanceUntil(() => Combat.Distance(hd, p) <= 3 && p.X == 30, 10_000));

        var poring = env.AddMob("PORING", 33, 20);
        env.Run(() => Combat.UnitAttack(env.Map, p, poring.Id, 1));
        Assert.True(env.AdvanceUntil(() => hd.Target == poring.Id, 2_000));
        Assert.True(env.AdvanceUntil(() => poring.IsDead || poring.Map is null, 120_000));
        // the homunculus share is homunculus_exp_gain (10) % of the master's base exp (Renewal: before the level penalty)
        Assert.True(hd.Exp > 0 || hd.HomLevel > 1);
        Assert.True(p.Character.BaseExp > 0);
    }

    [Fact]
    public void Homunculus_is_warped_back_when_its_master_is_far_away()
    {
        var env = new Env();
        var p = env.AddPlayer(10, 10, out _);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        env.Run(() => CompanionAi.MoveTo(env.Map, p, hd.Id, hd.X, hd.Y)); // a client order: the fallback AI stays out
        env.Run(() => env.Map.Relocate(p, 40, 40));
        env.Advance(2_000);
        Assert.False(Combat.CheckDistance(hd, p, 14));
        env.Advance(3_000); // unit_teleport_timer: 3 s out of range
        Assert.Equal((40, 40), (hd.X, hd.Y));
    }

    [Fact]
    public void Mercenary_contract_runs_out_and_adds_faith()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Run(() => MercenaryPort.Create(env.Map, p, ArcherMerc01, 30_000, env.Data, env.NewId(), env.Map.Now))!;
        Assert.Same(md, p.Merc);
        Assert.Same(env.Map, md.Map);
        Assert.Equal(1, p.MercOwner.ArchCalls);
        Assert.Equal(md.Db.MaxHp, md.Hp);
        var init = Assert.Single(client.Of<ZcMerInit>());
        Assert.Equal((uint)md.Id, init.Id);
        Assert.Equal(1u, init.Calls);
        env.Advance(29_000);
        Assert.Same(md, p.Merc);
        env.Advance(2_000);
        Assert.Null(p.Merc); // merc_contract_end
        Assert.Null(md.Map);
        Assert.Equal(1, p.MercOwner.ArchFaith);
        Assert.Contains(client.Of<ZcMsg>(), m => m.MsgId == MercenaryPort.MsiMerFinish);
    }

    [Fact]
    public void Mercenary_status_follows_the_renewal_formulas()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Run(() => MercenaryPort.Create(env.Map, p, ArcherMerc01, 60_000, env.Data, env.NewId(), env.Map.Now))!;
        var db = md.Db;
        Assert.Equal(db.Level + db.Dex + 150, md.Status.Hit);
        Assert.Equal(db.Level + db.Agi + 100, md.Status.Flee);
        Assert.Equal(db.Atk * 80 / 100, md.Status.Rhw.Atk);
        Assert.Equal(db.Atk * 120 / 100, md.Status.Rhw.Atk2);
        Assert.Equal(db.Str + db.Level, md.Status.Batk);
        Assert.Equal(db.Level / 10 + 10 + db.Luk * 3, md.Status.Cri);
        Assert.Equal(p.Speed, md.Speed);
    }

    [Fact]
    public void Mercenary_fights_counts_kills_and_dies_with_faith_lost()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Run(() => MercenaryPort.Create(env.Map, p, ArcherMerc01, 600_000, env.Data, env.NewId(), env.Map.Now))!;
        var poring = env.AddMob("PORING", 24, 20);
        env.Run(() => CompanionAi.Attack(env.Map, p, md.Id, poring.Id, 1));
        Assert.True(env.AdvanceUntil(() => poring.IsDead || poring.Map is null, 60_000));
        Assert.Equal(1, md.KillCount); // mercenary_kills: Poring's level is at least half the master's
        Assert.Contains(client.Of<ZcMerParChange>(), c => c.Type == MercenaryPort.SpMercKills && c.Value == 1);

        env.Run(() => Combat.StatusDamage(env.Map, null, md, md.Hp, 0));
        Assert.Null(p.Merc);
        Assert.Contains(client.Of<ZcMsg>(), m => m.MsgId == MercenaryPort.MsiMerDie);
    }

    [Fact]
    public void Owner_death_vaporizes_a_healthy_homunculus_and_sends_the_mercenary_away()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Run(() => HomunculusPort.Create(env.Map, p, Lif, env.Data, env.NewId()))!;
        env.Run(() => MercenaryPort.Create(env.Map, p, ArcherMerc01, 600_000, env.Data, env.NewId(), env.Map.Now));
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp, 0));
        Assert.True(p.IsDead);
        Assert.Equal(HomState.Rest, hd.Vaporize); // homunculus_auto_vapor 80
        Assert.Null(p.Merc);
    }
}
