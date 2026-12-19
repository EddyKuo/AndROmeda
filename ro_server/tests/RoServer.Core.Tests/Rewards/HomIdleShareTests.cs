// perm48: mob_dead's hom_idle_no_share (rathena src/map/mob.cpp:3066 homkillonly, 3177-3178, pc.hpp:1153 pc_isidle_hom,
// commit 1c33058, GPL-3.0): when only homunculi hit the monster, an idle master's homunculus entry gives no base or job exp.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;

namespace RoServer.Core.Tests.Rewards;

public sealed class HomIdleShareTests
{
    private static MobData Poring => TestData.Mobs.Get(1002)!;

    /// <summary>Every roll fails: no drops.</summary>
    private sealed class HighRandom : RoServer.Core.Battle.IBattleRandom { public int Next(int n) => n - 1; }

    private static BattleConfig Battle(int homIdleNoShare)
    {
        var bc = BattleConfig.Load(TestData.Paths);
        bc.Set("hom_idle_no_share", homIdleNoShare.ToString());
        return bc;
    }

    private static long BaseExpAfterKill(int homIdleNoShare, bool touched, int[] flags)
    {
        var env = new RewardEnv(Battle(homIdleNoShare));
        var p = env.AddPlayer(20, 20, out _);
        p.Homun = new Homunculus(920_000_000 + p.CharId, p, new HomunculusData());
        if (touched) PlayerIdle.Touch(p, PlayerIdle.Walk, env.Data.Battle, PlayerIdle.Now(p));
        var log = flags.Select(_ => (p, 50L)).ToList();
        env.Run(() => MobRewards.Distribute(env.Map, Poring, Poring.Level, 25, 25, log, env.Data, p, new HighRandom(), logFlags: flags));
        return p.Character.BaseExp;
    }

    [Fact]
    public void AHomunculusOnlyKillGivesAnIdleMasterNothing()
    {
        Assert.Equal(0, BaseExpAfterKill(60, touched: false, [MobDamageLogEntry.FlagHomun])); // idletime_hom is 0: idle
        Assert.True(BaseExpAfterKill(60, touched: true, [MobDamageLogEntry.FlagHomun]) > 0); // walked just now
        Assert.True(BaseExpAfterKill(0, touched: false, [MobDamageLogEntry.FlagHomun]) > 0); // hom_idle_no_share off (default)
        // the master hit it too: not homkillonly, both entries count
        Assert.True(BaseExpAfterKill(60, touched: false, [0, MobDamageLogEntry.FlagHomun]) > 0);
    }
}
