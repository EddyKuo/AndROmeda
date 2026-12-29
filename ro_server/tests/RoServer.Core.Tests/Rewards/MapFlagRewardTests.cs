using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Rewards;

/// <summary>
/// The map flags of a kill and a death (rathena commit 1c33058): mob.cpp:3079-3178, 3251, 3445, 3468; pc.cpp:6832-6836,
/// 9839-9847, 10002, 10052. "nopenalty" is on the towns and on the maps of the job changes (npc/mapflag/nopenalty.txt).
/// </summary>
public sealed class MapFlagRewardTests
{
    private static MobWarpTests.Env NewEnv(out Player p)
    {
        var env = new MobWarpTests.Env(mobWarp: 0);
        p = MobWarpTests.AddPlayer(env, env.Src, 24, 22);
        p.Character.Class = 7; // a knight: a novice loses nothing anyway
        p.Character.BaseExp = 100_000;
        p.Character.JobExp = 50_000;
        p.Character.Zeny = 10_000;
        return env;
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(MapFlags.NoExpPenalty, false)]
    [InlineData(MapFlags.GvgCastle, false)] // mapdata_flag_gvg2: with or without a war
    [InlineData(MapFlags.NoZenyPenalty, true)]
    public void ADeathCostsNoExpOnAMapWithoutPenalty(int? flag, bool costs)
    {
        var env = NewEnv(out var p);
        if (flag is { } f) env.World.MapFlags.Values[("src", f)] = 1;
        var (b, j) = env.Run(env.Src, () => Experience.DeathPenalty(p, env.Data));
        Assert.Equal((costs, costs), (b > 0, j > 0));
        Assert.Equal(costs, p.Character.BaseExp < 100_000);
    }

    private static readonly MobData Poring = TestData.Mobs.Get("PORING")!;

    private static (long Base, long Job, int OnFloor) Kill(params (int Flag, int Value)[] flags)
    {
        var env = NewEnv(out var p);
        p.Character.BaseLevel = 1;
        p.Character.BaseExp = p.Character.JobExp = 0;
        p.Character.Class = 7;
        foreach (var (f, v) in flags) env.World.MapFlags.Values[("src", f)] = v;
        long b = 0, j = 0;
        env.Run(env.Src, () =>
        {
            var client = (FakeClient)p.Client;
            client.Clear();
            MobRewards.Distribute(env.Src, Poring, Poring.Level, 25, 22, [(p, 55)], env.Data, p, new ScriptedRandom()); // rolls of 0: everything drops
            foreach (var x in client.Of<ZcNotifyExp2>()) if (x.VarId == Sp.BaseExp) b += x.Amount; else j += x.Amount;
        });
        env.Advance(1000);
        return (b, j, env.Run(env.Src, () => env.Src.Units.OfType<FloorItem>().Count()));
    }

    [Fact]
    public void AKillGivesNoExpAndNoLootWhereTheMapSaysSo()
    {
        var plain = Kill();
        Assert.True(plain is { Base: > 0, Job: > 0, OnFloor: > 0 });
        Assert.Equal((0, plain.Job), (Kill((MapFlags.NoBaseExp, 1)).Base, Kill((MapFlags.NoBaseExp, 1)).Job));
        Assert.Equal((plain.Base, 0), (Kill((MapFlags.NoJobExp, 1)).Base, Kill((MapFlags.NoJobExp, 1)).Job));
        Assert.Equal((0, 0), (Kill((MapFlags.NoBaseExp, 1), (MapFlags.NoJobExp, 1)).Base, Kill((MapFlags.NoBaseExp, 1), (MapFlags.NoJobExp, 1)).Job));
        Assert.Equal(plain.Base * 3, Kill((MapFlags.BaseExpRate, 300)).Base);
        Assert.Equal(0, Kill((MapFlags.NoMobLoot, 1)).OnFloor);
        Assert.Equal(plain.Base, Kill((MapFlags.NoMobLoot, 1)).Base);
    }

    [Fact]
    public void NothingIsStolenWhereNothingDrops()
    {
        var env = NewEnv(out var p);
        var mob = env.AddMob(env.Src, "PORING", 25, 22);
        env.World.MapFlags.Values[("src", MapFlags.NoMobLoot)] = 1;
        Assert.False(env.Run(env.Src, () => ThiefSkills.StealItem(env.Src, p, mob, 10)));
        Assert.Equal(byte.MaxValue, ThiefSkills.StealFlag(mob));
        env.World.MapFlags.Values.Clear();
        var slave = env.AddMob(env.Src, "PORING", 26, 22);
        typeof(Mob).GetProperty(nameof(Mob.MasterId))!.SetValue(slave, mob.Id);
        Assert.False(env.Run(env.Src, () => ThiefSkills.StealItem(env.Src, p, slave, 10)));
        Assert.Equal(byte.MaxValue, ThiefSkills.StealFlag(slave));
    }
}
