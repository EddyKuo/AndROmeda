using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>ZC_SKILLMSG (clif_gospel_info), Gospel's SC_INCMSPRATE / SC_SCRESIST and Berserk's heal block.</summary>
public sealed class GospelSkillMsgTests
{
    private static Player Trans(SkillEnv env, int x, int y, short job, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: job, baseLv: 99);
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        return p;
    }

    [Fact]
    public void SkillMsgGoesToThePlayerOnly()
    {
        var env = new SkillEnv();
        var p = Trans(env, 10, 10, 4015, out var client);
        env.Run(() => PaladinSkills.SkillMsg(p, 0x18));
        Assert.Equal(0x18u, Assert.Single(client.Of<ZcSkillmsg>()).MsgId);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => PaladinSkills.SkillMsg(mob, 0x18)); // nothing to send to
        Assert.Single(client.Of<ZcSkillmsg>());
        Assert.Equal(new byte[] { 0x15, 0x02, 0x28, 0, 0, 0 }, new ZcSkillmsg { MsgId = 0x28 }.Encode());
    }

    [Fact]
    public void IncMspRateDoublesMaxSp()
    {
        var env = new SkillEnv();
        var p = Trans(env, 10, 10, 4015, out _);
        var before = p.Status.MaxSp;
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, p, p, PaladinSc.IncMspRate, 100, 100, 60_000)));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.Equal(before * 2, p.Status.MaxSp);
    }

    [Fact]
    public void ScResistBlocksStatuses()
    {
        var env = new SkillEnv();
        var p = Trans(env, 10, 10, 4015, out _);
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, p, p, PaladinSc.ScResist, 100, 100, 60_000)));
        Assert.Equal(10000, PaladinSkills.ScResistScDef(p.Sc, Sc.Stun));
        for (var i = 0; i < 20; i++)
            Assert.False(env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Stun, 100, 1, 5000)));
    }

    [Fact]
    public void BerserkBlocksHealsWithoutFlagOne()
    {
        var env = new SkillEnv();
        var p = Trans(env, 10, 10, 4008, out _);
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, p, p, LordKnightSc.Berserk, 100, 1, 60_000)));
        p.Character.Hp = 1000;
        Assert.Equal(0, env.Run(() => SkillHelpers.Heal(env.Map, p, 500, 0)));
        Assert.Equal(1000, p.Character.Hp);
        Assert.Equal(500, env.Run(() => PlayerCommands.Heal(env.Map, p, 500, 0, 1))); // items, regen, percent heals
        Assert.Equal(1500, p.Character.Hp);
    }

    [Fact]
    public void FullStripOnAFullyProtectedTargetSendsMessage0x28()
    {
        var env = new SkillEnv();
        var p = Trans(env, 10, 10, 4018, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        foreach (var t in new[] { StripSc.CpWeapon, StripSc.CpHelm, StripSc.CpArmor, StripSc.CpShield })
            Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, p, mob, t, 100, 5, 60_000)));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, StalkerSkills.ST_FULLSTRIP, 5, env.Clock.NowMs, 0));
        Assert.Equal(0x28u, Assert.Single(client.Of<ZcSkillmsg>()).MsgId);
        Assert.False(mob.Sc.Has(StripSc.StripWeapon));
    }
}
