using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>
/// Shadow Chaser skills (Skills/ShadowChaserSkills.cs). Expected values follow rathena src/map/skills/thief/*.cpp,
/// status.cpp and skill.cpp (commit 1c33058) as cited in that file.
/// </summary>
public sealed class ShadowChaserSkillTests
{
    private const short JobShadowChaser = 4072;

    private static Player Chaser(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobShadowChaser, baseLv: 99, dex: 99);
        p.Character.JobLevel = 50;
        p.Character.Agi = 90;
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("SC_")))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxSp = p.Character.Sp = 2000;
        return p;
    }

    private static int Ratio(Unit src, Unit target, int skillId, int lv)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref ratio, 0);
        return ratio;
    }

    [Fact]
    public void TriangleShotAndFatalMenaceRatios()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        var agi = p.Status.Agi;
        Assert.Equal(230 * 10 + 3 * agi, /* RE_LVL_DMOD only above level 99 */ Ratio(p, mob, ShadowChaserSkills.SC_TRIANGLESHOT, 10));
        Assert.Equal(100 + 120 * 10 + agi, Ratio(p, mob, ShadowChaserSkills.SC_FATALMENACE, 10));
        var hit = 100;
        SkillImpls.Get(ShadowChaserSkills.SC_FATALMENACE)!.ModifyHitRate(Combat.Side(p), Combat.Side(mob), 1, ref hit);
        Assert.Equal(70, hit);
    }

    [Fact]
    public void InvisibilityTogglesAndChangesAspdAndCrit()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var crit = p.Status.Cri;
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_INVISIBILITY)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var e = p.Sc.Get(ShadowChaserSc.Invisibility)!;
        Assert.Equal((0, 100), (e.Val2, e.Val3));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.Equal(crit + 1000, p.Status.Cri);
        // 2% of max SP a second at level 5
        var sp = p.Character.Sp;
        env.Advance(1000);
        Assert.Equal(sp - 2 * p.Status.MaxSp / 100, p.Character.Sp);
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_INVISIBILITY)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(ShadowChaserSc.Invisibility));
    }

    [Fact]
    public void MasqueradesSetTheirValues()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var (hit, watk) = (mob.Status.Hit, mob.Status.Watk);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, ShadowChaserSc.Groomy, 100, 3, 10_000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, ShadowChaserSc.Enervation, 100, 3, 10_000));
        Assert.Equal((50, 60), (mob.Sc.Get(ShadowChaserSc.Groomy)!.Val2, mob.Sc.Get(ShadowChaserSc.Groomy)!.Val3));
        Assert.Equal(50, mob.Sc.Get(ShadowChaserSc.Enervation)!.Val2);
        Assert.Equal(watk - watk * 50 / 100, StatusChangeCalc.Watk(mob.Sc, watk));
        // Weakness also strips the weapon and shield; Unlucky gives one of poison, blind or silence
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, ShadowChaserSc.Weakness, 100, 2, 10_000));
        Assert.True(mob.Sc.Has(StripSc.StripWeapon) && mob.Sc.Has(StripSc.StripShield));
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, ShadowChaserSc.Unlucky, 100, 2, 10_000));
        Assert.True(mob.Sc.Has(Sc.Poison) || mob.Sc.Has(Sc.Blind) || mob.Sc.Has(Sc.Silence));
        _ = hit;
    }

    [Fact]
    public void MasqueradeRateIsCapped()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        for (var i = 0; i < 20; i++)
        {
            var r = env.Run(() => ShadowChaserSkills.Masquerade.Rate(env.Map, p, mob, 1));
            Assert.InRange(r, 1 + p.Status.Dex / 20, 100);
        }
    }

    [Fact]
    public void LazinessAndUnluckyRaiseTheSkillCost()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var s = env.Data.Skills.Get(ShadowChaserSkills.SC_TRIANGLESHOT)!;
        var (sp, zeny) = (UnitSkill.Requirement(p, s, 10).Sp, UnitSkill.Requirement(p, s, 10).Zeny);
        env.Run(() => StatusChange.ScStart1(env.Map, null, p, ShadowChaserSc.Laziness, 100, 2, 10_000));
        Assert.Equal(sp + sp + 20, UnitSkill.Requirement(p, s, 10).Sp);
        env.Run(() => StatusChange.End(env.Map, p, ShadowChaserSc.Laziness));
        env.Run(() => StatusChange.ScStart1(env.Map, null, p, ShadowChaserSc.Unlucky, 100, 3, 10_000));
        Assert.Equal(zeny + 1000, UnitSkill.Requirement(p, s, 10).Zeny);
    }

    [Fact]
    public void BodyPaintingRevealsHiddenEnemies()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var other = env.AddPlayer(11, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, null, other, Sc.Hiding, 100, 10, 60_000));
        Assert.True(StatusChange.IsHiding(other));
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_BODYPAINT)!.CastEndNoDamageId(env.Map, p, other, 5, env.Clock.NowMs, 1));
        Assert.False(StatusChange.IsHiding(other));
        Assert.Equal(5, other.Sc.Get(ShadowChaserSc.BodyPaint)!.Val1);
    }
    [Fact]
    public void ReproduceCopiesAndAutoShadowSpellCastsIt()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var client = (FakeClient)p.Client;
        var wiz = env.AddPlayer(14, 10, out _, job: 9, baseLv: 99);
        // Reproduce on: a Fire Bolt that hits is copied at the Reproduce level (skill.cpp:2571-2593)
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_REPRODUCE)!.CastEndNoDamageId(env.Map, p, p, 10, env.Clock.NowMs, 0));
        env.Run(() => RogueSkills.DoCopy(env.Map, wiz, p, SkillIds.MG_FIREBOLT, 5, 1));
        Assert.Equal((SkillIds.MG_FIREBOLT, 10), (p.SkillState.ReproduceSkillId, p.SkillState.ReproduceSkillLv));
        Assert.Equal(10, SkillTree.Check(p, SkillIds.MG_FIREBOLT));
        // the copied skill costs 30% more SP (skill.cpp:9797-9798)
        var fb = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!;
        Assert.Equal(fb.Require.Sp[9] + fb.Require.Sp[9] * 30 / 100, UnitSkill.Requirement(p, fb, 10).Sp);
        // Auto Shadow Spell: SC_STOP keeps the level, the list offers the copy
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_AUTOSHADOWSPELL)!.CastEndNoDamageId(env.Map, p, p, 10, env.Clock.NowMs, 0));
        var req = client.Of<RoServer.Protocol.ZcSkillSelectRequest>().Last();
        Assert.Equal(1u, req.Flag);
        Assert.Equal(SkillIds.MG_FIREBOLT, (int)req.Skills.Single().SkillId);
        env.Run(() => ShadowChaserSkills.SkillSelectMenu(env.Map, p, SkillIds.MG_FIREBOLT));
        var ass = p.Sc.Get(ShadowChaserSc.AutoShadowSpell)!;
        // skill_select_menu: lv (10 + 5) / 2 = 7, chance 15 at level 10, MATK + 50
        Assert.Equal((SkillIds.MG_FIREBOLT, 7, 15, 50), (ass.Val1, ass.Val2, ass.Val3, ass.Val4));
        Assert.False(p.Sc.Has(Sc.Stop));
        Assert.Equal(50, ShadowChaserSkills.Matk(p.Sc));
    }

    [Fact]
    public void ShadowFormSendsTheHitToTheShadow()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        // the status as SC_SHADOWFORM leaves it on the caster; the shadow must be an enemy (skill.cpp:11565-11570)
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, ShadowChaserSc.ShadowForm, 100, 5, mob.Id, 2, 0, 30_000));
        var (php, mhp) = (Combat.Hp(p), Combat.Hp(mob));
        Assert.True(env.Run(() => ShadowChaserSkills.CheckShadowForm(env.Map, p, 100, 1)));
        Assert.Equal((php, mhp - 100), (Combat.Hp(p), Combat.Hp(mob)));
        Assert.True(env.Run(() => ShadowChaserSkills.CheckShadowForm(env.Map, p, 100, 1)));
        Assert.False(p.Sc.Has(ShadowChaserSc.ShadowForm)); // val3 hits used up
    }

    [Fact]
    public void DeadlyInfectSpreadsTheAilments()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ShadowChaserSc.DeadlyInfect, 100, 5, 60_000));
        env.Run(() => StatusChange.Start(env.Map, p, p, Sc.Blind, 10000, 1, 0, 0, 0, 20_000, ScStart.NoAvoid));
        Assert.True(env.Run(() => ShadowChaserSkills.Spread(env.Map, p, mob)));
        Assert.True(mob.Sc.Has(Sc.Blind));
        Assert.False(mob.Sc.Has(ShadowChaserSc.DeadlyInfect)); // not a SpreadEffect status
    }

    [Fact]
    public void ManHoleTrapsAndBlocksDamage()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_MANHOLE)!.CastEndPos2(env.Map, p, 15, 10, 3, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(mob.Sc.Has(ShadowChaserSc.Manhole));
        Assert.True(ShadowChaserSkills.BlockDamage(mob));
        // targeted skills without TargetManHole fail on it (status.cpp:2226-2227)
        Assert.DoesNotContain("TargetManHole", env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!.Inf2);
    }

    [Fact]
    public void ChaosPanicConfusesAndMaelstromAbsorbs()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 20, 20);
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_CHAOSPANIC)!.CastEndPos2(env.Map, p, 20, 20, 3, env.Clock.NowMs, 0));
        var confused = false;
        for (var i = 0; i < 30 && !confused; i++) { env.Advance(1000); confused = mob.Sc.Has(Sc.Confusion); }
        Assert.True(confused); // 3500 + 1500 x level / 10000 a second
        // Maelstrom: a player's ground skill on it makes no units and gives the owner SP (skill.cpp:11469-11490)
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_MAELSTROM)!.CastEndPos2(env.Map, p, 30, 30, 3, env.Clock.NowMs, 0));
        Assert.True(env.Map.Cells.HasCell(30, 30, RoServer.Core.Data.MapCells.CellMaelstrom));
        var wiz = env.AddPlayer(25, 30, out _, job: 9, baseLv: 99);
        wiz.Character.JobLevel = 50;
        p.Character.Sp = 100;
        var g = env.Run(() => SkillUnits.Place(env.Map, wiz, SkillIds.MG_FIREWALL, 10, 30, 30, env.Clock.NowMs));
        Assert.True(g is null || g.Units.All(u => !env.Map.Cells.HasCell(u.X, u.Y, RoServer.Core.Data.MapCells.CellMaelstrom)));
        Assert.True(p.Character.Sp > 100);
    }

    [Fact]
    public void GloomyUnmountsAndInvisibilityHitsGhost()
    {
        var env = new SkillEnv();
        var p = Chaser(env, 10, 10);
        var knight = env.AddPlayer(11, 10, out _, job: 7, baseLv: 99);
        knight.Character.Option |= UnitOption.OptionRiding;
        env.Run(() => StatusChange.ScStart1(env.Map, p, knight, ShadowChaserSc.Groomy, 100, 3, 10_000));
        Assert.Equal(0, knight.Character.Option & UnitOption.OptionRiding);
        env.Run(() => SkillImpls.Get(ShadowChaserSkills.SC_INVISIBILITY)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(8, StatusChangeCalc.AttackElement(p.Sc, 0)); // ELE_GHOST (status.cpp:8860-8861)
    }

    // map_moveblock (map.cpp:573-580, 598-603): Shadow Form ends once the caster and its target are more than 10 cells
    // apart (check_distance_bl), whichever of them moves; the target's shadowform_id goes with it, so it can take a new one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShadowFormEndsWhenTheCasterAndTargetGetMoreThanTenCellsApart(bool targetMoves)
    {
        var env = new SkillEnv();
        var caster = Chaser(env, 10, 10);
        var target = env.AddPlayer(20, 10, out _);
        var form = SkillImpls.Get(ShadowChaserSkills.SC_SHADOWFORM)!;
        env.Run(() => form.CastEndNoDamageId(env.Map, caster, target, 5, env.Clock.NowMs, 0));
        Assert.Equal(target.Id, caster.Sc.Get(ShadowChaserSc.ShadowForm)!.Val2);
        // 10 cells apart still holds
        env.Run(() => env.Map.MoveBlock(targetMoves ? target : caster, targetMoves ? 20 : 10, 11));
        Assert.True(caster.Sc.Has(ShadowChaserSc.ShadowForm));
        env.Run(() => env.Map.MoveBlock(targetMoves ? target : caster, targetMoves ? 21 : 9, 11));
        Assert.False(caster.Sc.Has(ShadowChaserSc.ShadowForm));
        // shadowform_id was cleared: a second caster may take the target
        var other = Chaser(env, 18, 11);
        env.Run(() => form.CastEndNoDamageId(env.Map, other, target, 5, env.Clock.NowMs, 0));
        Assert.Equal(target.Id, other.Sc.Get(ShadowChaserSc.ShadowForm)?.Val2);
    }
}
