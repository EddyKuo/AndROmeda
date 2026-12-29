// How many units have a unit as their target (unit_counttargeted, unit.cpp:3516-3523, commit 1c33058): from the third on each
// takes 10 % of a player's flee and 5 % of its defence (battle.cpp:3265-3276, 4780-4797). rathena keeps a number that
// unit_set_target counts up and down (unit.cpp:2782-2800) and finds the target on any map. ro_server's maps are actors of their
// own: a monster that gave up a player who had left the map did not find the player and took nothing off, and the number grew as
// long as the player stayed logged in (LESSONS 2026-12-29: hit 94 % of the time where 8-23 % were due). Every way in which a
// target or an attacker can go away is here; the number must be what the units on the map say, after each of them.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class TargetCountTests
{
    private static int _aid = 2_900_000;

    private static MobWarpTests.Env NewEnv() => new(mobWarp: 0);

    private static Player AddPlayer(MobWarpTests.Env env, MapInstance map, int x, int y)
    {
        var aid = Interlocked.Increment(ref _aid);
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "T" + aid, Class = 7, BaseLevel = 99, JobLevel = 1, LastMap = map.Name,
            LastX = (short)x, LastY = (short)y, Str = 1, Agi = 1, Vit = 99, Int = 1, Dex = 1, Luk = 1, SaveMap = "src", SaveX = 20, SaveY = 20,
        };
        var p = new Player(new FakeClient(), aid, 0, row);
        p.Status = env.Data.Status.Calc(p);
        row.MaxHp = row.Hp = p.Status.MaxHp;
        row.MaxSp = row.Sp = p.Status.MaxSp;
        env.Run(map, () => map.Add(p));
        return p;
    }

    /// <summary>pc_setpos, then what LoadEndAck does: off the old map, on the new one.</summary>
    private static void Travel(MobWarpTests.Env env, Player p, MapInstance to, int x = 20, int y = 20)
    {
        var warp = env.World.WarpPost(p, to.Name, x, y);
        env.Pump();
        Assert.True(warp.IsCompletedSuccessfully && warp.Result);
        env.Run(to, () => { p.PendingMap = null; to.Add(p); });
        Assert.Same(to, p.Map);
    }

    private static void Attack(MobWarpTests.Env env, MapInstance map, Unit src, Unit target)
    {
        env.Run(map, () => Combat.UnitAttack(map, src, target.Id, 1));
        Assert.Equal(target.Id, src.Target);
    }

    private static int Count(MobWarpTests.Env env, Unit u) => u.Map is { } map ? env.Run(map, () => u.TargetCount) : 0;

    /// <summary>Four monsters that do not hit hard, beside (20, 20), all after the target.</summary>
    private static Mob[] Pack(MobWarpTests.Env env, MapInstance map, Unit target)
    {
        Mob[] pack = [.. new[] { (19, 20), (21, 20), (20, 19), (20, 21) }.Select(c => env.AddMob(map, "PORING", c.Item1, c.Item2))];
        foreach (var md in pack) Attack(env, map, md, target);
        Assert.Equal(4, Count(env, target));
        return pack;
    }

    /// <summary>What rathena's number should be: who on the map has the unit as its target.</summary>
    private static int Truth(MobWarpTests.Env env, Unit u) =>
        u.Map is { } map ? env.Run(map, () => map.Units.Count(o => o.Target == u.Id)) : 0;

    [Fact]
    public void MonstersLeftBehindAreNotCountedOnTheNextMap()
    {
        var env = NewEnv();
        var p = AddPlayer(env, env.Src, 20, 20);
        for (var trip = 0; trip < 3; trip++) // it added up, map after map
        {
            var pack = Pack(env, env.Src, p);
            Travel(env, p, env.Dst);
            Assert.Equal(0, Count(env, p));
            Assert.Equal(0, env.Run(env.Dst, () => Combat.Side(p).TargetedCount)); // what flee and defence are reckoned with
            env.Advance(5000); // the pack gives up
            Assert.All(pack, md => Assert.Equal(0, md.Target));
            Assert.Equal(0, Count(env, p));
            foreach (var md in pack) env.Run(env.Src, () => env.Src.Remove(md, VanishType.OutOfSight));
            Travel(env, p, env.Src);
            Assert.Equal(0, Count(env, p));
        }
    }

    [Fact]
    public void MonstersThatGiveUpWhileThePlayerLoadsTheMapAreNotCounted()
    {
        var env = NewEnv();
        var p = AddPlayer(env, env.Src, 20, 20);
        Pack(env, env.Src, p);
        env.World.WarpPost(p, "src", 5, 5); // a Fly Wing: off the map and on the same one again
        env.Pump();
        Assert.Null(p.Map);
        env.Advance(5000);
        env.Run(env.Src, () => { p.PendingMap = null; env.Src.Add(p); });
        Assert.Equal(0, Count(env, p));
    }

    [Fact]
    public void AfterDeathAndRespawnNobodyIsCounted()
    {
        var env = NewEnv();
        var p = AddPlayer(env, env.Src, 20, 20);
        Pack(env, env.Src, p);
        env.Run(env.Src, () => Combat.StatusDamage(env.Src, null, p, p.Character.Hp, 0));
        Assert.True(p.IsDead);
        env.Run(env.Src, () => Assert.True(Combat.PrepareRespawn(env.Src, p)));
        Travel(env, p, env.Dst); // the save point is elsewhere
        env.Advance(5000);
        Assert.Equal(0, Count(env, p));
        Travel(env, p, env.Src);
        Assert.Equal(0, Count(env, p));
    }

    public enum Leaves { Removed, Killed, OtherMap, Teleports, GivesUp }

    /// <summary>A monster captured, killed, warped or freed with its map takes its aim with it.</summary>
    [Theory]
    [InlineData(Leaves.Removed)]
    [InlineData(Leaves.Killed)]
    [InlineData(Leaves.OtherMap)]
    [InlineData(Leaves.Teleports)]
    [InlineData(Leaves.GivesUp)]
    public void AMonsterThatGoesAwayIsNotCountedAnyMore(Leaves how)
    {
        var env = NewEnv();
        var p = AddPlayer(env, env.Src, 20, 20);
        var pack = Pack(env, env.Src, p);
        env.Run(env.Src, () => Go(env, pack[0], how));
        Assert.Equal(3, Count(env, p));
        Assert.Equal(0, pack[0].Target);
        Assert.False(pack[0].IsAttacking);
    }

    /// <summary>The other way round: the count of a monster (MSC_ATTACKPCGT and the like) when it is the one that goes.</summary>
    [Theory]
    [InlineData(Leaves.Removed)]
    [InlineData(Leaves.Killed)]
    [InlineData(Leaves.OtherMap)]
    public void AMonsterRebornOrMovedStartsWithoutAttackers(Leaves how)
    {
        var env = NewEnv();
        Player[] players = [AddPlayer(env, env.Src, 19, 20), AddPlayer(env, env.Src, 21, 20)];
        var md = env.AddMob(env.Src, "GOLEM", 20, 20);
        foreach (var p in players) Attack(env, env.Src, p, md);
        Assert.Equal(2, Count(env, md));
        env.Run(env.Src, () => Go(env, md, how));
        env.Advance(5000); // their next blows find nobody
        Assert.All(players, p => Assert.Equal(0, p.Target));
        if (md.Map is null) Assert.Equal(0, env.Run(env.Src, () => Spawner.Spawn(env.Src, md))); // the same object again (mob_spawn)
        Assert.Equal(0, Count(env, md));
    }

    private static void Go(MobWarpTests.Env env, Mob md, Leaves how)
    {
        var map = env.Src;
        switch (how)
        {
            case Leaves.Removed: map.Remove(md, VanishType.OutOfSight); break; // a taming, a guardian, the end of an instance
            case Leaves.Killed: Combat.StatusDamage(map, null, md, md.Hp, 0); break;
            case Leaves.OtherMap: Assert.Equal(0, MobWarp.Warp(map, md, env.Dst, 5, 5, VanishType.Teleport)); break;
            case Leaves.Teleports: Assert.True(MobSkills.UnitWarp(map, md, 35, 35, VanishType.Teleport)); break;
            case Leaves.GivesUp: MobAi.UnlockTarget(map, md, map.Now); break;
        }
    }

    /// <summary>unit_remove_map_pc: a player who changes the map or logs out takes the aim off the monster (unit.cpp:3601-3603).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APlayerWhoLeavesIsNotCountedAtTheMonster(bool logsOut)
    {
        var env = NewEnv();
        var p = AddPlayer(env, env.Src, 19, 20);
        var md = env.AddMob(env.Src, "GOLEM", 20, 20);
        Attack(env, env.Src, p, md);
        Assert.Equal(1, Count(env, md));
        if (logsOut) env.Run(env.Src, () => env.Src.Remove(p, VanishType.Retired));
        else Travel(env, p, env.Dst);
        Assert.Equal(0, Count(env, md));
        Assert.Equal(0, p.Target);
        Assert.False(p.IsAttacking);
    }

    /// <summary>A homunculus or a mercenary goes with its master: as a target and as an attacker.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACompanionKeepsNoCountAndLeavesNone(bool mercenary)
    {
        var env = NewEnv();
        var p = AddPlayer(env, env.Src, 20, 20);
        Companion c = mercenary ? new Mercenary(930_000_001, p, new MercenaryData()) : new Homunculus(920_000_001, p, new HomunculusData());
        env.Run(env.Src, () => { env.Src.Add(c); HomunculusPort.WarpToMaster(env.Src, c); });
        Assert.Equal((20, 20), (c.X, c.Y));
        var pack = Pack(env, env.Src, c);
        env.Run(env.Src, () => Combat.SetTarget(env.Src, c, pack[0].Id));
        Assert.Equal(1, Count(env, pack[0]));
        env.Run(env.Src, () => env.Src.Remove(c, VanishType.OutOfSight));
        Assert.Equal(0, Count(env, pack[0]));
        env.Run(env.Dst, () => env.Dst.Add(c));
        env.Advance(5000);
        Assert.Equal(0, Count(env, c));
    }

    /// <summary>unit_remove_map: "Clear stepaction even if there is no timer" (unit.cpp:3605-3607), so a Fly Wing forgets the skill.</summary>
    [Fact]
    public void WhoLeavesTheMapForgetsTheRememberedRequest()
    {
        var env = NewEnv();
        var p = AddPlayer(env, env.Src, 10, 10);
        var md = env.AddMob(env.Src, "GOLEM", 20, 10);
        env.Run(env.Src, () => Assert.True(env.Src.RequestWalk(p, 18, 10)));
        env.Run(env.Src, () => Combat.UnitAttack(env.Src, p, md.Id, 1));
        Assert.Equal(md.Id, p.TargetTo);
        env.World.WarpPost(p, "src", 21, 11); // it lands beside the monster
        env.Pump();
        Assert.Equal(0, p.TargetTo);
        env.Run(env.Src, () => { p.PendingMap = null; env.Src.Add(p); Assert.True(env.Src.RequestWalk(p, 21, 9)); });
        env.Advance(1500);
        Assert.Equal((21, 9), (p.X, p.Y)); // it only walked past
        Assert.Equal(0, p.Target);
    }

    /// <summary>Two maps, eight players, twelve monsters and everything that can happen to them, in a random order: the count never drifts.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheCountIsAlwaysWhatTheUnitsSay(int seed)
    {
        var env = NewEnv();
        var rnd = new Random(seed);
        MapInstance[] maps = [env.Src, env.Dst];
        Player[] players = [.. Enumerable.Range(0, 8).Select(i => AddPlayer(env, maps[i % 2], 12 + i, 20))];
        Mob[] mobs = [.. Enumerable.Range(0, 12).Select(i => env.AddMob(maps[i % 2], "GOLEM", 12 + i, 21))];
        Unit[] all = [.. players, .. mobs];
        var seen = 0;
        for (var i = 0; i < 1500; i++)
        {
            var u = all[rnd.Next(all.Length)];
            var other = all[rnd.Next(all.Length)];
            if (u.Map is not { } map)
            {
                map = maps[rnd.Next(2)];
                if (u is Mob dead) env.Run(map, () => { if (dead.Map is null && !env.World.InTransit(dead.Id)) Spawner.Spawn(map, dead); });
                else env.Run(map, () => map.Add(u));
            }
            else
            {
                switch (rnd.Next(8))
                {
                    case 0 or 1 or 2: env.Run(map, () => Combat.SetTarget(map, u, other.Id)); break;
                    case 3: env.Run(map, () => Combat.StopAttack(map, u)); break;
                    case 4 when u is Player p: Travel(env, p, maps[rnd.Next(2)], 12 + rnd.Next(16), 20); break;
                    case 4: env.Run(map, () => MobWarp.Warp(map, (Mob)u, maps[rnd.Next(2)], 12 + rnd.Next(16), 21, VanishType.Teleport)); break;
                    case 5: env.Run(map, () => map.Remove(u, VanishType.OutOfSight)); break;
                    case 6 when u is Mob md: env.Run(map, () => Combat.StatusDamage(map, null, md, md.Hp, 0)); break;
                    case 7: env.Advance(100); break;
                }
            }
            foreach (var x in all)
            {
                var truth = Truth(env, x);
                seen += truth;
                Assert.Equal(truth, Count(env, x));
            }
        }
        Assert.True(seen > 1000, $"only {seen} targets in all");
    }
}
