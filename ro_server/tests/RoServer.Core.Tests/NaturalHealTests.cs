// Natural HP / SP regeneration (Status/NaturalHeal.cs, rathena status.cpp status_calc_regen / status_natural_heal):
// the amounts, the intervals, walking, being full, overweight, skill regen with ZC_RECOVERY.
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class NaturalHealTests
{
    private static (MarketEnv Env, Player P, FakeClient Client) Setup(int vit = 10)
    {
        var env = new MarketEnv(statusChanges: true);
        var p = env.AddPlayer(5, 5, out var client);
        p.Character.Vit = (short)vit;
        p.Status = env.Data.Status.Calc(p);
        p.Character.MaxHp = p.Status.MaxHp;
        p.Character.MaxSp = p.Status.MaxSp;
        p.Character.Hp = 10;
        p.Character.Sp = 1;
        return (env, p, client);
    }

    private static void Tick(MarketEnv env, long tick) => env.Run(() => NaturalHeal.Timer(env.Map, tick));

    [Fact]
    public void TheAmountFollowsVitAndMaxHp()
    {
        var (_, p, _) = Setup(vit: 10);
        var v = NaturalHeal.Values(p);
        Assert.Equal(10 / 5 + Math.Max(1, p.Status.MaxHp / 200), v.Hp);
        Assert.Equal(1 + p.Status.Int / 6 + p.Status.MaxSp / 100, v.Sp);
        Assert.Equal((0, 0), (v.SkillHp, v.SkillSp));
    }

    [Fact]
    public void HpComesBackEveryIntervalAndSpOnItsOwn()
    {
        var (env, p, client) = Setup();
        var v = NaturalHeal.Values(p);
        Tick(env, 100_000); // the ticks start
        Tick(env, 105_500);
        Assert.Equal(10, p.Character.Hp); // 5500 < 6000 - 250
        Tick(env, 106_000);
        Assert.Equal(10 + v.Hp, p.Character.Hp);
        Assert.Contains(client.Of<ZcParChange>(), c => c.VarId == Sp.Hp && c.Count == 10 + v.Hp);
        Assert.Equal(1, p.Character.Sp); // natural_healsp_interval 8000
        Tick(env, 108_000);
        Assert.Equal(1 + v.Sp, p.Character.Sp);
    }

    [Fact]
    public void WalkingOverweightAndFullStopIt()
    {
        var (env, p, client) = Setup();
        Tick(env, 100_000);
        p.Character.Hp = p.Character.MaxHp;
        client.Clear();
        Tick(env, 106_000);
        Assert.DoesNotContain(client.Of<ZcParChange>(), c => c.VarId == Sp.Hp); // full: nothing sent

        p.Character.Hp = 10;
        p.Status.Weight = p.Status.MaxWeight; // over natural_heal_weight_rate
        env.Run(() => WeightStatus.Update(p, env.Data)); // pc_updateweightstatus sets regen.state.overweight
        Tick(env, 112_000);
        Assert.Equal(10, p.Character.Hp);
        p.Status.Weight = 0;
        env.Run(() => WeightStatus.Update(p, env.Data));
        env.Run(() => env.Map.WalkTo(p, 20, 5));
        Assert.True(p.IsWalking);
        Tick(env, 118_000);
        Assert.Equal(10, p.Character.Hp); // no HP while walking, and the tick restarts
    }

    [Fact]
    public void RecoverySkillHealsEveryTenSecondsWithZcRecovery()
    {
        var (env, p, client) = Setup();
        p.Skills[SkillIds.SM_RECOVERY] = 10;
        var v = NaturalHeal.Values(p);
        Assert.Equal(10 * 5 + 10 * p.Status.MaxHp / 500, v.SkillHp);
        Tick(env, 100_000);
        Tick(env, 100_500);
        client.Clear();
        for (var t = 101_000; t <= 110_500; t += 500) Tick(env, t);
        Assert.Contains(client.Of<ZcRecovery>(), r => r.Type == Sp.Hp && r.Amount == Math.Min(v.SkillHp, p.Character.MaxHp - 10 - v.Hp));
    }
}
