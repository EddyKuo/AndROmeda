// gm49: the "send to self" copies of a disguised player (-id) at the packet sites gm48 left out, rathena src/map/clif.cpp
// (commit 1c33058): clif_fixpos 2204-2218, clif_changelook 4101-4103, clif_changeoption2 4436-4462, clif_skillcasting
// 5958-5964, clif_skill_damage 6084-6102, clif_skill_nodamage 6175-6189, clif_skill_poseffect 6207-6215, clif_resurrection
// 6854-6866, clif_pvpset 6938-6939, clif_specialeffect 9717-9720, clif_slide 10111-10115; pc_jobchange's undisguise
// (pc.cpp:10993-10996), status_damage's stop (status.cpp:1674-1676).
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class DisguiseCopyTests
{
    private readonly RewardEnv _env = new(TestData.Battle);
    private readonly Player _a, _b;
    private readonly FakeClient _ca, _cb;
    private readonly uint _self;

    public DisguiseCopyTests()
    {
        _a = _env.AddPlayer(30, 30, out _ca);
        _b = _env.AddPlayer(31, 30, out _cb);
        _env.Run(() => Disguise.Set(_env.Map, _a, 1002, _env.Data)); // Poring
        _ca.Clear();
        _cb.Clear();
        _self = unchecked((uint)-_a.Id);
    }

    [Fact]
    public void CastingGoesToTheOthersAndTheCopyToTheCaster()
    {
        _env.Run(() => UnitSkill.Casting(_env.Map, _a, null, 30, 30, 28, 1, 0, 1000));
        Assert.Equal((uint)_a.Id, _cb.Of<ZcUseskillAck>().Single().SrcId);
        Assert.Equal(_self, _ca.Of<ZcUseskillAck>().Single().SrcId);
    }

    [Fact]
    public void SkillDamageOnAndByADisguisedPlayer()
    {
        _env.Run(() => UnitSkill.Damage(_env.Map, _b, _a, 0, 100, 100, 50, 1, 5, 1, DamageType.Single));
        Assert.Equal((uint)_a.Id, _cb.Of<ZcNotifySkill>().Single().TargetId);
        Assert.Equal(_self, _ca.Of<ZcNotifySkill>().Single().TargetId);
        _ca.Clear();
        _cb.Clear();
        _env.Run(() => UnitSkill.Damage(_env.Map, _a, _b, 0, 100, 100, 50, 1, 5, 1, DamageType.Single));
        var seen = _cb.Of<ZcNotifySkill>().ToList();
        Assert.Equal(((uint)_a.Id, 50), (seen[0].Aid, seen[0].Damage));
        // the caster is in the area: the packet itself, then its copy with -1 for the damage
        var mine = _ca.Of<ZcNotifySkill>().ToList();
        Assert.Equal(new[] { ((uint)_a.Id, 50), (_self, -1) }, mine.Select(x => (x.Aid, x.Damage)).ToArray());
        Assert.Equal((uint)_b.Id, mine[1].TargetId);
    }

    [Fact]
    public void NoDamageOnItselfGivesTwoCopies()
    {
        _env.Run(() => UnitSkill.NoDamage(_env.Map, _a, _a, 29, 1));
        Assert.Equal(((uint)_a.Id, (uint)_a.Id), (_cb.Of<ZcUseSkill>().Single().SrcAid, _cb.Of<ZcUseSkill>().Single().TargetAid));
        Assert.Equal(new[] { ((uint)_a.Id, _self), (_self, (uint)_a.Id) }, _ca.Of<ZcUseSkill>().Select(x => (x.SrcAid, x.TargetAid)).ToArray());
    }

    [Fact]
    public void PosEffectAndSpecialEffect()
    {
        _env.Run(() => UnitSkill.PosEffect(_env.Map, _a, 12, 1, 31, 31, 0));
        Assert.Equal(_self, _ca.Of<ZcNotifyGroundskill>().Single().Aid);
        Assert.Equal((uint)_a.Id, _cb.Of<ZcNotifyGroundskill>().Single().Aid);
        _env.Run(() => Disguise.SpecialEffect(_env.Map, _a, 438));
        Assert.Equal(new[] { (uint)_a.Id, _self }, _ca.Of<ZcNotifyEffect2>().Select(x => x.Aid).ToArray());
        Assert.Equal((uint)_a.Id, _cb.Of<ZcNotifyEffect2>().Single().Aid);
    }

    [Fact]
    public void BlownSendsTheSlideAndTheFixPosTwice()
    {
        _env.Run(() => Knockback.Blown(_env.Map, _a));
        Assert.Equal(new[] { (uint)_a.Id, _self }, _ca.Of<ZcHighjump>().Select(x => x.Aid).ToArray());
        Assert.Equal(new[] { (uint)_a.Id, _self }, _ca.Of<ZcStopmove>().Select(x => x.Aid).ToArray());
        Assert.Equal((uint)_a.Id, _cb.Of<ZcStopmove>().Single().Aid);
    }

    [Fact]
    public void ChangeLookGoesToTheCopy()
    {
        _env.Run(() => PlayerLook.Send(_a, _env.Data, PlayerLook.LookHair, 3));
        Assert.Equal(_self, _ca.Of<ZcSpriteChange2>().Single().Aid);
        Assert.Equal((uint)_a.Id, _cb.Of<ZcSpriteChange2>().Single().Aid);
    }

    [Fact]
    public void ResurrectionSpawnsTheDisguiseAgain()
    {
        _env.Run(() => Combat.Resurrection(_env.Map, _a));
        Assert.Equal((uint)_a.Id, _ca.Of<ZcResurrection>().Single().Gid);
        Assert.Equal(_self, _ca.Of<ZcNotifyNewentry>().Single().Aid);
        Assert.Equal(((uint)_a.Id, (short)1002), (_cb.Of<ZcNotifyNewentry>().Single().Aid, _cb.Of<ZcNotifyNewentry>().Single().Job));
    }

    [Fact]
    public void PvpRankingOfADisguisedPlayerStaysWithIt()
    {
        _env.Run(() => Pvp.PvpSet(_env.Map, _a, 1, 2, 0));
        Assert.Single(_ca.Of<ZcNotifyRanking>());
        Assert.Empty(_cb.Of<ZcNotifyRanking>());
    }

    [Fact]
    public void ChangeOption2GivesTheCopyAndTheInvisibleSelf()
    {
        _env.Run(() => Status.StatusChange.ChangeOption2(_env.Map, _a));
        Assert.Equal((uint)_a.Id, _cb.Of<ZcNpcShowefstUpdate>().Single().Gid);
        Assert.Equal(new[] { (_self, 0u), ((uint)_a.Id, 0x40u) }, _ca.Of<ZcNpcShowefstUpdate>().Select(x => (x.Gid, x.EffectState)).ToArray());
    }

    [Fact]
    public void AJobChangeUndisguises()
    {
        _env.Run(() => SkillTree.JobChange(_env.Map, _a, _env.Data, 1, 0)); // Swordman
        Assert.Equal(0, _a.Disguise);
        Assert.Equal(_self, _ca.Of<ZcNotifyVanish>().First().Gid); // the copy goes away before the new look
        Assert.DoesNotContain(_ca.Of<ZcSpriteChange2>(), x => x.Aid == _self);
    }

    [Fact]
    public void DamageStopsADisguisedPlayersWalk()
    {
        _env.Run(() => Assert.True(_env.Map.WalkTo(_a, 40, 30)));
        _env.Advance(200);
        _ca.Clear();
        _env.Run(() => Combat.StatusDamage(_env.Map, _b, _a, 1, 0));
        Assert.False(_a.IsWalking);
        Assert.Equal(new[] { (uint)_a.Id, _self }, _ca.Of<ZcStopmove>().Select(x => x.Aid).ToArray());
    }

    [Fact]
    public void SkillScaleOfAShowScaleSkillAndItsCopy()
    {
        // macro50: clif_skillcasting -> clif_skill_scale for INF2_SHOWSCALE (clif.cpp:5889-5911, 5966-5968)
        var env = new SkillEnv();
        var a = env.AddPlayer(10, 10, out var ca);
        env.AddPlayer(11, 10, out var cb);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        ca.Clear();
        cb.Clear();
        env.Run(() => UnitSkill.Casting(env.Map, a, null, 12, 12, 653, 3, 0, 2000)); // ShowScale: true
        var seen = cb.Of<ZcSkillScale>().Single();
        Assert.Equal(((uint)a.Id, (short)653, (short)3, (short)10, (short)10, 2000u), (seen.Aid, seen.SkillId, seen.SkillLv, seen.X, seen.Y, seen.Casttime));
        Assert.Equal(unchecked((uint)-a.Id), ca.Of<ZcSkillScale>().Single().Aid);
        // not a ShowScale skill: no scale
        cb.Clear();
        env.Run(() => UnitSkill.Casting(env.Map, a, null, 12, 12, 83, 1, 0, 2000)); // WZ_METEOR
        Assert.Empty(cb.Of<ZcSkillScale>());
    }

    [Fact]
    public void DamageHealSendsTheValueEffectsAndTheCopy()
    {
        // battle_status_block_damage SC_DAMAGE_HEAL (battle.cpp:1638-1652): clif_specialeffect_value EF_HEAL for a weapon
        // hit, 1143 otherwise, then EF_GREEN_NUMBER; a disguised target gets each with its -id (clif.cpp:9739-9754)
        var env = new SkillEnv();
        var a = env.AddPlayer(10, 10, out var ca);
        env.AddPlayer(11, 10, out var cb);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        env.Run(() => StatusChange.ScStart1(env.Map, a, a, Skills.NpcSc.DamageHeal, 10000, 1, 60000));
        ca.Clear();
        cb.Clear();
        long damage = 50;
        Assert.True(env.Run(() => Skills.NpcStatusSkills.DamageHeal(a, Primitives.BattleFlags.BfWeapon, ref damage)));
        Assert.Equal(new[] { (312, 50), (657, 50) }, cb.Of<ZcNotifyEffect3>().Select(x => (x.EffectId, x.Num)).ToArray());
        Assert.Equal(new[] { (uint)a.Id, unchecked((uint)-a.Id), (uint)a.Id, unchecked((uint)-a.Id) }, ca.Of<ZcNotifyEffect3>().Select(x => x.Id).ToArray());
    }

    [Fact]
    public void FlyingShowsTheStarGladiatorSpriteUnlessDisguised()
    {
        // macro50: pc_setoption (pc.cpp:11231-11252): OPTION_FLYING on sends LOOK_BASE JOB_STAR_GLADIATOR2, off the class
        // again (the mounted sprite for a rider, status_set_viewdata); nothing while disguised
        var env = new SkillEnv();
        var a = env.AddPlayer(10, 10, out var ca, job: 4047);
        env.AddPlayer(11, 10, out var cb);
        env.Run(() => ScriptUnits.SetOption(a, env.Data, Primitives.UnitOption.OptionFlying));
        Assert.Equal(4048u, cb.Of<ZcSpriteChange2>().Single(x => x.Type == 0).Val);
        Assert.Single(ca.Of<ZcSkillinfoList>());
        cb.Clear();
        env.Run(() => ScriptUnits.SetOption(a, env.Data, 0));
        Assert.Equal(4047u, cb.Of<ZcSpriteChange2>().Single(x => x.Type == 0).Val);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        cb.Clear();
        env.Run(() => ScriptUnits.SetOption(a, env.Data, Primitives.UnitOption.OptionFlying));
        Assert.Empty(cb.Of<ZcSpriteChange2>());
    }
}
