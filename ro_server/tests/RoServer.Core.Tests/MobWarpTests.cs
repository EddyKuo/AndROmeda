// Monsters that change maps (Units/MobWarp.cs): mob_warp 1 (an NPC warp), mob_warp 2 (a Warp Portal to another map),
// the hand-off between the two map actors, the respawn on the spawn map, statuses carried over, mob_warpchase
// (monster_ai 0x40) and a slave whose master is on another map. rathena src/map/unit.cpp:1427-1520,
// npc.cpp:1996-2058, 5847-5885 (npc_duplicate_npc), skill.cpp:6500-6504, mob.cpp:1435-1615, 1776-1812, script.cpp:25685-25789
// (duplicate) (commit 1c33058).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class MobWarpTests
{
    internal sealed class Env
    {
        private int _nextMob = 140_000_000;

        public Env(int mobWarp, int monsterAi = 0, int slaveStick = 0, IReadOnlyList<SpawnData>? spawns = null, MsgTable? messages = null)
        {
            var open = Enumerable.Repeat(new string('.', 40), 40).ToArray();
            var grid = TestData.Grid(open);
            var maps = new Dictionary<string, MapCells>
            {
                ["src"] = new("src", grid.Width, grid.Height, Gat(grid)),
                ["dst"] = new("dst", grid.Width, grid.Height, Gat(grid)),
            };
            var s = SkillData_.Data(maps);
            var battle = BattleConfig.Load(TestData.Paths); // its own copy: the shared one stays at mob_warp 0
            Assert.True(battle.Set("mob_warp", mobWarp.ToString()));
            Assert.True(battle.Set("monster_ai", monsterAi.ToString()));
            Assert.True(battle.Set("slave_stick_with_master", slaveStick.ToString()));
            Data = new GameData
            {
                Items = s.Items, Maps = maps, Jobs = s.Jobs, Refine = s.Refine, Battle = battle, Status = s.Status,
                AttrFix = s.AttrFix, SizeFix = s.SizeFix, StatPoints = s.StatPoints, LevelPenalty = s.LevelPenalty, Mobs = s.Mobs,
                Skills = s.Skills, SkillTree = s.SkillTree, StatusChanges = s.StatusChanges, Spawns = spawns ?? [],
                Messages = messages ?? MsgTable.Empty,
            };
            World = new GameWorld(Data, Clock) { RunActors = false, SpawnMobs = false };
            Src = World.Map("src")!;
            Dst = World.Map("dst")!;
            Src.Random = new SeededRandom(5);
            Dst.Random = new SeededRandom(6);
            Pump();
        }

        private static byte[] Gat(MapCells c)
        {
            var gat = new byte[c.Width * c.Height];
            for (var x = 0; x < c.Width; x++)
                for (var y = 0; y < c.Height; y++)
                    gat[x + y * c.Width] = c.Walkable(x, y) ? (byte)0 : (byte)1;
            return gat;
        }

        public GameData Data { get; }
        public ManualClock Clock { get; } = new(10_000);
        public GameWorld World { get; }
        public MapInstance Src { get; }
        public MapInstance Dst { get; }

        /// <summary>Both actors until neither has anything queued.</summary>
        public void Pump()
        {
            for (var i = 0; i < 5; i++) { Src.Actor.Pump(); Dst.Actor.Pump(); }
        }

        public void Run(MapInstance map, Action a) { map.Actor.Post(a); Pump(); }

        public T Run<T>(MapInstance map, Func<T> f) { T r = default!; Run(map, () => { r = f(); }); return r; }

        public void Advance(long ms)
        {
            for (var t = 0L; t < ms; t += 100) { Clock.Advance(100); Pump(); }
        }

        public Mob AddMob(MapInstance map, string aegis, int x, int y)
        {
            var data = Data.Mobs.Get(aegis)!;
            var md = new Mob(_nextMob++, data, null, data.Name, -1, x, y);
            Assert.Equal(0, Run(map, () => Spawner.Spawn(map, md)));
            return md;
        }

        public Npc AddWarp(string map, int x, int y, string dest, int dx, int dy)
        {
            var nd = World.AddNpc(new NpcSpawn
            {
                Subtype = NpcSubtype.Warp, Map = map, X = x, Y = y, Name = [], ExName = $"w_{map}_{x}_{y}", Class = Npc.WarpClass,
                TouchXs = 1, TouchYs = 1, WarpMap = dest, WarpX = dx, WarpY = dy,
            });
            Pump();
            return nd;
        }
    }

    [Fact]
    public void AMonsterOnAnNpcWarpGoesToTheOtherMapWithMobWarpOne()
    {
        var env = new Env(mobWarp: 1);
        env.AddWarp("src", 20, 20, "dst", 8, 9);
        var md = env.AddMob(env.Src, "PORING", 20, 20);
        Assert.True(env.Run(env.Src, () => MobWarp.TouchArea(env.Src, md)));
        Assert.Same(env.Dst, md.Map);
        Assert.Equal((8, 9), (md.X, md.Y));
        Assert.Null(env.Run(env.Src, () => env.Src.Find(md.Id)));
        Assert.Same(md, env.Run(env.Dst, () => env.Dst.Find(md.Id)));
        Assert.False(env.World.InTransit(md.Id));

        // a walk onto the warp does it too (unit_walktoxy_timer -> npc_touch_areanpc2)
        var walker = env.AddMob(env.Src, "PORING", 25, 20);
        env.Run(env.Src, () => Assert.True(env.Src.WalkTo(walker, 20, 20)));
        env.Advance(3000);
        Assert.Same(env.Dst, walker.Map);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void WithoutMobWarpOneTheNpcWarpIsIgnored(int mobWarp)
    {
        var env = new Env(mobWarp);
        env.AddWarp("src", 20, 20, "dst", 8, 9);
        var md = env.AddMob(env.Src, "PORING", 20, 20);
        Assert.False(env.Run(env.Src, () => MobWarp.TouchArea(env.Src, md)));
        Assert.Same(env.Src, md.Map);
    }

    [Fact]
    public void TouchAreaDoesNotCopyTheNpcList()
    {
        // mob_warp 0: the warp is skipped and the whole list is walked (RFC optional item: no map.Npcs.ToList() per step)
        var env = new Env(mobWarp: 0);
        env.AddWarp("src", 20, 20, "dst", 8, 9);
        env.AddWarp("src", 21, 20, "dst", 8, 9);
        var md = env.AddMob(env.Src, "PORING", 20, 20);
        var allocated = env.Run(env.Src, () =>
        {
            MobWarp.TouchArea(env.Src, md); // warm up
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) MobWarp.TouchArea(env.Src, md);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.Equal(0, allocated);
        Assert.Same(env.Src, md.Map);
    }

    [Fact]
    public void AWarpPortalToAnotherMapTakesTheMonsterWithMobWarpTwo()
    {
        var env = new Env(mobWarp: 2);
        var row = new CharacterRow
        {
            CharId = 781_001, AccountId = 2_781_001, Name = "Wp", Class = 4, BaseLevel = 99, JobLevel = 50,
            LastMap = "src", LastX = 10, LastY = 10, SaveMap = "dst", SaveX = 30, SaveY = 30,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Skills[SkillIds.AL_WARP] = 4;
        p.Status = env.Data.Status.Calc(p);
        p.Status.Bonus.NoGemstone = true;
        row.Sp = row.MaxSp = 1000;
        row.Hp = row.MaxHp = 1000;
        env.Run(env.Src, () =>
        {
            env.Src.Add(p);
            p.SkillState.MenuSkillId = SkillIds.AL_WARP;
            p.SkillState.MenuSkillVal = (15 << 16) | 10;
            WarpMenu.CastEndMap(env.Src, p, SkillIds.AL_WARP, "dst");
        });
        Assert.Single(SkillUnits.Groups(env.Src), x => x.SkillId == SkillIds.AL_WARP);
        env.Advance(3000); // UNT_WARP_ACTIVE -> UNT_WARP_WAITING
        var md = env.AddMob(env.Src, "PUPA", 15, 10);
        env.Advance(500);
        Assert.Same(env.Dst, md.Map);
        Assert.Equal((30, 30), (md.X, md.Y));
    }

    [Fact]
    public void TheMonsterRespawnsOnItsSpawnMapAndKeepsItsStatuses()
    {
        var poring = TestData.Mobs.Get("PORING")!;
        var line = new SpawnData("src", 10, 10, 0, 0, "--ja--", poring.Id, 1, 5000, 0, "", 0, 0, -1, false, "test.txt", 1);
        var env = new Env(mobWarp: 1, spawns: [line]);
        env.Run(env.Src, () => Spawner.SpawnAll(env.Src, env.Data, env.World.NewUnitId));
        var md = Assert.Single(env.Src.LineMobs);
        Assert.Same(env.Src, md.SpawnMap);
        env.Run(env.Src, () => StatusChange.ScStart1(env.Src, md, md, Sc.Blind, 10000, 1, 30_000));
        var end0 = md.Sc.Get(Sc.Blind)!.EndTick;
        env.Advance(10_000);

        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, md, env.Dst, 5, 5, VanishType.Teleport)));
        Assert.Same(env.Dst, md.Map);
        Assert.Equal(end0, md.Sc.Get(Sc.Blind)!.EndTick); // the same entry and timer due on the new actor
        env.Advance(end0 - env.Clock.NowMs - 1000);
        Assert.True(md.Sc.Has(Sc.Blind));
        env.Advance(2_000);
        Assert.False(md.Sc.Has(Sc.Blind));

        // dies on dst: comes back on src (npc_parse_mob's spawn map), not on dst
        env.Run(env.Dst, () => Combat.StatusDamage(env.Dst, null, md, md.Hp, 0));
        Assert.Null(md.Map);
        env.Advance(8000);
        Assert.Same(env.Src, md.Map);
        Assert.Null(env.Run(env.Dst, () => env.Dst.Find(md.Id)));
    }

    [Fact]
    public void StatusTimersKeepTheirPhaseAcrossTheMapChange()
    {
        // rAthena's status timers are not per map: unit_warp leaves them running. A warped poring and one that stays,
        // poisoned at the same time, lose HP on the same ticks; Splasher (val4 countdown) ends at the same time on both.
        var env = new Env(mobWarp: 0);
        var a = env.AddMob(env.Src, "PORING", 10, 10);
        var b = env.AddMob(env.Src, "PORING", 30, 30);
        env.Run(env.Src, () =>
        {
            Assert.True(StatusChange.Start(env.Src, null, a, Sc.Poison, 10000, 1, 0, 0, 0, 20_000, ScStart.NoAvoid));
            Assert.True(StatusChange.Start(env.Src, null, b, Sc.Poison, 10000, 1, 0, 0, 0, 20_000, ScStart.NoAvoid));
            Assert.True(StatusChange.Start(env.Src, null, a, Sc.Splasher, 10000, 1, 0, 0, 0, 4_000, ScStart.NoAvoid));
            Assert.True(StatusChange.Start(env.Src, null, b, Sc.Splasher, 10000, 1, 0, 0, 0, 4_000, ScStart.NoAvoid));
            // Ruwach steps every 20 ms (val2 counts down): restarted as a loaded status it ended at its next step
            Assert.True(StatusChange.Start(env.Src, null, a, Sc.Ruwach, 10000, 1, 0, 0, 0, 10_000, ScStart.NoAvoid));
            Assert.True(StatusChange.Start(env.Src, null, b, Sc.Ruwach, 10000, 1, 0, 0, 0, 10_000, ScStart.NoAvoid));
        });
        var hp0 = a.Hp;
        var poison = a.Sc.Get(Sc.Poison);
        env.Advance(1500);
        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, a, env.Dst, 10, 10, VanishType.Teleport)));
        Assert.Same(env.Dst, a.Map);
        Assert.Same(poison, a.Sc.Get(Sc.Poison));
        for (var t = 0; t < 5000; t += 100)
        {
            Assert.Equal(b.Hp, a.Hp);
            Assert.Equal(b.Sc.Get(Sc.Poison)?.Val4, a.Sc.Get(Sc.Poison)?.Val4);
            Assert.Equal(b.Sc.Has(Sc.Splasher), a.Sc.Has(Sc.Splasher));
            Assert.Equal(b.Sc.Get(Sc.Ruwach)?.Val2, a.Sc.Get(Sc.Ruwach)?.Val2);
            env.Advance(100);
        }
        Assert.False(a.Sc.Has(Sc.Splasher));
        Assert.True(a.Sc.Has(Sc.Ruwach));
        Assert.True(a.Hp < hp0);
    }

    [Fact]
    public void WarpChaseWalksToTheWarpThatLeadsToTheTarget()
    {
        var env = new Env(mobWarp: 1, monsterAi: 0x40);
        env.AddWarp("src", 16, 10, "dst", 20, 20);
        env.AddWarp("src", 10, 16, "prt", 20, 20); // another map: not picked
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        var target = env.AddMob(env.Dst, "PORING", 22, 22);
        Assert.Equal(1, env.Run(env.Src, () => MobWarp.WarpChase(env.Src, md, target, env.Dst)));
        Assert.Equal((16, 10), (md.ToX, md.ToY));
        Assert.Equal(2, env.Run(env.Src, () => MobWarp.WarpChase(env.Src, md, target, env.Dst))); // already on its way

        var off = new Env(mobWarp: 1, monsterAi: 0);
        off.AddWarp("src", 16, 10, "dst", 20, 20);
        var md2 = off.AddMob(off.Src, "PORING", 10, 10);
        var t2 = off.AddMob(off.Dst, "PORING", 22, 22);
        Assert.Equal(0, off.Run(off.Src, () => MobWarp.WarpChase(off.Src, md2, t2, off.Dst))); // monster_ai&0x40 off
    }

    [Fact]
    public void ASlaveStaysOnItsMapWithoutStickAndFollowsWithIt()
    {
        foreach (var stick in new[] { 0, 1 })
        {
            var env = new Env(mobWarp: 0, slaveStick: stick);
            var master = env.AddMob(env.Src, "PORING", 10, 10);
            var poring = env.Data.Mobs.Get("PORING")!.Id;
            env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, master, [poring], 1, MobSkills.NPC_SUMMONSLAVE));
            var slave = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == master.Id));
            Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, master, env.Dst, 5, 5, VanishType.Teleport)));
            env.Run(env.Src, () => MobSummons.SlaveAi(env.Src, slave, env.Src.Now));
            Assert.False(slave.IsDead);
            Assert.Same(stick == 0 ? env.Src : env.Dst, slave.Map);
        }
    }

    /// <summary>The script host: records OnTouchNPC runs, and can kill the monster from the script.</summary>
    private sealed class TouchScripts(Env env, bool kill = false) : INpcScripts
    {
        public List<(int Npc, int Unit, string Label)> Runs { get; } = [];
        public bool IsBusy(int charId) => false;
        public void Click(int npcId, int charId) { }
        public void Event(int npcId, int charId, string label) { }

        public bool UnitEvent(int npcId, int unitId, string label)
        {
            Runs.Add((npcId, unitId, label));
            if (kill && env.Src.Find(unitId) is Mob md) Combat.StatusDamage(env.Src, null, md, md.Hp, 0); // killmonster
            return true;
        }
    }

    private static Npc AddTouchNpc(Env env, int x, int y, bool label = true)
    {
        var nd = env.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "src", X = x, Y = y, Name = [], ExName = $"t_{x}_{y}", Class = 111,
            TouchXs = 1, TouchYs = 1, HasOnTouchNpc = label,
        });
        env.Pump();
        return nd;
    }

    [Fact]
    public void OnTouchNpcRunsOncePerStayInTheArea()
    {
        // npc_touch_areanpc2 (npc.cpp:2041-2053) and unit_walktoxy_timer (unit.cpp:692-699): the label runs with the
        // monster attached, md->areanpc_id keeps it from running again until a step lands off every NPC cell
        var env = new Env(mobWarp: 0);
        var scripts = new TouchScripts(env);
        env.World.NpcScripts = scripts;
        var nd = AddTouchNpc(env, 20, 20);
        AddTouchNpc(env, 20, 30, label: false); // no OnTouchNPC: nothing runs
        var md = env.AddMob(env.Src, "PORING", 25, 20);
        env.Run(env.Src, () => Assert.True(env.Src.WalkTo(md, 19, 20))); // through 21..19: three cells of the area
        env.Advance(4000);
        Assert.Equal((19, 20), (md.X, md.Y));
        Assert.Equal([(nd.Id, md.Id, "OnTouchNPC")], scripts.Runs);
        Assert.Equal(nd.Id, md.AreaNpcId);

        env.Run(env.Src, () => Assert.True(env.Src.WalkTo(md, 25, 20))); // out
        env.Advance(4000);
        Assert.Equal(0, md.AreaNpcId);
        env.Run(env.Src, () => Assert.True(env.Src.WalkTo(md, 21, 20))); // back in: runs again
        env.Advance(4000);
        Assert.Equal(2, scripts.Runs.Count);

        env.Run(env.Src, () => Assert.True(env.Src.WalkTo(md, 20, 33))); // the NPC without the label
        env.Advance(8000);
        Assert.Equal(2, scripts.Runs.Count);
    }

    [Fact]
    public void AMonsterKilledByItsOnTouchNpcStopsThere()
    {
        var env = new Env(mobWarp: 0);
        var scripts = new TouchScripts(env, kill: true);
        env.World.NpcScripts = scripts;
        AddTouchNpc(env, 20, 20);
        var md = env.AddMob(env.Src, "PORING", 20, 20);
        Assert.True(env.Run(env.Src, () => MobWarp.TouchArea(env.Src, md))); // Not Warped, but killed
        Assert.Single(scripts.Runs);
        Assert.Null(env.Run(env.Src, () => env.Src.Find(md.Id)));
    }

    internal static Player AddPlayer(Env env, MapInstance map, int x, int y)
    {
        var row = new CharacterRow
        {
            CharId = 781_100 + x, AccountId = 2_781_100 + x, Name = "T" + x, Class = 0, BaseLevel = 50, JobLevel = 10,
            LastMap = map.Name, LastX = (short)x, LastY = (short)y, SaveMap = map.Name, SaveX = (short)x, SaveY = (short)y, Hp = 5000,
            MaxHp = 5000,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Status = env.Data.Status.Calc(p);
        env.Run(map, () => map.Add(p));
        return p;
    }

    /// <summary>The player leaves src and shows up on dst with the same game id (what pc_setpos does to the map blocks).</summary>
    private static void MovePlayer(Env env, Player p, int x, int y)
    {
        env.Run(env.Src, () => env.Src.Remove(p, VanishType.Teleport));
        var row = p.Character;
        row.LastMap = "dst";
        row.LastX = (short)x;
        row.LastY = (short)y;
        var moved = new Player(new FakeClient(), row.AccountId, 0, row);
        moved.Status = env.Data.Status.Calc(moved);
        env.Run(env.Dst, () => env.Dst.Add(moved));
        Assert.Equal(p.Id, moved.Id);
    }

    [Fact]
    public void TheAttackTimerChasesATargetThatLeftThroughAWarp()
    {
        // mob_ai_sub_hard_attacktimer (mob.cpp:2228-2248): map_id2bl finds the target on dst, mob_warpchase walks to the warp
        var env = new Env(mobWarp: 1, monsterAi: 0x40);
        env.AddWarp("src", 16, 10, "dst", 20, 20);
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        var p = AddPlayer(env, env.Src, 11, 10);
        env.Run(env.Src, () => Combat.UnitAttack(env.Src, md, p.Id, 1));
        Assert.Equal(p.Id, md.Target);
        MovePlayer(env, p, 21, 21);
        Assert.True(env.Run(env.Src, () => MobAi.AttackTimer(env.Src, md, env.Src.Now)));
        Assert.Equal((16, 10), (md.ToX, md.ToY));

        var off = new Env(mobWarp: 1, monsterAi: 0); // no warp chase: the target is not visible, the attack ends
        off.AddWarp("src", 16, 10, "dst", 20, 20);
        var md2 = off.AddMob(off.Src, "PORING", 10, 10);
        var p2 = AddPlayer(off, off.Src, 11, 10);
        off.Run(off.Src, () => Combat.UnitAttack(off.Src, md2, p2.Id, 1));
        MovePlayer(off, p2, 21, 21);
        Assert.False(off.Run(off.Src, () => MobAi.AttackTimer(off.Src, md2, off.Src.Now)));
    }

    [Fact]
    public async Task AMonsterKeepsAPlayerWhoIsStillLoadingTheNextMap()
    {
        // pc_setpos (pc.cpp:7121-7124) moves sd->m before clif_parse_LoadEndAck; map_id2bl still finds the player, so
        // mob_ai_sub_hard (mob.cpp:1914) warp-chases instead of unlocking. Live batch 23: rathena's Deviace followed the
        // player through prontera -> prt_fild08, ro_server's dropped the player while the client loaded.
        var env = new Env(mobWarp: 1, monsterAi: 0x40);
        env.AddWarp("src", 16, 10, "dst", 20, 20);
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        var p = AddPlayer(env, env.Src, 11, 10);
        Assert.True(env.World.TryAddOnline(p));
        env.Run(env.Src, () => Combat.UnitAttack(env.Src, md, p.Id, 1));
        Assert.Equal(p.Id, md.Target);
        var warp = env.World.WarpAsync(p, "dst", 21, 21);
        env.Pump();
        Assert.True(await warp);
        Assert.Null(p.Map);
        Assert.Same(env.Dst, p.PendingMap);
        var (found, foundMap) = env.Run(env.Src, () => MobWarp.FindTarget(env.Src, p.Id));
        Assert.Same(p, found);
        Assert.Same(env.Dst, foundMap);
        Assert.True(env.Run(env.Src, () => MobAi.AttackTimer(env.Src, md, env.Src.Now)));
        Assert.Equal((16, 10), (md.ToX, md.ToY));
    }

    [Fact]
    public async Task AMonsterKeepsAPlayerWhoIsLoadingTheSameMapAndWalksToTheNewCell()
    {
        // #104 for a warp on the same map (@jump, Teleport): pc_setpos (pc.cpp:7121-7124) leaves sd->m on this map, so in
        // mob_ai_sub_hard (mob.cpp:1904-1922) map_id2bl's target has tbl->m == md->m and status_check_skilluse (no bl->prev
        // check) passes: the monster keeps its target and walks to the new cell (unit_walktobl, mob.cpp:2213). Before local
        // batch 24 ro_server unlocked a standing monster here.
        var env = new Env(mobWarp: 0);
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        var p = AddPlayer(env, env.Src, 11, 10);
        Assert.True(env.World.TryAddOnline(p));
        env.Run(env.Src, () => MobAi.SetAttackedId(env.Src, md, p.Id, env.Src.Now, true));
        Assert.Equal(p.Id, md.TargetId);
        Assert.False(md.IsWalking);

        var warp = env.World.WarpAsync(p, "src", 18, 10);
        env.Pump();
        Assert.True(await warp);
        Assert.Null(p.Map);
        Assert.Same(env.Src, p.PendingMap);
        Assert.Same(env.Src, Combat.MapOf(p));
        env.Clock.Advance(1000);
        Assert.True(env.Run(env.Src, () => MobAi.SubHard(env.Src, md, env.Src.Now)));
        Assert.Equal(p.Id, md.TargetId);
        Assert.Equal(p.Id, md.TargetTo);
        Assert.True(md.IsWalking);
        Assert.True(Combat.Distance(md.ToX - 18, md.ToY - 10) <= md.Status.Rhw.Range);

        // a player loading another map is still dropped by a standing monster without warp chase (tbl->m != md->m)
        var e2 = new Env(mobWarp: 0);
        var md2 = e2.AddMob(e2.Src, "PORING", 10, 10);
        var p2 = AddPlayer(e2, e2.Src, 11, 10);
        Assert.True(e2.World.TryAddOnline(p2));
        e2.Run(e2.Src, () => MobAi.SetAttackedId(e2.Src, md2, p2.Id, e2.Src.Now, true));
        var warp2 = e2.World.WarpAsync(p2, "dst", 18, 10);
        e2.Pump();
        Assert.True(await warp2);
        e2.Clock.Advance(1000);
        e2.Run(e2.Src, () => MobAi.SubHard(e2.Src, md2, e2.Src.Now));
        Assert.Equal(0, md2.TargetId);
    }

    [Fact]
    public async Task AnAttackingMonsterFollowsAPlayerWhoIsLoadingTheSameMap()
    {
        // Live batch 27 (mobjump): a Spore hitting the player, who then used @jump 9 cells away. During the ~800 ms the
        // client loaded, rathena's Spore walked after him (mob_ai_sub_hard_attacktimer -> mob_ai_sub_hard -> unit_walktobl,
        // mob.cpp:2227-2246); ro_server's stood still.
        var env = new Env(mobWarp: 0);
        env.Run(env.Src, () => MobAi.Start(env.Src)); // the 100 ms hard AI timer (SpawnMobs is off here)
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        var p = AddPlayer(env, env.Src, 11, 10);
        Assert.True(env.World.TryAddOnline(p));
        env.Run(env.Src, () => MobAi.SetAttackedId(env.Src, md, p.Id, env.Src.Now, true));
        Assert.Equal(p.Id, md.TargetId);
        Assert.True(md.IsAttacking);
        var warp = env.World.WarpAsync(p, "src", 18, 10);
        env.Pump();
        Assert.True(await warp);
        Assert.Same(env.Src, p.PendingMap);
        env.Advance(800);
        Assert.Equal(p.Id, md.TargetId);
        Assert.True(md.IsWalking || md.X > 10, $"monster at {md.X},{md.Y}");
    }

    [Fact]
    public void TheChaseUpdateTurnsToTheWarpAndKeepsWalkingToIt()
    {
        // unit_update_chase (unit.cpp:140-160): the chased target is on another map: warp chase 1 replaces the walk, 2 goes on
        var env = new Env(mobWarp: 1, monsterAi: 0x40);
        env.AddWarp("src", 16, 10, "dst", 20, 20);
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        var p = AddPlayer(env, env.Src, 10, 18);
        env.Run(env.Src, () => Assert.True(env.Src.WalkToBl(md, p, 1, 2)));
        Assert.Equal(p.Id, md.TargetTo);
        MovePlayer(env, p, 21, 21);
        Assert.True(env.Run(env.Src, () => Combat.UpdateChase(env.Src, md, true)));
        Assert.Equal((16, 10), (md.ToX, md.ToY));
        Assert.False(env.Run(env.Src, () => Combat.UpdateChase(env.Src, md, true))); // already walking to the warp
        env.Advance(3000);
        Assert.Same(env.Dst, md.Map); // went through it (npc_touch_areanpc2)

        // without fullcheck a target on another map is neither attacked nor dropped (unit.cpp:124, 140, 162)
        var e2 = new Env(mobWarp: 1, monsterAi: 0x40);
        var md2 = e2.AddMob(e2.Src, "PORING", 10, 10);
        var p2 = AddPlayer(e2, e2.Src, 10, 18);
        e2.Run(e2.Src, () => Assert.True(e2.Src.WalkToBl(md2, p2, 1, 2)));
        MovePlayer(e2, p2, 21, 21);
        Assert.False(e2.Run(e2.Src, () => Combat.UpdateChase(e2.Src, md2, false)));
        Assert.Equal(p2.Id, md2.TargetTo);
    }

    [Fact]
    public void ASlaveWalksTowardItsFarMastersCoordinates()
    {
        // mob.cpp:1565-1575: no slave_stick_with_master, master on dst: map_search_freecell around the master's x, y on dst,
        // then unit_walktoxy to those coordinates on src
        var env = new Env(mobWarp: 0);
        var master = env.AddMob(env.Src, "PORING", 10, 10);
        var poring = env.Data.Mobs.Get("PORING")!.Id;
        env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, master, [poring], 1, MobSkills.NPC_SUMMONSLAVE));
        var slave = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == master.Id));
        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, master, env.Dst, 30, 30, VanishType.Teleport)));
        env.Advance(2000); // past the walk delay of the summon
        Assert.True(env.Run(env.Src, () => MobSummons.SlaveAi(env.Src, slave, env.Src.Now)));
        Assert.Same(env.Src, slave.Map);
        Assert.True(Math.Abs(slave.ToX - 30) <= MobSummons.MobSlaveDistance && Math.Abs(slave.ToY - 30) <= MobSummons.MobSlaveDistance);
        Assert.True(slave.IsWalking);
    }

    [Fact]
    public void TheLazyAiLeavesAnUnspottedSlaveAloneWithSlaveActiveWithMasterOff()
    {
        // mob_ai_sub_lazy (mob.cpp:2402-2428): the think and skill intervals, then the warp chase, then the slave part,
        // which runs only for a spotted slave (or a spotted master with slave_active_with_master)
        var env = new Env(mobWarp: 0);
        var master = env.AddMob(env.Src, "PORING", 10, 10);
        var poring = env.Data.Mobs.Get("PORING")!.Id;
        env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, master, [poring], 1, MobSkills.NPC_SUMMONSLAVE));
        var slave = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == master.Id));
        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, master, env.Dst, 30, 30, VanishType.Teleport)));
        var at = (slave.X, slave.Y);
        env.Advance(5000);
        env.Run(env.Src, () => MobAi.LazyTimer(env.Src, env.Src.Now));
        Assert.Equal(at, (slave.X, slave.Y));
        Assert.False(slave.IsWalking);

        var p = AddPlayer(env, env.Src, 36, 36); // online, far away (mob_clean_spotted keeps only players online)
        env.Run(env.Src, () => MobAi.AddSpotted(slave, p.CharId)); // the player saw it
        env.Run(env.Src, () => MobAi.LazyTimer(env.Src, env.Src.Now));
        Assert.True(slave.IsWalking);
        Assert.True(Math.Abs(slave.ToX - 30) <= MobSummons.MobSlaveDistance && Math.Abs(slave.ToY - 30) <= MobSummons.MobSlaveDistance);
    }

    [Fact]
    public void UnitWarpOfAMonsterToAnotherMapThroughTheApiPathIsTheSameHandOff()
    {
        var env = new Env(mobWarp: 0);
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        // unit_warp itself does not look at mob_warp (it is for the NPC warps and portals)
        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, md, env.Dst, -1, -1, VanishType.Teleport)));
        Assert.Same(env.Dst, md.Map);
        Assert.True(env.Dst.Cells.Walkable(md.X, md.Y));
        // gone already: the second warp is refused (bl->prev == nullptr)
        Assert.Equal(1, env.Run(env.Src, () => MobWarp.Warp(env.Src, md, env.Dst, 5, 5, VanishType.Teleport)));
    }

    [Fact]
    public void ADuplicatedNpcRunsItsOnTouchNpcForMonsters()
    {
        // BUILDIN_FUNC(duplicate) -> npc_duplicate_npc: "<i>_<map id>_<x>_<y>", the source's script and its span
        var env = new Env(mobWarp: 0);
        var scripts = new TouchScripts(env);
        env.World.NpcScripts = scripts;
        var src = AddTouchNpc(env, 20, 20);
        var copy = ScriptUnits.DuplicateNpc(env.World, src, new GameApi.NpcDuplicateSpec(src.ExName, "src", 30, 10), mapId: 4)!;
        var again = ScriptUnits.DuplicateNpc(env.World, src, new GameApi.NpcDuplicateSpec(src.ExName, "src", 30, 10, Xs: -1), mapId: 4)!;
        env.Pump();
        Assert.Equal(("0_4_30_10", "1_4_30_10"), (copy.ExName, again.ExName)); // the first i not in use
        Assert.Equal((src.ExName, "DUPLICATE"), (copy.Spawn.SourceExName, copy.Spawn.Source));
        Assert.Equal((1, 1), (copy.Spawn.TouchXs, copy.Spawn.TouchYs));
        Assert.False(again.HasArea); // xs -1: w4 is the class alone, no touch area
        Assert.Same(env.Src, copy.Map);

        var md = env.AddMob(env.Src, "PORING", 31, 10);
        Assert.False(env.Run(env.Src, () => MobWarp.TouchArea(env.Src, md)));
        Assert.Equal([(copy.Id, md.Id, "OnTouchNPC")], scripts.Runs); // ev_db "0_4_30_10::OnTouchNPC"
        Assert.Equal(copy.Id, md.AreaNpcId);
    }

    [Fact]
    public void ADuplicateOfAWarpTakesTheClassAndXsWordsAsItsSpan()
    {
        // npc_parse_duplicate reads a warp's span with "%hd,%hd" from w4 = "<class>,<xs>,<ys>" (npc.cpp:4579), as rathena does
        var env = new Env(mobWarp: 1);
        var warp = env.AddWarp("src", 20, 20, "dst", 8, 9);
        var copy = ScriptUnits.DuplicateNpc(env.World, warp, new GameApi.NpcDuplicateSpec(warp.ExName, "src", 10, 30, Class: 2, Xs: 3, Ys: 1), 0)!;
        Assert.Equal((2, 3, Npc.WarpClass), (copy.Spawn.TouchXs, copy.Spawn.TouchYs, copy.Class));
        Assert.Equal(("dst", 8, 9), (copy.Spawn.WarpMap, copy.Spawn.WarpX, copy.Spawn.WarpY));
        // without a span (xs -1) the line is skipped: "Invalid span format for duplicate warp"
        Assert.Null(ScriptUnits.DuplicateNpc(env.World, warp, new GameApi.NpcDuplicateSpec(warp.ExName, "src", 10, 32, Xs: -1), 0));
    }

    [Fact]
    public void ASlaveTakesTheTargetOfItsMasterOnAnotherMap()
    {
        // mob.cpp:1585-1615 for a master on dst: the master's attack target (ud->target with attack_continue) becomes
        // the slave's target_id, through the master's actor and back
        var env = new Env(mobWarp: 0);
        var master = env.AddMob(env.Src, "PORING", 10, 10);
        var poring = env.Data.Mobs.Get("PORING")!.Id;
        env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, master, [poring], 1, MobSkills.NPC_SUMMONSLAVE));
        var slave = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == master.Id));
        // the master lands on the slave's coordinates (other map): close enough, so the slave does not walk
        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, master, env.Dst, slave.X + 1, slave.Y, VanishType.Teleport)));
        env.Advance(2000);
        var p = AddPlayer(env, env.Dst, slave.X + 2, slave.Y);
        env.Run(env.Dst, () => Combat.UnitAttack(env.Dst, master, p.Id, 1));
        Assert.Equal(p.Id, master.Target);

        env.Run(env.Src, () => MobSummons.SlaveAi(env.Src, slave, env.Src.Now));
        Assert.Equal(p.Id, slave.TargetId);
        Assert.Equal(env.Src.Now, slave.LastLinkTime);
        Assert.False(slave.IsWalking);
    }

    [Fact]
    public void AHiddenTargetOfAFarMasterIsNotTakenButTheLinkTimeIsSet()
    {
        var env = new Env(mobWarp: 0);
        var master = env.AddMob(env.Src, "PORING", 10, 10);
        var poring = env.Data.Mobs.Get("PORING")!.Id;
        env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, master, [poring], 1, MobSkills.NPC_SUMMONSLAVE));
        var slave = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == master.Id));
        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, master, env.Dst, slave.X + 1, slave.Y, VanishType.Teleport)));
        env.Advance(2000);
        var linked0 = slave.LastLinkTime;
        env.Run(env.Src, () => MobSummons.SlaveAi(env.Src, slave, env.Src.Now)); // the master has no target: nothing
        Assert.Equal((0, linked0), (slave.TargetId, slave.LastLinkTime));

        var p = AddPlayer(env, env.Dst, slave.X + 2, slave.Y);
        env.Run(env.Dst, () => Combat.UnitAttack(env.Dst, master, p.Id, 1));
        p.Character.Option |= 0x2; // OPTION_HIDE: status_check_skilluse fails for a poring
        env.Advance(1000);
        env.Run(env.Src, () => MobSummons.SlaveAi(env.Src, slave, env.Src.Now));
        Assert.Equal(0, slave.TargetId);
        Assert.Equal(env.Src.Now, slave.LastLinkTime); // md->last_linktime = tick once tbl was found
    }

    [Fact]
    public void AClosedCellDoesNotStopTheArrivalAndTheStatusesStay()
    {
        // unit_warp checks the cell and places the monster in one go; a setcell on the new map between the two actors'
        // jobs finds it already there (推論), so the arrival goes on with the cell PlanWarp picked
        var env = new Env(mobWarp: 0);
        var md = env.AddMob(env.Src, "PORING", 10, 10);
        env.Run(env.Src, () => StatusChange.ScStart1(env.Src, md, md, Sc.Blind, 10000, 1, 30_000));
        env.Dst.Actor.Post(() => env.Dst.Cells.SetCell(5, 5, MapCells.CellWalkable, false)); // runs before the arrival
        Assert.Equal(0, env.Run(env.Src, () => MobWarp.Warp(env.Src, md, env.Dst, 5, 5, VanishType.Teleport)));
        Assert.False(env.Dst.Cells.Walkable(5, 5));
        Assert.Same(env.Dst, md.Map);
        Assert.Equal((5, 5), (md.X, md.Y));
        Assert.True(md.Sc.Has(Sc.Blind));
        Assert.False(env.World.InTransit(md.Id));
    }
}
