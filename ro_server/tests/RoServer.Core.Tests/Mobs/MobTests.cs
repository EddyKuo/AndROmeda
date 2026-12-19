// Spawning, AI decisions and normal-attack combat on a fake clock, against the rules ported
// from rathena mob.cpp / unit.cpp / battle.cpp (see the headers of World/Spawner.cs,
// Units/MobAi.cs and Battle/Combat.cs).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Mobs;

public sealed class SpawnTests
{
    [Fact]
    public void AreaSpawnsLandOnWalkableCellsInsideTheArea()
    {
        // A wall column through the spawn area: nothing may land on it.
        var rows = Enumerable.Range(0, 60).Select(_ => new string('.', 31) + "#" + new string('.', 28)).ToArray();
        var env = new MobEnv([MobEnv.Line(1002, 30, 30, 5, 5, 40)], rows);
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, env.NewId));
        var mobs = env.Run(() => env.Map.Units.OfType<Mob>().ToList());
        Assert.Equal(40, mobs.Count);
        foreach (var m in mobs)
        {
            Assert.InRange(m.X, 26, 34); // xs-1 = 4 cells around the center
            Assert.InRange(m.Y, 26, 34);
            Assert.True(env.Map.Cells.Walkable(m.X, m.Y));
            Assert.Equal("Poring", m.Name); // "--en--"
            Assert.Equal(m.MaxHp, m.Hp);
        }
    }

    [Fact]
    public void RandomSpawnsKeepAwayFromTheMapEdge()
    {
        var env = new MobEnv([MobEnv.Line(1002, -1, -1, 0, 0, 50)]);
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, env.NewId));
        var mobs = env.Run(() => env.Map.Units.OfType<Mob>().ToList());
        Assert.Equal(50, mobs.Count);
        Assert.All(mobs, m => { Assert.InRange(m.X, 15, 44); Assert.InRange(m.Y, 15, 44); }); // map_edge_size 15
    }

    [Fact]
    public void RespawnDelayIsDelay1PlusVarianceAndAtLeastOneSecond()
    {
        var env = new MobEnv();
        var data = env.Data.Mobs.Get(1002)!;
        var md = new Mob(1, data, MobEnv.Line(1002, 30, 30, 1, 1, 1, delay1: 5000, delay2: 2000), "Poring", -1);
        var seen = Enumerable.Range(0, 300).Select(_ => Spawner.DelaySpawnTime(env.Map, md)).ToList();
        Assert.All(seen, t => Assert.InRange(t, 5000, 6999));
        Assert.True(seen.Distinct().Count() > 50);
        var fast = new Mob(2, data, MobEnv.Line(1002, 30, 30, 1, 1, 1, delay1: 100), "Poring", -1);
        Assert.Equal(1000, Spawner.DelaySpawnTime(env.Map, fast));
    }
}

public sealed class MobAiTests
{
    [Fact]
    public void AggressiveMonsterLocksOnAPlayerInViewRangeAndAttacks()
    {
        var env = new MobEnv();
        var zombie = env.AddMob("ZOMBIE", 26, 20);
        Assert.True((zombie.Mode & MobMode.Aggressive) != 0);
        var p = env.AddPlayer(20, 20, out var client);
        env.Advance(150);
        Assert.Equal(p.Id, zombie.TargetId);
        Assert.True(env.AdvanceUntil(() => client.Of<ZcNotifyAct>().Any(a => a.SrcId == zombie.Id && a.TargetId == p.Id), 10_000));
        Assert.Contains(client.Of<ZcNotifyMoveentry>(), m => m.Aid == (uint)zombie.Id); // it walked over
    }

    [Fact]
    public void PassiveMonsterIgnoresPlayersUntilHitThenFightsBack()
    {
        var env = new MobEnv();
        var poring = env.AddMob("PORING", 21, 20);
        Assert.True((poring.Mode & MobMode.Aggressive) == 0);
        var p = env.AddPlayer(20, 20, out var client);
        env.Advance(1000);
        Assert.Equal(0, poring.TargetId);
        env.Run(() => Combat.ActionRequest(env.Map, p, 7, poring.Id));
        Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == p.Id && a.TargetId == poring.Id);
        Assert.True(env.AdvanceUntil(() => poring.TargetId == p.Id || poring.IsDead, 5000));
        if (!poring.IsDead)
            Assert.True(env.AdvanceUntil(() => client.Of<ZcNotifyAct>().Any(a => a.SrcId == poring.Id) || poring.IsDead, 5000));
    }

    [Fact]
    public void IdleMonsterWaitsFourToFiveSecondsBeforeItsFirstRandomWalk()
    {
        var env = new MobEnv();
        var poring = env.AddMob("PORING", 30, 30);
        var start = env.Clock.NowMs;
        Assert.InRange(poring.NextWalkTime, start + 4000, start + 4999);
        env.AddPlayer(30, 40, out _); // in AREA_SIZE + 4: the hard AI runs
        env.Advance(3900);
        Assert.Equal((30, 30), (poring.X, poring.Y));
        Assert.False(poring.IsWalking);
        Assert.True(env.AdvanceUntil(() => poring.IsWalking || (poring.X, poring.Y) != (30, 30), 1300, 10));
        Assert.Equal(MobSkillState.Walk, poring.SkillState);
        Assert.True(poring.NextWalkTime >= env.Clock.NowMs + 4000 - 100); // next one at least MIN_RANDOMWALKTIME later
    }

    [Fact]
    public void MonsterDropsATargetThatLeavesItsChaseRange()
    {
        var env = new MobEnv();
        var zombie = env.AddMob("ZOMBIE", 30, 30);
        var p = env.AddPlayer(25, 30, out _);
        env.Advance(150);
        Assert.Equal(p.Id, zombie.TargetId);
        // Out of chase range (12) and view range (10), but close enough for the hard AI (18).
        env.Run(() => env.Map.Relocate(p, Math.Min(59, zombie.X + 16), zombie.Y));
        Assert.True(env.AdvanceUntil(() => zombie.TargetId == 0, 4000));
    }
}

public sealed class CombatTests
{
    [Fact]
    public void ContinuousAttacksAreOneAttackDelayApart()
    {
        var env = new MobEnv();
        var mob = env.AddMob("ZOMBIE", 21, 20);
        var p = env.AddPlayer(20, 20, out var client);
        env.Run(() => Combat.ActionRequest(env.Map, p, 7, mob.Id));
        env.Advance(p.Status.Adelay * 3 + 10);
        var mine = client.Of<ZcNotifyAct>().Where(a => a.SrcId == p.Id).Select(a => (long)a.ServerTick).ToList();
        Assert.True(mine.Count >= 3, $"{mine.Count} hits");
        for (var i = 1; i < 3; i++) Assert.Equal(p.Status.Adelay, mine[i] - mine[i - 1]);
        var theirs = client.Of<ZcNotifyAct>().Where(a => a.SrcId == mob.Id).Select(a => (long)a.ServerTick).ToList();
        for (var i = 1; i < theirs.Count; i++) Assert.True(theirs[i] - theirs[i - 1] >= mob.Status.Adelay);
    }

    [Fact]
    public void DamageArrivesAfterTheAttackMotion()
    {
        var env = new MobEnv();
        var mob = env.AddMob("ZOMBIE", 21, 20);
        var p = env.AddPlayer(20, 20, out var client);
        // Keep trying single attacks until one connects, then check HP changes only after amotion.
        for (var i = 0; i < 20; i++)
        {
            var hp = mob.Hp;
            client.Clear();
            env.Run(() => Combat.ActionRequest(env.Map, p, 0, mob.Id));
            var act = client.Of<ZcNotifyAct>().Single(a => a.SrcId == p.Id);
            if (act.Damage <= 0) { env.Advance(p.Status.Adelay); continue; }
            Assert.Equal(hp, mob.Hp);
            env.Advance(act.SrcSpeed - 1);
            Assert.Equal(hp, mob.Hp);
            env.Advance(1);
            Assert.Equal(hp - act.Damage, mob.Hp);
            Assert.Contains(client.Of<ZcHpInfo>(), h => h.Gid == (uint)mob.Id && h.Hp == mob.Hp);
            return;
        }
        Assert.Fail("no hit in 20 tries");
    }

    [Fact]
    public void DeadMonsterVanishesThenRespawns()
    {
        var env = new MobEnv([MobEnv.Line(1002, 22, 20, 1, 1, 1, delay1: 5000, boss: true)]);
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, env.NewId));
        var mob = env.Run(() => env.Map.Units.OfType<Mob>().Single());
        var p = env.AddPlayer(20, 20, out var client);
        client.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, 100_000, 0));
        Assert.True(mob.IsDead);
        Assert.Null(mob.Map);
        Assert.True(mob.SpawnPending);
        Assert.DoesNotContain(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)mob.Id);
        env.Advance(250);
        var vanish = Assert.Single(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)mob.Id);
        Assert.Equal((byte)VanishType.Dead, vanish.Type);
        env.Advance(4740);
        Assert.Null(mob.Map);
        env.Advance(20);
        Assert.Same(env.Map, mob.Map);
        Assert.False(mob.IsDead);
        Assert.Equal(mob.MaxHp, mob.Hp);
        Assert.Contains(client.Of<ZcNotifyNewentry>(), e => e.Aid == (uint)mob.Id && e.Objecttype == 5 && e.Job == 1002);
    }

    [Fact]
    public void DeadPlayerIsShownDeadAndRespawnsWithHalfHpAsNovice()
    {
        var env = new MobEnv();
        var zombie = env.AddMob("ZOMBIE", 21, 20);
        var p = env.AddPlayer(20, 20, out var client);
        env.Advance(150);
        Assert.Equal(p.Id, zombie.TargetId);
        env.Run(() => Combat.StatusDamage(env.Map, zombie, p, 1_000_000, 0));
        Assert.True(p.IsDead);
        Assert.Equal(0, p.Character.Hp);
        Assert.Contains(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)p.Id && v.Type == (byte)VanishType.Dead);
        // status_change_clear(target, 0) ends with clif_changeoption (status.cpp:13411-13416), but returns first when the
        // player has no status (13382-13383; live batch 21). The case with a status: LiveCompare21Tests.
        Assert.DoesNotContain(client.Of<ZcStateChange>(), s => s.Aid == (uint)p.Id);
        Assert.Equal(0, zombie.TargetId);
        env.Advance(2000);
        Assert.Equal(0, zombie.TargetId); // dead players are not targets
        Assert.True(env.Run(() => Combat.PrepareRespawn(env.Map, p)));
        Assert.False(p.IsDead);
        Assert.Equal(Math.Min(p.Character.MaxHp, 1 + p.Character.MaxHp / 2), p.Character.Hp); // restart_hp_rate 0, novice
        // pc_heal: the client hears the new HP before the warp (pc.cpp:1146-1150)
        Assert.Contains(client.Of<ZcParChange>(), c => c.VarId == Sp.Hp && c.Count == p.Character.Hp);
        // pc_respawn's pc_setstand(sd, true) (pc.cpp:9660, 13107-13109): EFST_SIT off and the area hears the stand-up
        // (found in the 2026-12-15 GvG respawn comparison, 438-ro-server-acceptance.md batch 17)
        Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == p.Id && a.Type == (byte)DamageType.StandUp);
        Assert.Contains(client.Of<ZcMsgStateChange>(), m => m.Index == 622 && m.State == 0);
    }

    [Fact]
    public void MonsterAppearPacketShowsHpOnlyWhenDamaged()
    {
        var env = new MobEnv();
        var mob = env.AddMob("PORING", 30, 30);
        var idle = Assert.IsType<ZcNotifyStandentry>(mob.AppearPacket(0, false));
        Assert.Equal((5, -1, -1, (short)1002), (idle.Objecttype, idle.MaxHp, idle.Hp, idle.Job));
        Assert.Equal("Poring", System.Text.Encoding.Latin1.GetString(idle.UnitName));
        env.Run(() => Combat.StatusDamage(env.Map, null, mob, 5, 0));
        var hurt = Assert.IsType<ZcNotifyStandentry>(mob.AppearPacket(0, false));
        Assert.Equal((mob.MaxHp, mob.MaxHp - 5), (hurt.MaxHp, hurt.Hp));
    }
}
