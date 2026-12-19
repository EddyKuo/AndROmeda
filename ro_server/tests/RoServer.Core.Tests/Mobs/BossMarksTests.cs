// boss55: ro_server's map-wide minimap marks of MVPs and bosses (ZC_ROSERVER_BOSS_MARKS, World/MapInstance.BossMarks.cs).
// Not rathena: a deliberate rule change (docs/4-status/42-coverage/426-rathena-diff.md §7.2), off in GameData unless turned on.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Mobs;

public sealed class BossMarksTests
{
    private static MobEnv On()
    {
        var env = new MobEnv(startAi: false);
        env.Data.MinimapBossMarks = true;
        return env;
    }

    [Fact]
    public void OffSendsNothingAsRathena()
    {
        var env = new MobEnv(startAi: false); // GameData.MinimapBossMarks false: rathena's behaviour
        env.AddMob("BAPHOMET", 50, 50);
        var p = env.AddPlayer(5, 5, out var c);
        env.Advance(3000);
        Assert.Empty(c.Of<ZcRoserverBossMarks>());
        Assert.NotNull(p);
    }

    [Fact]
    public void EnteringPlayerGetsEveryBossOfTheMapButNotOrdinaryMonsters()
    {
        var env = On();
        var mvp = env.AddMob("BAPHOMET", 50, 50);   // MD_MVP: boss type 2
        var mini = env.AddMob("MASTERING", 40, 45); // Class: Boss: boss type 1
        env.AddMob("PORING", 45, 45);
        env.AddPlayer(5, 5, out var c); // far out of sight of all three
        var full = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(1, full.Full);
        Assert.Equal(2, full.Marks.Count);
        var b = full.Marks.Single(m => m.Gid == (uint)mvp.Id);
        Assert.Equal((1039, 2, 50, 50), ((int)b.MobClass, (int)b.BossType, (int)b.X, (int)b.Y));
        var m2 = full.Marks.Single(m => m.Gid == (uint)mini.Id);
        Assert.Equal((1090, 1, 40, 45), ((int)m2.MobClass, (int)m2.BossType, (int)m2.X, (int)m2.Y));
    }

    [Fact]
    public void EnteringAMapWithoutBossesGetsAnEmptyFullList()
    {
        var env = On();
        env.AddPlayer(5, 5, out var c);
        var full = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(1, full.Full);
        Assert.Empty(full.Marks);
    }

    [Fact]
    public void SpawnMoveAndDeathAreSentToEveryoneOnTheMap()
    {
        var env = On();
        var p = env.AddPlayer(5, 5, out var c);
        var other = env.AddPlayer(55, 5, out var c2);
        c.Clear();
        c2.Clear();
        var mvp = env.AddMob("BAPHOMET", 50, 50);
        var spawn = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(0, spawn.Full);
        Assert.Equal((uint)mvp.Id, Assert.Single(spawn.Marks).Gid);
        Assert.Equal(2, spawn.Marks[0].BossType);
        Assert.Single(c2.Of<ZcRoserverBossMarks>());

        // standing still: nothing more after the update interval
        c.Clear();
        env.Advance(2500);
        Assert.Empty(c.Of<ZcRoserverBossMarks>());

        // moved: one update within the interval, the new cell
        env.Run(() => env.Map.Relocate(mvp, 30, 32));
        env.Advance(1000);
        var moved = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(0, moved.Full);
        Assert.Equal((30, 32), ((int)Assert.Single(moved.Marks).X, (int)moved.Marks[0].Y));

        // dead: boss type 0 for its gid
        c.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, p, mvp, 10_000_000, 0));
        Assert.True(mvp.IsDead);
        var gone = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(((uint)mvp.Id, 0), (Assert.Single(gone.Marks).Gid, (int)gone.Marks[0].BossType));
        Assert.NotNull(other);
    }

    [Fact]
    public void NoTimerRunsOnAMapWithoutPlayers()
    {
        var env = On();
        env.AddMob("BAPHOMET", 50, 50);
        Assert.False(env.Map.BossMarkTimerRunning); // no player: nothing to update, no timer
        var p = env.AddPlayer(5, 5, out _);
        Assert.True(env.Map.BossMarkTimerRunning);
        env.Run(() => env.Map.Remove(p, World.VanishType.Retired));
        env.Advance(1000); // the next update finds nobody and stops
        Assert.False(env.Map.BossMarkTimerRunning);
    }

    // ---- gaps closed after the npc55 merge (2026-12-19): hidden bosses, class changes ----

    private static MobEnv OnWithStatuses()
    {
        var env = new MobEnv(startAi: false, statuses: true);
        env.Data.MinimapBossMarks = true;
        return env;
    }

    [Fact]
    public void AHiddenBossIsLeftOutOfTheListAndComesBackWhenItShowsAgain()
    {
        // status_check_visibility (status.cpp:2319-2341): hiding, cloaking, chase walk, camouflage ... hide a monster from a
        // player (no boss class, no detector); OPTION_INVISIBLE units are never shown (clif.cpp:4084-4086)
        var env = OnWithStatuses();
        var mvp = env.AddMob("BAPHOMET", 50, 50);
        env.AddPlayer(5, 5, out var c);
        c.Clear();
        env.Run(() => StatusChange.Start(env.Map, mvp, mvp, Sc.Hiding, 10000, 1, 30_000, ScStart.NoAvoid));
        Assert.True(mvp.Sc.Has(Sc.Hiding));
        var hidden = Assert.Single(c.Of<ZcRoserverBossMarks>()); // at once, not at the next update
        Assert.Equal(((uint)mvp.Id, 0), (Assert.Single(hidden.Marks).Gid, (int)hidden.Marks[0].BossType));

        // a player entering now does not learn about it, and a hidden move is not sent
        env.AddPlayer(55, 5, out var late);
        Assert.Empty(Assert.Single(late.Of<ZcRoserverBossMarks>()).Marks);
        c.Clear();
        env.Run(() => env.Map.Relocate(mvp, 30, 32));
        env.Advance(2000);
        Assert.Empty(c.Of<ZcRoserverBossMarks>());

        env.Run(() => StatusChange.End(env.Map, mvp, Sc.Hiding));
        var back = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal((2, 30, 32), ((int)Assert.Single(back.Marks).BossType, (int)back.Marks[0].X, (int)back.Marks[0].Y));
    }

    [Fact]
    public void AnOptionSetByAScriptIsCaughtByTheNextUpdate()
    {
        var env = OnWithStatuses();
        var mvp = env.AddMob("BAPHOMET", 50, 50);
        env.AddPlayer(5, 5, out var c);
        c.Clear();
        env.Run(() => ScriptUnits.SetMob(env.Map, mvp, ScriptUnits.UmobScOption, mvp.Sc.Option | Primitives.UnitOption.OptionInvisible)); // setunitdata UMOB_SCOPTION
        env.Advance(1000);
        var gone = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(0, Assert.Single(gone.Marks).BossType);
        c.Clear();
        env.Run(() => ScriptUnits.SetMob(env.Map, mvp, ScriptUnits.UmobScOption, mvp.Sc.Option & ~Primitives.UnitOption.OptionInvisible));
        env.Advance(1000);
        Assert.Equal(2, Assert.Single(Assert.Single(c.Of<ZcRoserverBossMarks>()).Marks).BossType);
    }

    [Fact]
    public void AClassChangeOnTheMapAddsChangesOrRemovesTheMark()
    {
        // mob_class_change (mob.cpp:3803-3866; NPC_METAMORPHOSIS, NPC_TRANSFORMATION, SA_CLASSCHANGE, Units/MobSkills.cs)
        var env = OnWithStatuses();
        var poring = env.AddMob("PORING", 40, 40);
        var mini = env.AddMob("MASTERING", 45, 45);
        env.AddPlayer(5, 5, out var c);
        c.Clear();

        Assert.True(env.Run(() => MobSkills.ClassChange(env.Map, poring, 1039))); // Poring -> Baphomet: now an MVP
        var added = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(((uint)poring.Id, 1039, 2), (Assert.Single(added.Marks).Gid, (int)added.Marks[0].MobClass, (int)added.Marks[0].BossType));

        c.Clear();
        Assert.True(env.Run(() => MobSkills.ClassChange(env.Map, mini, 1002))); // Mastering -> Poring: not a boss any more
        var removed = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal(((uint)mini.Id, 0), (Assert.Single(removed.Marks).Gid, (int)removed.Marks[0].BossType));

        c.Clear();
        Assert.True(env.Run(() => MobSkills.ClassChange(env.Map, poring, 1090))); // Baphomet -> Mastering: MVP to mini-boss
        var changed = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal((1090, 1), ((int)Assert.Single(changed.Marks).MobClass, (int)changed.Marks[0].BossType));

        // nothing left behind: the next updates send nothing, and a late player gets the one boss
        c.Clear();
        env.Advance(2000);
        Assert.Empty(c.Of<ZcRoserverBossMarks>());
        env.AddPlayer(55, 5, out var late);
        Assert.Equal((uint)poring.Id, Assert.Single(Assert.Single(late.Of<ZcRoserverBossMarks>()).Marks).Gid);
    }

    [Fact]
    public void APlayerEnteringDoesNotSwallowAMoveTheOthersHaveNotSeen()
    {
        var env = On();
        var mvp = env.AddMob("BAPHOMET", 50, 50);
        env.AddPlayer(5, 5, out var c);
        env.Run(() => env.Map.Relocate(mvp, 30, 32));
        env.AddPlayer(55, 5, out _); // its full list has 30,32
        c.Clear();
        env.Advance(1000);
        var moved = Assert.Single(c.Of<ZcRoserverBossMarks>());
        Assert.Equal((30, 32), ((int)Assert.Single(moved.Marks).X, (int)moved.Marks[0].Y));
    }
}
