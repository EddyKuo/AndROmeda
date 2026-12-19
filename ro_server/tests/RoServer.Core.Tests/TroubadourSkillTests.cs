using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Troubadour / Trouvere skills (Skills/TroubadourSkills.cs).</summary>
public sealed class TroubadourSkillTests
{
    private const short JobTroubadour = 4263, JobTrouvere = 4264;

    private static BattleUnit Side(Unit u, int con = 0, int spl = 0, int race = 0) =>
        new(u, BlType.Pc, new StatusData { Con = con, Spl = spl, Race = race }, 99, race, 0, 1, 1);

    private static Player Singer(SkillEnv env, int x, int y, short job = JobTroubadour)
    {
        var p = env.AddPlayer(x, y, out _, job: job, baseLv: 99, dex: 99);
        p.Character.Sex = job == JobTrouvere ? "F" : "M";
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['A', 'C', '_', ..] or ['B', 'A', '_', ..] or ['D', 'C', '_', ..]
                     or ['M', 'I', '_', ..] or ['W', 'A', '_', ..] or ['W', 'M', '_', ..] or ['T', 'R', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    [Theory]
    [InlineData(TroubadourSkills.TR_ROSEBLOSSOM, 5, 200 + 10000)]
    [InlineData(TroubadourSkills.TR_ROSEBLOSSOM_ATK, 5, 550 + 19250)]
    [InlineData(TroubadourSkills.TR_RHYTHMSHOOTING, 5, 550 + 4750)]
    [InlineData(TroubadourSkills.TR_METALIC_FURY, 5, 19250)]
    [InlineData(TroubadourSkills.TR_RHYTHMICAL_WAVE, 5, 250 + 18250 + 500)] // + 5 * SPL
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(mob, spl: 100), Side(mob), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void SoundBlendStageMannerAndMysticSymphony()
    {
        var env = new SkillEnv();
        var p = Singer(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, MinstrelSc.SoundBlend, 100, 1, 60_000));
        var r = 100;
        SkillImpls.Get(TroubadourSkills.TR_RHYTHMSHOOTING)!.CalculateSkillRatio(Side(p, con: 100), Side(mob), 5, ref r, 0);
        Assert.Equal(550 + 4750 + 500 + 300 + 500 + 200, r); // Stage Manner 5 * CON, Sound Blend 300 + 100 * lv + 2 * CON
        r = 100;
        SkillImpls.Get(TroubadourSkills.TR_METALIC_FURY)!.CalculateSkillRatio(Side(p, spl: 100), Side(mob), 1, ref r, 0);
        Assert.Equal(3850 + 800 + 2 * 5 * 100, r);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, TroubadourSc.MysticSymphony, 100, 1, 60_000));
        r = 100;
        SkillImpls.Get(TroubadourSkills.TR_ROSEBLOSSOM)!.CalculateSkillRatio(Side(p), Side(mob, race: 7), 1, ref r, 0);
        Assert.Equal((200 + 2000 + 200) * 2 * 3 / 2, r); // doubled, + 50 % on demi-humans
    }

    [Fact]
    public void RoseBlossomBloomsWhenItRunsOut()
    {
        var env = new SkillEnv();
        var p = Singer(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        var hp = mob.Hp;
        env.Run(() => SkillImpls.Get(TroubadourSkills.TR_ROSEBLOSSOM)!.ApplyAdditionalEffects(env.Map, p, mob, 1, env.Clock.NowMs, 0, DamageLevel.Def));
        var e = mob.Sc.Get(TroubadourSc.RoseBlossom)!;
        Assert.Equal((1, TroubadourSkills.TR_ROSEBLOSSOM_ATK, p.Id), (e.Val1, e.Val2, e.Val3));
        env.Advance(UnitSkill.Time(env.Map, TroubadourSkills.TR_ROSEBLOSSOM, 1) + 1000); // the hit lands after the attack motion
        Assert.False(mob.Sc.Has(TroubadourSc.RoseBlossom));
        Assert.True(mob.Hp < hp);
    }

    [Fact]
    public void SongsChangeTraitStatsAndDoubleWithAPartner()
    {
        var env = new SkillEnv();
        var p = Singer(env, 10, 10);
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        var (patk, smatk, res) = (p.Status.Patk, p.Status.Smatk, p.Status.Res);
        env.Run(() => SkillImpls.Get(TroubadourSkills.TR_PRON_MARCH)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(patk + 15, p.Status.Patk); // 3 * 5, no partner
        // a Trouvere of the other sex in the party doubles it
        var w = Singer(env, 12, 10, JobTrouvere);
        p.Character.PartyId = w.Character.PartyId = 3;
        env.Run(() => SkillImpls.Get(TroubadourSkills.TR_JAWAII_SERENADE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(TroubadourSkills.TR_JAWAII_SERENADE, p.SkillState.SkillIdSong);
        Assert.Equal(smatk + 30, p.Status.Smatk);
        Assert.Equal(30, w.Sc.Get(TroubadourSc.JawaiiSerenade)!.Val2);
        Assert.Equal(25, TroubadourSkills.Haste(p.Sc));
        env.Run(() => SkillImpls.Get(TroubadourSkills.TR_MUSICAL_INTERLUDE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(res + 60, p.Status.Res); // (5 + 5 * 5) * 2
        // the enemy songs lower RES / MRES
        var foe = Singer(env, 11, 11);
        foe.Character.PartyId = 9;
        env.Run(() => foe.Status = env.Data.Status.Calc(foe));
        var (fres, fmres) = (foe.Status.Res, foe.Status.Mres);
        env.Run(() => StatusChange.ScStart4(env.Map, p, foe, TroubadourSc.AinRhapsody, 100, 1, 0, 2, 0, 10_000));
        env.Run(() => StatusChange.ScStart4(env.Map, p, foe, TroubadourSc.GefNocturn, 100, 1, 0, 0, 0, 10_000));
        Assert.Equal(Math.Max(0, fres - 20), foe.Status.Res);
        Assert.Equal(Math.Max(0, fmres - 10), foe.Status.Mres);
    }

    [Fact]
    public void RetrospectionRecastsTheLastSongForLessSp()
    {
        var env = new SkillEnv();
        var p = Singer(env, 10, 10);
        var retro = SkillImpls.Get(TroubadourSkills.TR_RETROSPECTION)!;
        Assert.False(env.Run(() => retro.CheckCastBegin(env.Map, p, 1))); // no song yet
        env.Run(() => SkillImpls.Get(TroubadourSkills.TR_GEF_NOCTURN)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        Assert.Equal((TroubadourSkills.TR_GEF_NOCTURN, 3), (p.SkillState.SkillIdSong, p.SkillState.SkillLvSong));
        Assert.True(env.Run(() => retro.CheckCastBegin(env.Map, p, 1)));
        Assert.Equal(TroubadourSkills.TR_RETROSPECTION, p.SkillState.SkillIdOld);
        var s = env.Data.Skills.Get(TroubadourSkills.TR_GEF_NOCTURN)!;
        Assert.Equal(70, BardSkills.AdjustSp(p, s, 100, baseSp: true)); // skill.cpp:9773-9774
    }

    [Fact]
    public void KvasirSonataSkipsTheChorusPartner()
    {
        var env = new SkillEnv();
        var p = Singer(env, 10, 10);
        var mana = env.Data.Skills.Get(MinstrelSkills.WM_SONG_OF_MANA)!;
        Assert.False(env.Run(() => BardSkills.CheckEnsemble(env.Map, p, mana))); // a chorus needs a partner
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, TroubadourSc.KvasirSonata, 100, 1, 60_000));
        Assert.True(env.Run(() => BardSkills.CheckEnsemble(env.Map, p, mana)));
        Assert.True(TroubadourSkills.ArrowElement(TroubadourSkills.TR_METALIC_FURY));
    }
}
