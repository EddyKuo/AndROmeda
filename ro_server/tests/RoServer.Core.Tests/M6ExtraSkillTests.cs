using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>Skill requirement and the M6 extras (Grand Cross, skill unit HP, riding, Sage, songs, Alchemist, Rogue).</summary>
public sealed class M6ExtraSkillTests
{
    [Fact]
    public void NoGemstoneBonusWaivesGemsButNotForHocusPocus()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 16, baseLv: 99);
        var warp = env.Data.Skills.Get(SkillIds.AL_WARP)!;
        Assert.Contains(UnitSkill.Requirement(p, warp, 4).Items, it => it.Item == 717);
        // db/re/skill_db.yml SA_ABRACADABRA: ItemCost Yellow_Gemstone x2 without the bonus
        Assert.Equal(2, UnitSkill.Requirement(p, env.Data.Skills.Get(SkillIds.SA_ABRACADABRA)!, 10).Items.Single(it => it.Item == 715).Amount);
        p.Status.Bonus.NoGemstone = true; // bonus bNoGemstone (Mistress card)
        Assert.Empty(UnitSkill.Requirement(p, warp, 4).Items);
        // skill.cpp:9942-9946: Hocus Pocus keeps one gem less, at least one
        var abra = env.Data.Skills.Get(SkillIds.SA_ABRACADABRA)!;
        var gems = UnitSkill.Requirement(p, abra, 10).Items.Where(it => it.Item == 715).ToList();
        Assert.Single(gems);
        Assert.Equal(1, gems[0].Amount);
    }

    private static Player Crusader(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: 14, baseLv: 99, intStat: 50, dex: 50);
        p.Character.JobLevel = 50;
        env.Learn(p, SkillIds.CR_GRANDCROSS, 10);
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 1000;
        p.Character.Hp = p.Character.MaxHp = 10000;
        return p;
    }

    [Fact]
    public void GrandCrossOnSelfIsHalfOfTheHitOnAnEqualTarget()
    {
        var env = new SkillEnv();
        var a = Crusader(env, 10, 10);
        var b = Crusader(env, 20, 20);
        var rnd = new FuncBattleRandom(_ => 0);
        var self = env.Run(() => MagicAttack.Calc(Combat.Side(a), Combat.Side(a), env.Data, rnd, SkillIds.CR_GRANDCROSS, 10, 0).Damage1);
        var other = env.Run(() => MagicAttack.Calc(Combat.Side(a), Combat.Side(b), env.Data, rnd, SkillIds.CR_GRANDCROSS, 10, 0).Damage1);
        Assert.True(other > 1);
        Assert.Equal(other / 2, self); // holy on neutral is 100% both times; on self halved instead of the second attr_fix
        var mob = env.AddMob("PORING", 30, 30);
        Assert.Equal(0, env.Run(() => MagicAttack.Calc(Combat.Side(mob), Combat.Side(mob), env.Data, rnd, SkillIds.NPC_GRANDDARKNESS, 5, 0).Damage1));
    }

    [Fact]
    public void GrandCrossPlacesTheCrossLocksTheCasterAndHitsThreeTimesPerCell()
    {
        var env = new SkillEnv();
        var p = Crusader(env, 20, 20);
        var mob = env.AddMob("PORING", 22, 20);
        var hp = mob.Hp;
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.CR_GRANDCROSS, 10, casttime: 0)));
        env.Advance(600); // the 0.5 s fixed cast time
        Assert.Equal(0, p.Cast.SkillId);
        Assert.NotEqual(1000, p.Character.Sp);
        var g = SkillUnits.Groups(env.Map).Single(g => g.SkillId == SkillIds.CR_GRANDCROSS);
        Assert.Equal(29, g.Units.Count);
        Assert.All(g.Units, u => Assert.InRange(u.Val1, 0, 3)); // 950 / 300 hits per cell
        Assert.True(g.Units.Count(u => u.Val1 == 3) >= 28); // only the mob's cell has hit yet
        Assert.True(p.Sc.Has(StripSc.StripShield));
        Assert.True(p.Sc.Has(Sc.Ankle));
        var casterHp = p.Character.Hp;
        env.Advance(2000);
        Assert.True(mob.IsDead || mob.Hp < hp);
        Assert.Equal(casterHp, p.Character.Hp); // CR_GRANDCROSS has no TargetSelf in db/re: the unit does not hit its caster
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), x => x.SkillId == SkillIds.CR_GRANDCROSS);
    }

    private static Player Sage(SkillEnv env, int x, int y, bool freeCast)
    {
        var p = env.AddPlayer(x, y, out _, job: 16 /* JOB_SAGE */, baseLv: 99, intStat: 1, dex: 1);
        foreach (var sk in env.Data.Skills.All.Where(sk => sk.Name.StartsWith("MG_", StringComparison.Ordinal) || sk.Name.StartsWith("SA_", StringComparison.Ordinal)))
            p.Skills[sk.Id] = sk.MaxLevel;
        if (!freeCast) p.Skills.Remove(SkillIds.SA_FREECAST);
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    [Fact]
    public void RidingAPecoChangesSpeedWeightAspdAndSpearSize()
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out _);
        p.Skills.Remove(SkillIds.KN_CAVALIERMASTERY);
        p.Status = env.Data.Status.Calc(p);
        var walk = p.Status;
        p.Character.Option |= UnitOption.OptionRiding;
        var ride = env.Data.Status.Calc(p);
        Assert.Equal(walk.MaxWeight + 10000, ride.MaxWeight); // status.cpp:3680-3681
        Assert.Equal(walk.Speed * 75 / 100, ride.Speed); // GetMoveHasteValue2 25
        Assert.True(ride.Amotion > walk.Amotion); // -50 ASPD val without Cavalier Mastery
        p.Skills[SkillIds.KN_CAVALIERMASTERY] = 5;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(walk.Amotion, env.Data.Status.Calc(p).Amotion); // 50 - 10 * 5 = 0
    }

    [Fact]
    public void FreeCastLetsTheCasterWalkAndCastCancelEndsTheCast()
    {
        var env = new SkillEnv();
        var p = Sage(env, 10, 10, freeCast: false);
        var mob = env.AddMob("PORING", 14, 10);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MG_FIREBOLT, 10)));
        Assert.True(p.Cast.Casting);
        Assert.False(Combat.CanMove(p, env.Map.Now));
        env.Learn(p, SkillIds.SA_FREECAST, 10);
        Assert.True(Combat.CanMove(p, env.Map.Now));
        Assert.Equal(10, SageSkills.FreeCastLevel(p));
        // Cast Cancel while casting: the bolt ends and 90% of its SP is taken at Lv1, 10% at Lv5
        p.Character.Sp = 500; // below the recalculated max SP (INT 1)
        var sp = p.Character.Sp;
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.SA_CASTCANCEL, 5)));
        Assert.False(p.Cast.Casting);
        var boltSp = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!.Require.Sp[9];
        var cancelSp = env.Data.Skills.Get(SkillIds.SA_CASTCANCEL)!.Require.Sp[4];
        Assert.Equal(sp - cancelSp - boltSp * 10 / 100, p.Character.Sp);
    }

    [Fact]
    public void ElementalChangeAndHocusPocus()
    {
        var env = new SkillEnv();
        Assert.True(env.Data.Abra.Count > 100);
        Assert.Equal(500, env.Data.Abra.Get(SkillIds.SM_BASH)!.Per[0]);
        Assert.Equal(2500, env.Data.Abra.Get(SkillIds.SA_MONOCELL)!.Per[9]);
        var p = env.AddPlayer(10, 10, out _, job: 16, baseLv: 99);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.SA_ELEMENTFIRE, 2, env.Clock.NowMs, 0));
        Assert.Equal(3, mob.Status.DefEle); // ELE_FIRE
        Assert.Equal(2, mob.Status.EleLv);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.SA_ABRACADABRA, 10, env.Clock.NowMs, 0));
        Assert.NotNull(env.Data.Abra.Get(p.SkillState.SkillItem));
        Assert.InRange(p.SkillState.SkillItemLv, 1, 10);
    }

    [Fact]
    public void SiegfriedNibelungenAndRichmanKimApplyTheirEffects()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 19, baseLv: 99);
        var before = env.Data.Status.Calc(p);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, BardSc.Siegfried, 10000, 5, 60_000));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        var b = StatusCalcPort.BonusOf(p);
        Assert.Equal(15, b.SubEle[1]); // water: 3 * 5
        Assert.Equal(15, b.SubEle[4]); // wind
        Assert.Equal(0, b.SubEle[6]); // holy is pre-renewal only
        Assert.Equal(2500, BardSkills.SiegfriedScDef(p.Sc, Sc.Stun));
        Assert.Equal(0, BardSkills.SiegfriedScDef(p.Sc, Sc.Poison));

        env.Run(() => StatusChange.ScStart1(env.Map, p, p, BardSc.Nibelungen, 10000, 5, 60_000));
        Assert.InRange(BardSkills.Nibelungen(p.Sc), 0, BardSkills.RingNblMax - 1);
        p.Sc.Get(BardSc.Nibelungen)!.Val2 = BardSkills.RingNblHit;
        Assert.Equal(before.Hit + 50, env.Data.Status.Calc(p).Hit);
        p.Sc.Get(BardSc.Nibelungen)!.Val2 = BardSkills.RingNblAllStat;
        Assert.Equal(before.Str + 15, env.Data.Status.Calc(p).Str);

        env.Run(() => StatusChange.ScStart1(env.Map, p, p, BardSc.RichmanKim, 10000, 5, 60_000));
        Assert.Equal(60, BardSkills.ExpBonus(p.Sc)); // 10 + 10 * 5
    }
}
