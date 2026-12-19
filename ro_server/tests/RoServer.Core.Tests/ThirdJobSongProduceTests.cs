using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Minstrel / Wanderer songs (Skills/MinstrelSkills.cs) and the Genetic produce menus (Skills/GeneticSkills.cs,
/// Skills/ProduceMix.cs).</summary>
public sealed class ThirdJobSongProduceTests
{
    private const short JobMinstrel = 4068, JobGenetic = 4071;

    private static Player Job(SkillEnv env, short job, string prefix, out FakeClient c)
    {
        var p = env.AddPlayer(10, 10, out c, job: job, baseLv: 99, intStat: 50, dex: 50);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith(prefix)).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    [Fact]
    public void SongIdsMatchTheSkillDb()
    {
        var skills = SkillData_.Skills;
        Assert.Equal("WM_FRIGG_SONG", skills.Get(MinstrelSkills.WM_FRIGG_SONG)!.Name);
        Assert.Equal("WA_SWING_DANCE", skills.Get(MinstrelSkills.WA_SWING_DANCE)!.Name);
        Assert.Equal("WM_UNLIMITED_HUMMING_VOICE", skills.Get(MinstrelSkills.WM_UNLIMITED_HUMMING_VOICE)!.Name);
        Assert.Equal(MinstrelSc.SwingDance, skills.Get(MinstrelSkills.WA_SWING_DANCE)!.Sc);
        Assert.Equal(MinstrelSc.FriggSong, skills.Get(MinstrelSkills.WM_FRIGG_SONG)!.Sc);
        Assert.Equal("GN_CHANGEMATERIAL", skills.Get(GeneticSkills.GN_CHANGEMATERIAL)!.Name);
        Assert.Equal("GN_S_PHARMACY", skills.Get(GeneticSkills.GN_S_PHARMACY)!.Name);
    }

    [Fact]
    public void SwingDanceSpeedsTheSingerUp()
    {
        var env = new SkillEnv();
        var p = Job(env, JobMinstrel, "WM_", out _);
        p.Skills[MinstrelSkills.WA_SWING_DANCE] = 5;
        env.Run(() => SkillImpls.Get(MinstrelSkills.WA_SWING_DANCE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var e = p.Sc.Get(MinstrelSc.SwingDance);
        Assert.NotNull(e);
        Assert.Equal(3 * 5 + 10, e!.Val3); // 3 * lv + Lesson 10 (status.cpp:12052-12053)
        Assert.Equal(e.Val3, MinstrelSkills.Haste(p.Sc));
        Assert.Equal(e.Val3, MinstrelSkills.AspdBonus(p.Sc));
    }

    [Fact]
    public void HarmonizeLowersBothSides()
    {
        var env = new SkillEnv();
        var p = Job(env, JobMinstrel, "WM_", out _);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => SkillImpls.Get(MinstrelSkills.MI_HARMONIZE)!.CastEndNoDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.Equal(30, p.Sc.Get(MinstrelSc.Harmonize)?.Val2); // 5 + 5 * lv
        Assert.True(mob.Sc.Has(MinstrelSc.Harmonize));
    }

    [Fact]
    public void FriggsSongHealsEverySecond()
    {
        var env = new SkillEnv();
        var p = Job(env, JobMinstrel, "WM_", out _);
        p.Character.Hp = 100;
        env.Run(() => SkillImpls.Get(MinstrelSkills.WM_FRIGG_SONG)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(25, MinstrelSkills.MaxHpRate(p.Sc)); // 5 * lv
        env.Advance(1100);
        Assert.True(p.Character.Hp >= 100 + 180); // 80 + 20 * lv
    }

    [Fact]
    public void SaturdayNightFeverEndsInASitDown()
    {
        var env = new SkillEnv();
        var p = Job(env, JobMinstrel, "WM_", out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MinstrelSc.SaturdayNightFever, 10000, 1, 3000));
        Assert.True(p.Sc.Has(MinstrelSc.SaturdayNightFever));
        env.Run(() => StatusChange.End(env.Map, p, MinstrelSc.SaturdayNightFever));
        Assert.True(p.Sc.Has(MinstrelSc.SitdownForce));
        Assert.True(Sitting.IsSitting(p));
    }

    [Fact]
    public void DanceWithWugCutsFixedCast()
    {
        var env = new SkillEnv();
        var p = Job(env, JobMinstrel, "WM_", out _);
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, MinstrelSc.DanceWithWug, 10000, 5, 10, 60_000));
        Assert.Equal(70, MinstrelSkills.FixcastRate(p.Sc, 0)); // 20 + 10 * lv
        Assert.Equal(25, MinstrelSkills.AspdBonus(p.Sc));     // 5 * lv
    }

    [Fact]
    public void CartBoostHasteAndAtk()
    {
        var env = new SkillEnv();
        var p = Job(env, JobGenetic, "GN_", out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, GeneticSc.CartBoost, 10000, 5, 60_000));
        Assert.Equal(100, GeneticSkills.Haste(p.Sc));
        Assert.Equal(50, GeneticSkills.CartBoostAtk(p));
    }

    [Fact]
    public void MandragoraAddsFixedCast()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, null, mob, GeneticSc.Mandragora, 10000, 3, 60_000));
        Assert.Equal(1500, GeneticSkills.FixedCast(mob.Sc));
    }

    [Fact]
    public void ChangeMaterialTableLoads()
    {
        Assert.NotEmpty(SkillData_.Produce.ChangeMaterial);
        Assert.All(SkillData_.Produce.ChangeMaterial.Values, e => Assert.NotEmpty(e.Sets));
    }

    [Fact]
    public void MixCookingWithoutMaterialsClearsTheMenu()
    {
        var env = new SkillEnv();
        var p = Job(env, JobGenetic, "GN_", out var c);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_MIX_COOKING)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Empty(c.Of<ZcMakingitemList>()); // nothing can be made: clif_menuskill_clear
        Assert.Equal(0, p.SkillState.MenuSkillId);
        Assert.Equal(GeneticSkills.GN_MIX_COOKING, p.SkillState.SkillIdOld);
    }

    [Fact]
    public void MakeBombLevelOneFailsBelowTheDifficulty()
    {
        var env = new SkillEnv();
        var p = Job(env, JobGenetic, "GN_", out _);
        p.SkillState.SkillIdOld = GeneticSkills.GN_MAKEBOMB;
        p.SkillState.SkillLvOld = 1;
        // job 50 / 4 + LUK 1 / 2 + DEX 50 / 3 = 28 < 31..150 + 5
        var (makePer, qty) = GeneticSkills.MakeRate(p, env.Data, new SeededRandom(1), GeneticSkills.GN_MAKEBOMB, 13260 /* Apple Bomb */, 1);
        Assert.Equal(100000, makePer);
        Assert.Equal(0, qty);
    }

    [Fact]
    public void KingsGraceBlocksDamageAndHeals()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, null, mob, RoyalGuardSc.KingsGrace, 10000, 5, 5000));
        Assert.Equal(8, mob.Sc.Get(RoyalGuardSc.KingsGrace)?.Val2); // 3 + lv
        Assert.True(ThirdJobHooks2.BlockDamage(mob, 0x01));
        Assert.Equal("LG_KINGS_GRACE", SkillData_.Skills.Get(RoyalGuardSkills.LG_KINGS_GRACE)!.Name);
        Assert.Equal(RoyalGuardSc.KingsGrace, SkillData_.Skills.Get(RoyalGuardSkills.LG_KINGS_GRACE)!.Sc);
    }

    [Fact]
    public void ChangeMaterialWithoutARecipeSaysSo()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var c, job: 4071, baseLv: 99);
        env.Run(() => GeneticSkills.ChangeMaterial(env.Map, p, []));
        var msg = Assert.Single(c.Sent.OfType<RoServer.Protocol.ZcMsgSkill>()); // clif_msg_skill (skill.cpp:13888-13889)
        Assert.Equal(GeneticSkills.GN_CHANGEMATERIAL, msg.SkillId);
        Assert.Equal(GeneticSkills.MsiSkillRecipeNotExist, msg.MsgId);
    }
}
