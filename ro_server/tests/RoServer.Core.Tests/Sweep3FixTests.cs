// Fixes for the differences the second ro_server skill sweep found (docs/4-status/43-testing/436-skill-cases-roserver.md §4, §5.2).
// Expected behaviour from rathena (commit 1c33058), cited per test.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class Sweep3FixTests
{
    private static Player Learned(SkillEnv env, int job, int baseLv, out FakeClient client, params string[] prefixes)
    {
        var p = env.AddPlayer(10, 10, out client, job: (short)job, baseLv: baseLv, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(x => s.Name.StartsWith(x, StringComparison.Ordinal))))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    // clif.cpp:12951-12957: a pet-capture or SG_FEEL menu is cleared and the skill goes on; SA_AUTOSPELL's menu lets it through
    [Theory]
    [InlineData(SkillIds.SA_TAMINGMONSTER, true, 0)]
    [InlineData(TaekwonSkills.SG_FEEL, true, 0)]
    [InlineData(SkillIds.SA_AUTOSPELL, true, SkillIds.SA_AUTOSPELL)]
    [InlineData(SkillIds.MC_IDENTIFY, false, SkillIds.MC_IDENTIFY)]
    public void OpenMenuOnlyBlocksOtherMenus(int menu, bool used, int menuAfter)
    {
        var env = new SkillEnv();
        var p = Learned(env, 4, 99, out _, "AL_");
        p.SkillState.MenuSkillId = menu;
        var ok = env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 1, p.Id));
        Assert.Equal(used, ok);
        Assert.Equal(menuAfter, p.SkillState.MenuSkillId);
    }

    // clif.cpp:13067-13073: the same check for ground skills
    [Fact]
    public void FeelMenuDoesNotBlockGroundSkills()
    {
        var env = new SkillEnv();
        var p = Learned(env, 2, 99, out _, "MG_");
        p.SkillState.MenuSkillId = TaekwonSkills.SG_FEEL;
        Assert.True(env.Run(() => UnitSkill.RequestPos(env.Map, p, SkillIds.MG_SAFETYWALL, 1, 12, 10)));
        Assert.Equal(0, p.SkillState.MenuSkillId);
    }

    // script_constants.hpp:70: "Job_SuperNovice" is a job constant; db/re/skill_tree.yml names the tree "Supernovice"
    // and Super_Novice_E / Hyper_Novice inherit it (skill_tree.yml:1536, 5574-5577)
    [Fact]
    public void SupernoviceTreeLoads()
    {
        Assert.Equal(23, RathenaConstants.Jobs(TestData.Paths)["JOB_SUPERNOVICE"]);
        var tree = SkillData_.Tree;
        Assert.Contains(SkillIds.SM_SWORD, tree.Of(23).Keys);
        Assert.Contains(SkillData_.Skills.IdOf("NV_HELPANGEL"), tree.Of(4190).Keys);
        Assert.Contains(SkillData_.Skills.IdOf("NV_HELPANGEL"), tree.Of(4307).Keys);
        Assert.Contains(SkillData_.Skills.IdOf("HN_SELFSTUDY_TATICS"), tree.Of(4307).Keys);
    }

    // pc.cpp:2606, 2809: the tree is skill_tree_db[pc_mapid2jobid(normalized class, sex)], so a Dancer reads the Dancer tree,
    // not the Bard one (MAPID_BARDDANCER); pc.cpp:2955-2967: the 4th-job step of pc_calc_skilltree_normalize_job
    [Theory]
    [InlineData(20, "DC_UGLYDANCE")]
    [InlineData(4069, "WM_LULLABY_DEEPSLEEP")]
    [InlineData(4212, "OB_ZANGETSU")]
    [InlineData(4307, "HN_SELFSTUDY_TATICS")]
    [InlineData(4190, "NV_HELPANGEL")]
    public void AllSkillUpUsesTheSexVariantTree(int job, string skill)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: (short)job, baseLv: 99);
        p.Character.Sex = "F";
        p.Character.JobLevel = 50;
        env.Run(() => SkillTree.AllSkillUp(p, env.Data));
        var id = env.Data.Skills.IdOf(skill);
        Assert.True(SkillTree.Check(p, id) > 0, $"{skill} not usable after @allskill");
    }

    // clif.cpp:12580-12584: CZ_CANCEL_LOCKON (0x0118) stops the continuous attack. Without it each hit kept pushing
    // canact_tick (unit.cpp:1890-1896) and TK_JUMPKICK / TK_HIGHJUMP were dropped as SKILLINTERVAL, which
    // display_skill_fail 2 does not send (clif.cpp:6007-6018)
    [Theory]
    [InlineData(TaekwonSkills.TK_JUMPKICK, false)]
    [InlineData(TaekwonSkills.TK_HIGHJUMP, true)]
    public void StopAttackLetsTheKickThrough(int skill, bool self)
    {
        var env = new SkillEnv();
        var p = Learned(env, 4046, 99, out var client, "TK_");
        var mob = env.AddMob("EMPELIUM", 11, 10);
        env.Run(() => RoServer.Core.Battle.Combat.ActionRequest(env.Map, p, 7, mob.Id));
        env.Advance(1000);
        Assert.NotEqual(0, p.Target);
        env.Run(() => RoServer.Core.Battle.Combat.StopAttackRequest(env.Map, p));
        Assert.Equal(0, p.Target);
        Assert.False(p.AttackContinue);
        env.Advance(1000);
        client.Clear();
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, skill, 7, self ? p.Id : mob.Id)));
        env.Advance(1000); // TK_HIGHJUMP has a cast time
        Assert.True(client.Of<ZcUseSkill>().Any() || client.Of<ZcNotifySkill>().Any());
    }
    // status.cpp:2204-2208: a hidden player may only use AllowWhenHidden skills; NJ_SHADOWJUMP is one (skill_db.yml:14587)
    [Fact]
    public void HiddenNinjaCanShadowJump()
    {
        var env = new SkillEnv();
        var p = Learned(env, 25, 99, out _, "NJ_", "TF_");
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Hiding, 10000, 10, 60_000));
        Assert.True(StatusChange.IsHiding(p));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, NinjaSkills.NJ_TATAMIGAESHI, 1, p.Id)));
        Assert.True(env.Run(() => UnitSkill.RequestPos(env.Map, p, NinjaSkills.NJ_SHADOWJUMP, 5, 13, 10)));
    }

    // status.cpp:10220-10224, 15670-15680: sc->lastEffect only blocks for 10 ms after an opt1 status ended on damage.
    // Before, every started status blocked the ones whose Fail list names it, so SP_SOULFALCON failed after
    // SP_SOULGOLEM had been revolved away
    [Fact]
    public void SoulFalconAfterRevolvedGolem()
    {
        var env = new SkillEnv();
        var p = Learned(env, 4240, 175, out var client, "SP_", "SJ_", "TK_");
        var mate = env.AddPlayer(11, 10, out _, baseLv: 99);
        p.Character.PartyId = mate.Character.PartyId = 601;
        env.Run(() => SoulBalls.Add(env.Map, p, 10));
        env.Run(() => UnitSkill.RequestId(env.Map, p, SoulReaperSkills.SP_SOULGOLEM, 5, mate.Id));
        env.Advance(3000);
        Assert.True(mate.Sc.Has(SoulReaperSc.SoulGolem));
        env.Run(() => UnitSkill.RequestId(env.Map, p, SoulReaperSkills.SP_SOULREVOLVE, 3, mate.Id));
        env.Advance(4000);
        Assert.False(mate.Sc.Has(SoulReaperSc.SoulGolem));
        env.Run(() => SoulBalls.Add(env.Map, p, 10));
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SoulReaperSkills.SP_SOULFALCON, 5, mate.Id)));
        env.Advance(5000);
        Assert.True(mate.Sc.Has(SoulReaperSc.SoulFalcon));
    }

    // RG_FLAGGRAFFITI has only a skill_db row in rathena: skill_castend_pos2 sends the ground effect and returns as an
    // unknown skill, without a fail message (skill.cpp:5420-5446)
    [Fact]
    public void FlagGraffitiShowsTheEffectOnly()
    {
        var env = new SkillEnv();
        var p = Learned(env, 17, 99, out var client, "RG_", "TF_");
        Assert.True(SkillTree.Check(p, SkillIds.RG_FLAGGRAFFITI) > 0);
        Assert.True(env.Run(() => UnitSkill.RequestPos(env.Map, p, SkillIds.RG_FLAGGRAFFITI, 1, 10, 10)));
        env.Advance(2000);
        Assert.Contains(client.Of<ZcNotifyGroundskill>(), g => g.SkillId == SkillIds.RG_FLAGGRAFFITI);
        Assert.DoesNotContain(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.RG_FLAGGRAFFITI);
    }

    // phantommenace.cpp:29-34: clif_skill_damage with DMGVAL_IGNORE (-30000) on the caster before clif_skill_nodamage
    [Fact]
    public void PhantomMenaceSendsTheIgnoredDamage()
    {
        var env = new SkillEnv();
        var p = Learned(env, 4059, 99, out var client, "GC_", "AS_", "TF_");
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, GuillotineCrossSkills.GC_PHANTOMMENACE, 1, p.Id)));
        env.Advance(2000);
        var dmg = Assert.Single(client.Of<ZcNotifySkill>(), d => d.SkillId == GuillotineCrossSkills.GC_PHANTOMMENACE);
        Assert.Equal(-30000, dmg.Damage);
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == GuillotineCrossSkills.GC_PHANTOMMENACE);
    }

    // energyconversion.cpp:15-19: full SP fails with USESKILL_FAIL (10), not USESKILL_FAIL_LEVEL
    [Fact]
    public void EnergyConversionFailsWithFullSp()
    {
        var env = new SkillEnv();
        var p = Learned(env, 4255, 200, out var client, "AG_");
        // the cast itself spends 10 SP first (skill.cpp:5017 before 5155), so run the cast end on a full SP bar
        env.Run(() => SkillImpls.Get(ArchMageSkills.AG_ENERGY_CONVERSION)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var f = Assert.Single(client.Of<ZcAckTouseskill>(), f => f.SkillId == ArchMageSkills.AG_ENERGY_CONVERSION);
        Assert.Equal(10, f.Cause);
    }
}
