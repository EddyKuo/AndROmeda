// Sitting and standing (Units/Sitting.cs) and what depends on it: walking, skills, regen, Gangster's Paradise.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SittingTests
{
    private static Player Sitter(SkillEnv env, int x, int y, out FakeClient client, short job = 1)
    {
        var p = env.AddPlayer(x, y, out client, job: job, baseLv: 50);
        p.Skills[SkillIds.NV_BASIC] = 9;
        p.SkillState.Tree.Add(SkillIds.NV_BASIC);
        return p;
    }

    [Fact]
    public void SitAndStandAreShownToTheArea()
    {
        var env = new SkillEnv();
        var p = Sitter(env, 10, 10, out var client);
        env.AddPlayer(12, 10, out var watcher);
        env.Run(() => Combat.ActionRequest(env.Map, p, (byte)DamageType.SitDown, 0));
        Assert.True(Sitting.IsSitting(p));
        Assert.Contains(watcher.Of<ZcNotifyAct>(), a => a.SrcId == p.Id && a.Type == (byte)DamageType.SitDown);
        Assert.Contains(client.Of<ZcMsgStateChange3>(), s => s.Index == Sitting.EfstSit);
        var idle = (ZcNotifyStandentry)p.AppearPacket(env.Clock.NowMs, false);
        Assert.Equal(2, idle.State); // vd.dead_sit
        env.Run(() => Combat.ActionRequest(env.Map, p, (byte)DamageType.StandUp, 0));
        Assert.False(Sitting.IsSitting(p));
        Assert.Contains(watcher.Of<ZcNotifyAct>(), a => a.SrcId == p.Id && a.Type == (byte)DamageType.StandUp);
    }

    [Fact]
    public void BasicSkillLevelThreeIsNeeded()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        env.Run(() => Combat.ActionRequest(env.Map, p, (byte)DamageType.SitDown, 0));
        Assert.False(Sitting.IsSitting(p));
        Assert.NotEmpty(client.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void ASittingPlayerCannotWalkOrUseSkillsAndStandsWhenHit()
    {
        var env = new SkillEnv();
        var p = Sitter(env, 10, 10, out _, job: 4);
        p.Skills[SkillIds.AL_HEAL] = 10;
        p.SkillState.Tree.Add(SkillIds.AL_HEAL);
        env.Run(() => Combat.ActionRequest(env.Map, p, (byte)DamageType.SitDown, 0));
        Assert.False(env.Run(() => env.Map.WalkTo(p, 15, 10)));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 1, p.Id)));
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => Combat.StatusDamage(env.Map, mob, p, 1, 0));
        Assert.False(Sitting.IsSitting(p));
        Assert.True(env.Run(() => env.Map.WalkTo(p, 15, 10)));
    }

    [Fact]
    public void SittingHalvesTheRegenIntervalAndAddsSpiritsRecovery()
    {
        var env = new SkillEnv();
        var p = Sitter(env, 10, 10, out _, job: 15); // Monk
        p.Skills[SkillIds.MO_SPIRITSRECOVERY] = 5;
        p.SkillState.Tree.Add(SkillIds.MO_SPIRITSRECOVERY);
        p.Status = env.Data.Status.Calc(p);
        var (hp, sp) = NaturalHeal.SitValues(p);
        Assert.Equal(5 * 4 + 5 * p.Status.MaxHp / 500, hp);
        Assert.Equal(5 * 2 + 5 * p.Status.MaxSp / 500, sp);

        p.Character.Hp = 1;
        p.Character.Sp = 1;
        var now = env.Clock.NowMs;
        env.Run(() => NaturalHeal.Heal(env.Map, env.Data, p, now, 500)); // starts the ticks
        env.Run(() => Combat.ActionRequest(env.Map, p, (byte)DamageType.SitDown, 0));
        // 3000 ms: a standing player waits 6000 for HP; sitting halves it
        env.Run(() => NaturalHeal.Heal(env.Map, env.Data, p, now + 3000, 3000));
        Assert.True(p.Character.Hp > 1);
        // 10 s of sitting skill regen
        var before = p.Character.Hp;
        for (var t = 1; t <= 20; t++) env.Run(() => NaturalHeal.Heal(env.Map, env.Data, p, now + 3000 + t * 500, 500));
        Assert.True(p.Character.Hp - before >= hp);
    }

    [Fact]
    public void TwoSittingRoguesAreLeftAloneByMonsters()
    {
        var env = new SkillEnv();
        var a = Sitter(env, 10, 10, out _, job: 17);
        var b = Sitter(env, 11, 10, out _, job: 17);
        foreach (var r in new[] { a, b })
        {
            r.Skills[SkillIds.RG_GANGSTER] = 1;
            r.SkillState.Tree.Add(SkillIds.RG_GANGSTER);
        }
        var mob = env.AddMob("PORING", 14, 10);
        env.Run(() => Combat.ActionRequest(env.Map, a, (byte)DamageType.SitDown, 0));
        env.Run(() => Combat.ActionRequest(env.Map, b, (byte)DamageType.SitDown, 0));
        Assert.True(RogueSkills.Protected(mob, a));
        env.Run(() => Combat.ActionRequest(env.Map, b, (byte)DamageType.StandUp, 0));
        Assert.False(RogueSkills.Protected(mob, a));
    }
}
