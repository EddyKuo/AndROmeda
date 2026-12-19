// CR_DEVOTION (Skills/Devotion.cs): the link, the redirected damage, the shared guard statuses and the end of the link.
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class DevotionTests
{
    private static (SkillEnv Env, Player Crusader, Player Ally, FakeClient Client) Setup()
    {
        var env = new SkillEnv();
        var c = env.AddPlayer(10, 10, out var client, job: 14, baseLv: 60);
        c.Skills[SkillIds.CR_DEVOTION] = 5;
        c.SkillState.Tree.Add(SkillIds.CR_DEVOTION);
        c.Character.Hp = c.Character.MaxHp = 50_000;
        var ally = env.AddPlayer(12, 10, out _, job: 4, baseLv: 55);
        ally.Character.Hp = ally.Character.MaxHp = 5_000;
        return (env, c, ally, client);
    }

    [Fact]
    public void TheCrusaderTakesTheHitsOfTheDevoted()
    {
        var (env, c, ally, client) = Setup();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, c, ally, SkillIds.CR_DEVOTION, 5, env.Clock.NowMs, 0));
        Assert.Equal(c.Id, ally.Sc.Get(Devotion.Sc)!.Val1);
        Assert.Equal(ally.Id, c.SkillState.Devotion[0]);
        Assert.Contains(client.Of<ZcDevotionlist>(), l => l.Target0 == ally.Id);
        var mob = env.AddMob("PORING", 13, 10);
        var (allyHp, cHp) = (ally.Character.Hp, c.Character.Hp); // status_calc after the status start caps HP
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, mob, mob, ally, SkillIds.MG_FIREBOLT, 10, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.Equal(allyHp, ally.Character.Hp);
        Assert.True(c.Character.Hp < cHp || c.IsDead);
    }

    [Fact]
    public void OnlyPlayersWithinTheLevelGapAndNoCrusaders()
    {
        var (env, c, _, _) = Setup();
        var low = env.AddPlayer(11, 11, out _, job: 1, baseLv: 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, c, low, SkillIds.CR_DEVOTION, 5, env.Clock.NowMs, 0));
        Assert.False(low.Sc.Has(Devotion.Sc));
        var other = env.AddPlayer(11, 9, out _, job: 14, baseLv: 60);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, c, other, SkillIds.CR_DEVOTION, 5, env.Clock.NowMs, 0));
        Assert.False(other.Sc.Has(Devotion.Sc));
        var mob = env.AddMob("PORING", 13, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, c, mob, SkillIds.CR_DEVOTION, 5, env.Clock.NowMs, 0));
        Assert.False(mob.Sc.Has(Devotion.Sc));
    }

    [Fact]
    public void GuardStatusesArePassedOnAndTheLinkEndsWithTheCrusader()
    {
        var (env, c, ally, client) = Setup();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, c, ally, SkillIds.CR_DEVOTION, 5, env.Clock.NowMs, 0));
        env.Run(() => StatusChange.Start(env.Map, c, c, Sc.AutoGuard, 10000, 10, 0, 0, 0, 60_000));
        Assert.True(ally.Sc.Has(Sc.AutoGuard));
        env.Run(() => StatusChange.End(env.Map, c, Sc.AutoGuard));
        Assert.False(ally.Sc.Has(Sc.AutoGuard));
        env.Run(() => Combat.PcDead(env.Map, c, null));
        Assert.False(ally.Sc.Has(Devotion.Sc));
        Assert.Equal(0, c.SkillState.Devotion[0]);
    }

    [Fact]
    public void OutOfRangeBreaksTheLink()
    {
        var (env, c, ally, _) = Setup();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, c, ally, SkillIds.CR_DEVOTION, 1, env.Clock.NowMs, 0));
        var range = ally.Sc.Get(Devotion.Sc)!.Val3;
        var cHp = c.Character.Hp;
        env.Run(() => Knockback.MovePos(env.Map, ally, 10 + range + 3, 10, false, false));
        var mob = env.AddMob("PORING", ally.X + 1, 10);
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, mob, mob, ally, SkillIds.MG_FIREBOLT, 10, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.False(ally.Sc.Has(Devotion.Sc));
        Assert.Equal(cHp, c.Character.Hp);
    }
}
