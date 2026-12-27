using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Monk skills (Skills/MonkSkills.cs): spirit spheres, combos, Blade Stop, Asura Strike.</summary>
public sealed class MonkSkillTests
{
    internal static Player Monk(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 15 /* JOB_MONK */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("AL_", StringComparison.Ordinal) || s.Name.StartsWith("MO_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(5, SkillTree.Check(p, SkillIds.MO_CALLSPIRITS));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    private static void Spheres(SkillEnv env, Player p, int n) =>
        env.Run(() => { for (var i = 0; i < n; i++) SpiritBalls.Add(env.Map, p, 600_000, 5); });

    [Fact]
    public void SummonSpiritSphereAddsSpheresThatExpire()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.MO_CALLSPIRITS, 3)));
            env.Advance(2000);
        }
        Assert.Equal(3, p.SkillState.SpiritBall);
        Assert.Equal(3, client.Of<ZcSpirits>().Last().Num);
        // level 3 holds 3 spheres at most
        client.Clear();
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.MO_CALLSPIRITS, 3)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.MO_CALLSPIRITS);
        env.Advance(600_000); // skill_get_time is 600 s
        Assert.Equal(0, p.SkillState.SpiritBall);
        Assert.Equal(0, client.Of<ZcSpirits>().Last().Num);
    }

    [Fact]
    public void AddingPastTheMaximumDropsTheOldestSphere()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out _);
        env.Run(() => SpiritBalls.Add(env.Map, p, 1000, 2));
        env.Run(() => SpiritBalls.Add(env.Map, p, 5000, 2));
        env.Run(() => SpiritBalls.Add(env.Map, p, 5000, 2));
        Assert.Equal(2, p.SkillState.SpiritBall);
        env.Advance(1500); // the 1 s sphere was the one dropped
        Assert.Equal(2, p.SkillState.SpiritBall);
        env.Advance(4000);
        Assert.Equal(0, p.SkillState.SpiritBall);
    }

    [Fact]
    public void SpheresAreNeededAndUsedAndAddAttack()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 12, 10);
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MO_FINGEROFFENSIVE, 5)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.Cause == (byte)SkillFail.Spirits);
        Spheres(env, p, 3);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MO_FINGEROFFENSIVE, 5)));
        Assert.Equal(1, p.SkillState.SpiritBallOld); // Renewal: one sphere whatever the level
        env.Advance(5000);
        Assert.Equal(2, p.SkillState.SpiritBall);
        Assert.Contains(client.Of<ZcNotifySkill>(), d => d.SkillId == SkillIds.MO_FINGEROFFENSIVE);
        Assert.Equal(9, MonkSkills.SphereDamage(p, SkillIds.MO_FINGEROFFENSIVE, 1)); // (used + left) x 3
        Spheres(env, p, 2);
        Assert.Equal(12, MonkSkills.SphereDamage(p, 0, 1));
    }

    [Fact]
    public void TripleAttackOpensTheChainComboWindow()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        // Chain Combo outside a combo fails quietly
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MO_CHAINCOMBO, 5)));
        env.Run(() => Combat.UnitAttack(env.Map, p, mob.Id, 1));
        for (var i = 0; i < 40 && !p.Sc.Has(MonkSc.Combo); i++)
        {
            env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Clock.NowMs));
            if (!p.Sc.Has(MonkSc.Combo)) env.Advance(1000);
        }
        var combo = p.Sc.Get(MonkSc.Combo)!;
        Assert.Equal(SkillIds.MO_TRIPLEATTACK, combo.Val1);
        Assert.Contains(client.Of<ZcNotifySkill>(), d => d.SkillId == SkillIds.MO_TRIPLEATTACK);
        Assert.Contains(client.Of<ZcCombodelay>(), d => d.Aid == (uint)p.Id);
        // the chain goes to the unit being attacked, with the self id the client sends
        env.Advance(Math.Max(0, p.CanActTick - env.Clock.NowMs));
        Spheres(env, p, 5);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.MO_CHAINCOMBO, 5, p.Id)));
        env.Advance(10);
        Assert.Contains(client.Of<ZcNotifySkill>(), d => d.SkillId == SkillIds.MO_CHAINCOMBO && d.TargetId == mob.Id);
        Assert.Equal(SkillIds.MO_CHAINCOMBO, p.Sc.Get(MonkSc.Combo)?.Val1);
    }

    [Fact]
    public void ComboFinishShowsAsuraAsASelfSkillWithFury()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        Spheres(env, p, 5);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MonkSc.ExplosionSpirits, 100, 5, 180_000));
        env.Run(() => Combo.Run(env.Map, p, p, mob, SkillIds.MO_COMBOFINISH, 5, env.Clock.NowMs));
        Assert.Equal(SkillIds.MO_COMBOFINISH, p.Sc.Get(MonkSc.Combo)?.Val1);
        Assert.Contains(client.Of<ZcSkillinfoUpdate2>(), u => u.SkillId == SkillIds.MO_EXTREMITYFIST && u.Inf == 4);
        env.Run(() => StatusChange.End(env.Map, p, MonkSc.Combo));
        Assert.Contains(client.Of<ZcSkillinfoUpdate2>(), u => u.SkillId == SkillIds.MO_EXTREMITYFIST && u.Inf == 1);
    }

    [Fact]
    public void AsuraStrikeTakesAllSpAndSpheres()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 12, 10);
        Spheres(env, p, 5);
        // without Critical Explosion (Require Status) it fails
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MO_EXTREMITYFIST, 5)));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.MO_EXPLOSIONSPIRITS, 5, env.Clock.NowMs, 0));
        Assert.Equal(200, p.Sc.Get(MonkSc.ExplosionSpirits)!.Val2);
        Spheres(env, p, 5);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MO_EXTREMITYFIST, 5)));
        env.Advance(2500); // 2 s fixed cast; SC_EXTREMITYFIST lasts 3 s
        Assert.Equal(0, p.Character.Sp);
        Assert.Equal(0, p.SkillState.SpiritBall);
        Assert.Equal(5, p.SkillState.SpiritBallOld);
        Assert.True(p.Sc.Has(MonkSc.ExtremityFist));
        Assert.False(p.Sc.Has(MonkSc.ExplosionSpirits));
        Assert.Contains(client.Of<ZcNotifySkill>(), d => d.SkillId == SkillIds.MO_EXTREMITYFIST);
    }

    [Fact]
    public void AsuraRatioUsesSpAndDoublesWithMoreThanFiveSpheres()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out _);
        p.Character.Sp = 100;
        var impl = SkillImpls.Get(SkillIds.MO_EXTREMITYFIST)!;
        var side = Combat.Side(p);
        var r = 100;
        impl.CalculateSkillRatio(side, side, 5, ref r, 0);
        Assert.Equal(100 + 700 + 1000, r);
        r = 100;
        impl.CalculateSkillRatio(side, side, 5, ref r, 1);
        Assert.Equal(2 * 1800, r);
    }

    [Fact]
    public void BladeStopLocksTheAttackerAndTheMonk()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        Spheres(env, p, 1);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.MO_BLADESTOP, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(MonkSc.BladeStopWait));
        Assert.Equal(DamageLevel.Block, env.Run(() => Combat.BattleWeaponAttack(env.Map, mob, p, env.Clock.NowMs)));
        Assert.False(p.Sc.Has(MonkSc.BladeStopWait));
        Assert.Equal(mob.Id, p.Sc.Get(MonkSc.BladeStop)!.Val4);
        Assert.Equal(p.Id, mob.Sc.Get(MonkSc.BladeStop)!.Val4);
        Assert.Contains(client.Of<ZcBladestop>(), b => b.SrcId == p.Id && b.TargetId == mob.Id && b.Flag == 1);
        // level 5: Asura allowed, Triple Attack (a normal skill) not; Chain Combo needs no combo window
        Assert.True(MonkSkills.BladeStopAllows(p, SkillIds.MO_EXTREMITYFIST));
        Assert.False(MonkSkills.BladeStopAllows(p, SkillIds.AL_HEAL));
        Assert.True(MonkSkills.CheckCombo(p, SkillIds.MO_CHAINCOMBO));
        // Occult Impaction ends it for both
        Spheres(env, p, 1);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MO_INVESTIGATE, 5)));
        env.Advance(3000);
        Assert.False(p.Sc.Has(MonkSc.BladeStop));
        Assert.False(mob.Sc.Has(MonkSc.BladeStop));
        Assert.Contains(client.Of<ZcBladestop>(), b => b.Flag == 0);
    }

    [Fact]
    public void SteelBodyCutsDamageAndSlows()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out _);
        var aspd = p.Status.Amotion;
        Spheres(env, p, 5);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.MO_STEELBODY, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(MonkSc.SteelBody));
        Assert.Equal(200, p.Status.Speed);
        Assert.True(p.Status.Amotion > aspd);
        Assert.Equal(100, StatusDamage.Reduce(p, 0x01 | 0x10, 1000, 0));
        Assert.Equal(1, StatusDamage.Reduce(p, 0x02, 7, 0));
    }

    [Fact]
    public void SnapMovesAndBlocksAsura()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        Spheres(env, p, 1);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 14, 10, SkillIds.MO_BODYRELOCATION, 5, env.Clock.NowMs, 0));
        Assert.Equal((14, 10), (p.X, p.Y));
        Assert.Contains(client.Of<ZcFastmove>(), m => m.Aid == p.Id && m.X == 14);
        Assert.True(p.SkillState.Cooldowns[SkillIds.MO_EXTREMITYFIST] > env.Clock.NowMs);
    }

    [Fact]
    public void AbsorbSpiritSphereGivesSpPerSphere()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out _);
        p.Character.Sp = 100;
        Spheres(env, p, 4);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.MO_ABSORBSPIRITS, 1, env.Clock.NowMs, 0));
        Assert.Equal(0, p.SkillState.SpiritBall);
        Assert.Equal(128, p.Character.Sp); // 4 spheres x 7 SP (the cost is taken in skill_castend_id)
    }

    [Fact]
    public void DyingDropsTheSpheresAndDodgeAddsFlee()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out _);
        var flee = p.Status.Flee;
        env.Learn(p, SkillIds.MO_DODGE, 0);
        p.Status = env.Data.Status.Calc(p);
        Assert.Equal(15, flee - p.Status.Flee); // 10 * 3 / 2
        Spheres(env, p, 3);
        env.Run(() => StatusChange.OnDead(env.Map, p));
        Assert.Equal(0, p.SkillState.SpiritBall);
    }

    [Fact]
    public void SpheresFollowThePlayerToAnotherMap()
    {
        var env = new SkillEnv();
        var p = Monk(env, 10, 10, out var client);
        Spheres(env, p, 2);
        env.Run(() => env.Map.Remove(p, World.VanishType.OutOfSight));
        Assert.Equal(2, p.SkillState.SpiritBall);
        Assert.DoesNotContain(p, env.Run(() => env.Map.Units.ToList()));
        client.Clear();
        env.Run(() => env.Map.Add(p));
        Assert.Equal(2, p.SkillState.SpiritBall);
        Assert.Contains(client.Of<Protocol.ZcSpirits>(), z => z.Aid == (uint)p.Id && z.Num == 2); // the client forgot them with the map
        env.Advance(600_000);
        Assert.Equal(0, p.SkillState.SpiritBall);
    }
}
