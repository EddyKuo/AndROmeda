using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>
/// Windhawk skills (Skills/WindhawkSkills.cs). Expected values follow rathena src/map/skills/archer/*.cpp, status.cpp,
/// battle.cpp and skill.cpp (commit 1c33058) as cited in that file; the arithmetic is worked out in the comments.
/// </summary>
public sealed class WindhawkSkillTests
{
    private const short JobWindhawk = 4257;
    private const int RcFormless = 0, RcBrute = 2, RcFish = 5;

    private static Player Windhawk(SkillEnv env, int x, int y, out FakeClient client, int nature = 5, int advTrap = 5, bool falcon = true)
    {
        var p = env.AddPlayer(x, y, out client, job: JobWindhawk, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['A', 'C', '_', ..] or ['H', 'T', '_', ..] or ['S', 'N', '_', ..]
                     or ['R', 'A', '_', ..] or ['W', 'H', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        p.Skills[WindhawkSkills.WH_NATUREFRIENDLY] = nature;
        p.Skills[WindhawkSkills.WH_ADVANCED_TRAP] = advTrap;
        if (falcon) p.Character.Option |= UnitOption.OptionFalcon;
        Recalc(env, p);
        Assert.Equal(nature, SkillTree.Check(p, WindhawkSkills.WH_NATUREFRIENDLY));
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static void Recalc(SkillEnv env, Player p) =>
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });

    private static BattleUnit Side(Unit u, int level, int con = 0, int race = RcFormless) =>
        new(u, BlType.Pc, new StatusData { Con = con }, level, race, 0, 1, 1);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, 0);
        return ratio;
    }

    private static void CastDamage(SkillEnv env, Player p, Unit target, int skillId, int lv) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndDamageId(env.Map, p, target, lv, env.Clock.NowMs, 0));

    private static void CastSelf(SkillEnv env, Unit src, Unit target, int skillId, int lv) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndNoDamageId(env.Map, src, target, lv, env.Clock.NowMs, 0));

    [Fact]
    public void AllFourteenSkillsAreRegisteredAndKnownToTheTree()
    {
        int[] ids =
        [
            WindhawkSkills.WH_WIND_SIGN, WindhawkSkills.WH_HAWKRUSH, WindhawkSkills.WH_HAWK_M, WindhawkSkills.WH_CALAMITYGALE,
            WindhawkSkills.WH_HAWKBOOMERANG, WindhawkSkills.WH_GALESTORM, WindhawkSkills.WH_DEEPBLINDTRAP, WindhawkSkills.WH_SOLIDTRAP,
            WindhawkSkills.WH_SWIFTTRAP, WindhawkSkills.WH_CRESCIVE_BOLT, WindhawkSkills.WH_FLAMETRAP, WindhawkSkills.WH_WILD_WALK,
        ];
        foreach (var id in ids) Assert.NotNull(SkillImpls.Get(id));
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (WindhawkSkills.WH_ADVANCED_TRAP, "WH_ADVANCED_TRAP"), (WindhawkSkills.WH_NATUREFRIENDLY, "WH_NATUREFRIENDLY"),
                     (WindhawkSkills.WH_HAWKRUSH, "WH_HAWKRUSH"), (WindhawkSkills.WH_WILD_WALK, "WH_WILD_WALK"),
                     (WindhawkSkills.WH_FLAMETRAP, "WH_FLAMETRAP"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        // the passives are in the Windhawk tree
        var p = Windhawk(env, 10, 10, out _);
        Assert.Equal(5, SkillTree.Check(p, WindhawkSkills.WH_ADVANCED_TRAP));
        Assert.Equal(10, SkillTree.Check(p, WindhawkSkills.WH_GALESTORM));
    }

    [Fact]
    public void StatusIdsMatchStatusHpp()
    {
        var sc = SkillData_.StatusChanges;
        Assert.Equal(WindhawkSc.Unlimit, sc.IdOf("UNLIMIT"));
        Assert.Equal(WindhawkSc.WindSign, sc.IdOf("WINDSIGN"));
        Assert.Equal(WindhawkSc.CresciveBolt, sc.IdOf("CRESCIVEBOLT"));
        Assert.Equal(WindhawkSc.CalamityGale, sc.IdOf("CALAMITYGALE"));
        Assert.Equal(WindhawkSc.WildWalk, sc.IdOf("WILD_WALK"));
        var skills = SkillData_.Skills;
        Assert.Equal(WindhawkSc.WindSign, skills.Get(WindhawkSkills.WH_WIND_SIGN)!.Sc);
        Assert.Equal(WindhawkSc.CalamityGale, skills.Get(WindhawkSkills.WH_CALAMITYGALE)!.Sc);
        Assert.Equal(WindhawkSc.WildWalk, skills.Get(WindhawkSkills.WH_WILD_WALK)!.Sc);
    }

    [Theory]
    // a monster caster: no WH_NATUREFRIENDLY, WH_ADVANCED_TRAP counts as 5, level 99 = no RE_LVL_DMOD
    [InlineData(WindhawkSkills.WH_HAWKRUSH, 5, 99, 0, 2500)]          // 500 * 5
    [InlineData(WindhawkSkills.WH_HAWKRUSH, 1, 99, 100, 1000)]        // 500 + 5 * 100
    [InlineData(WindhawkSkills.WH_HAWKBOOMERANG, 5, 99, 0, 3000)]     // 600 * 5
    [InlineData(WindhawkSkills.WH_HAWKBOOMERANG, 5, 200, 100, 8000)]  // (3000 + 1000) * 200 / 100
    [InlineData(WindhawkSkills.WH_GALESTORM, 10, 99, 0, 13500)]       // 1350 * 10
    [InlineData(WindhawkSkills.WH_GALESTORM, 10, 200, 100, 29000)]    // (13500 + 1000) * 2
    [InlineData(WindhawkSkills.WH_CRESCIVE_BOLT, 10, 99, 0, 13500)]   // 500 + 1300 * 10
    [InlineData(WindhawkSkills.WH_CRESCIVE_BOLT, 10, 200, 100, 28000)] // (13500 + 500) * 2
    [InlineData(WindhawkSkills.WH_WILD_WALK, 5, 99, 0, 15800)]        // 1800 + 2800 * 5
    [InlineData(WindhawkSkills.WH_WILD_WALK, 5, 200, 100, 32600)]     // (15800 + 500) * 2
    [InlineData(WindhawkSkills.WH_DEEPBLINDTRAP, 5, 99, 0, 8500)]     // 850 * 5 = 4250, + 4250 * 100 / 100
    [InlineData(WindhawkSkills.WH_SOLIDTRAP, 5, 200, 100, 19000)]     // (4250 + 500) * 2 = 9500, * 2
    [InlineData(WindhawkSkills.WH_SWIFTTRAP, 1, 99, 20, 1900)]        // 850 + 100 = 950, * 2
    [InlineData(WindhawkSkills.WH_FLAMETRAP, 3, 150, 0, 7650)]        // 2550 * 150 / 100 = 3825, * 2
    public void RatiosOfAMonsterCaster(int skillId, int lv, int level, int con, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(expected, Ratio(skillId, Side(mob, level, con), Side(mob, 99), lv));
    }

    [Fact]
    public void PlayerRatiosUseNatureFriendlyAdvancedTrapAndSteelCrow()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _, nature: 5, advTrap: 3);
        var t = Side(p, 99);
        // Hawk Rush 5: 2500 + 500 = 3000, + 3000 * 5 / 10 = 4500, * 200 / 100
        Assert.Equal(9000, Ratio(WindhawkSkills.WH_HAWKRUSH, Side(p, 200, 100), t, 5));
        // Hawk Boomerang 5 on a brute: 3000 + 1000 = 4000, + 2000 = 6000, + 3000 = 9000, * 2
        Assert.Equal(18000, Ratio(WindhawkSkills.WH_HAWKBOOMERANG, Side(p, 200, 100), Side(p, 99, race: RcBrute), 5));
        // Wild Walk 5 (HT_STEELCROW 10): 15800 + 500 = 16300, + 8150 = 24450, + 24450 = 48900, * 2
        Assert.Equal(97800, Ratio(WindhawkSkills.WH_WILD_WALK, Side(p, 200, 100), t, 5));
        // Flame Trap 5 with Advanced Trap 3: 4750 * 2 = 9500, + 9500 * 60 / 100
        Assert.Equal(15200, Ratio(WindhawkSkills.WH_FLAMETRAP, Side(p, 200, 100), t, 5));
        // Gale Storm and Crescive Bolt do not read Nature Friendly
        Assert.Equal(29000, Ratio(WindhawkSkills.WH_GALESTORM, Side(p, 200, 100), t, 10));
    }

    [Fact]
    public void CalamityGaleStartsUnlimitAndRaisesGaleStormAndCresciveBolt()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        var fish = Side(p, 99, race: RcFish);
        Assert.True(WindhawkSkills.NoCritical(p, WindhawkSkills.WH_GALESTORM));
        CastSelf(env, p, p, WindhawkSkills.WH_CALAMITYGALE, 1);
        Assert.True(p.Sc.Has(WindhawkSc.CalamityGale));
        var unlimit = p.Sc.Get(WindhawkSc.Unlimit)!;
        Assert.Equal((5, 250), (unlimit.Val1, unlimit.Val2)); // sc_start(SC_UNLIMIT, 5), val2 = 50 * 5
        Assert.False(WindhawkSkills.NoCritical(p, WindhawkSkills.WH_GALESTORM));
        Assert.False(WindhawkSkills.NoCritical(p, WindhawkSkills.WH_CRESCIVE_BOLT));
        // Gale Storm 10 on a fish: 29000 + 14500
        Assert.Equal(43500, Ratio(WindhawkSkills.WH_GALESTORM, Side(p, 200, 100), fish, 10));
        Assert.Equal(29000, Ratio(WindhawkSkills.WH_GALESTORM, Side(p, 200, 100), Side(p, 99), 10));
        // Crescive Bolt 10: 28000 + 5600 = 33600, on a fish + 16800
        Assert.Equal(33600, Ratio(WindhawkSkills.WH_CRESCIVE_BOLT, Side(p, 200, 100), Side(p, 99), 10));
        Assert.Equal(50400, Ratio(WindhawkSkills.WH_CRESCIVE_BOLT, Side(p, 200, 100), fish, 10));
        // SC_UNLIMIT: +250% on ranged weapon hits, not on melee, magic or the warg skills
        Assert.Equal(250, WindhawkSkills.UnlimitRate(p, WindhawkSkills.WH_GALESTORM, 0x41));
        Assert.Equal(0, WindhawkSkills.UnlimitRate(p, WindhawkSkills.WH_GALESTORM, 0x11));
        Assert.Equal(0, WindhawkSkills.UnlimitRate(p, 0, 0x42));
        Assert.Equal(0, WindhawkSkills.UnlimitRate(p, RangerSkills.RA_WUGSTRIKE, 0x41));
    }

    [Fact]
    public void RangerUnlimitGetsItsValue()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        CastSelf(env, p, p, RangerSkills.RA_UNLIMIT, 3);
        Assert.Equal(150, p.Sc.Get(WindhawkSc.Unlimit)!.Val2);
    }

    [Theory]
    [InlineData(1, 14, 20000)] // 8 + 6
    [InlineData(4, 32, 50000)] // 8 + 24
    [InlineData(5, 40, 60000)] // 8 + 30 + 2
    public void WindSignMarksTheTarget(int lv, int chance, int duration)
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        CastSelf(env, p, mob, WindhawkSkills.WH_WIND_SIGN, lv);
        var sce = mob.Sc.Get(WindhawkSc.WindSign)!;
        Assert.Equal((lv, chance), (sce.Val1, sce.Val2));
        env.Advance(duration - 100);
        Assert.True(mob.Sc.Has(WindhawkSc.WindSign));
        env.Advance(200);
        Assert.False(mob.Sc.Has(WindhawkSc.WindSign));
    }

    [Fact]
    public void HawkMasteryCallsAndSendsTheFalconAway()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _, falcon: false);
        Assert.False(WindhawkSkills.IsFalcon(p));
        CastSelf(env, p, p, WindhawkSkills.WH_HAWK_M, 1);
        Assert.True(WindhawkSkills.IsFalcon(p));
        CastSelf(env, p, p, WindhawkSkills.WH_HAWK_M, 1);
        Assert.False(WindhawkSkills.IsFalcon(p));
    }

    [Theory]
    [InlineData(WindhawkSkills.WH_HAWKRUSH)]
    [InlineData(WindhawkSkills.WH_HAWKBOOMERANG)]
    [InlineData(WindhawkSkills.WH_WILD_WALK)]
    public void FalconSkillsNeedTheFalcon(int skillId)
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _, falcon: false);
        Assert.False(env.Run(() => SkillImpls.Get(skillId)!.CheckCastBegin(env.Map, p, 1)));
        p.Character.Option |= UnitOption.OptionFalcon;
        Assert.True(env.Run(() => SkillImpls.Get(skillId)!.CheckCastBegin(env.Map, p, 1)));
    }

    [Fact]
    public void HawkRushFollowsNormalBowAttacksWithTheFalcon()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        // rate = CON * 10 / 3 + 1, then + 20% per Nature Friendly level: CON 300 = 1001 + 1001 = always
        p.Status.Con = 300;
        p.Status.Weapon = 11; // W_BOW
        var hp = Combat.Hp(mob);
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, p, mob, 0, 0, 0x41, DamageLevel.Def, env.Clock.NowMs));
        env.Advance(2000);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == WindhawkSkills.WH_HAWKRUSH && n.TargetId == (uint)mob.Id);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);

        // no falcon, or no bow: nothing
        client.Clear();
        p.Character.Option &= ~UnitOption.OptionFalcon;
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, p, mob, 0, 0, 0x41, DamageLevel.Def, env.Clock.NowMs));
        p.Character.Option |= UnitOption.OptionFalcon;
        p.Status.Weapon = 1; // W_DAGGER
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, p, mob, 0, 0, 0x41, DamageLevel.Def, env.Clock.NowMs));
        // a skill's splash (BF_SKILL) does not count as a normal attack
        p.Status.Weapon = 11;
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, p, mob, 0, 0, 0x141, DamageLevel.Def, env.Clock.NowMs));
        env.Advance(2000);
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == WindhawkSkills.WH_HAWKRUSH);
    }

    [Fact]
    public void HawkRushTriggerRateFollowsCon()
    {
        // CON 0: rate 1 (+ 0) = 2 in 1000 rolls; over 2000 tries a handful, far fewer than with CON 150 (501 + 501)
        static int Count(int con)
        {
            var env = new SkillEnv(seed: 7);
            var p = Windhawk(env, 10, 10, out var client);
            var mob = env.AddMob("ORK_WARRIOR", 13, 10);
            p.Skills.Remove(SkillIds.HT_BLITZBEAT); // only Hawk Rush rolls here
            p.Skills.Remove(RangerSkills.RA_WUGSTRIKE);
            p.Status.Con = con;
            p.Status.Weapon = 11;
            var hits = 0;
            for (var i = 0; i < 400; i++)
            {
                client.Clear();
                env.Run(() => WindhawkSkills.NormalAttackTriggers(env.Map, p, mob, env.Clock.NowMs));
                if (client.Of<ZcNotifySkill>().Any(n => n.SkillId == WindhawkSkills.WH_HAWKRUSH)) hits++;
                if (mob.IsDead) mob = env.AddMob("ORK_WARRIOR", 13, 10);
            }
            return hits;
        }
        var low = Count(0);
        var high = Count(150);
        Assert.InRange(low, 0, 10);
        Assert.InRange(high, 360, 400); // rate 1002: every roll of 0..999 passes
    }

    [Fact]
    public void CresciveBoltStacksToThreeCostsMoreSpAndEndsOnKnockback()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 14, 10);
        var s = env.Data.Skills.Get(WindhawkSkills.WH_CRESCIVE_BOLT)!;
        Assert.Equal(65, UnitSkill.Requirement(p, s, 10).Sp);
        for (var i = 1; i <= 4; i++)
        {
            CastDamage(env, p, mob, WindhawkSkills.WH_CRESCIVE_BOLT, 10);
            Assert.Equal(Math.Min(3, i), p.Sc.Get(WindhawkSc.CresciveBolt)!.Val1);
            if (mob.IsDead) mob = env.AddMob("ORK_WARRIOR", 14, 10);
        }
        // 65 + 65 * 60 / 100
        Assert.Equal(104, UnitSkill.Requirement(p, s, 10).Sp);
        // 3 stacks: 28000 + 28000 * 60 / 100
        Assert.Equal(44800, Ratio(WindhawkSkills.WH_CRESCIVE_BOLT, Side(p, 200, 100), Side(p, 99), 10));
        env.Run(() => Knockback.Blown(env.Map, mob, p, 2, -1, BlownFlag.None));
        Assert.False(p.Sc.Has(WindhawkSc.CresciveBolt));

        // the stacks run out after Duration1 (10 s)
        CastDamage(env, p, mob.IsDead ? env.AddMob("ORK_WARRIOR", 14, 10) : mob, WindhawkSkills.WH_CRESCIVE_BOLT, 1);
        Assert.True(p.Sc.Has(WindhawkSc.CresciveBolt));
        env.Advance(10_100);
        Assert.False(p.Sc.Has(WindhawkSc.CresciveBolt));

        CastDamage(env, p, env.AddMob("ORK_WARRIOR", 14, 11), WindhawkSkills.WH_CRESCIVE_BOLT, 1);
        env.Run(() => WindhawkSkills.EndCresciveBolt(env.Map, p)); // clif_parse_WalkToXY
        Assert.False(p.Sc.Has(WindhawkSc.CresciveBolt));
    }

    [Fact]
    public void WildWalkHitsAndSpeedsTheWindhawkUp()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var (flee, speed) = (p.Status.Flee, p.Status.Speed);
        var hp = Combat.Hp(mob);
        CastDamage(env, p, mob, WindhawkSkills.WH_WILD_WALK, 5);
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == WindhawkSkills.WH_WILD_WALK);
        var sce = p.Sc.Get(WindhawkSc.WildWalk)!;
        Assert.Equal((5, 75, 300), (sce.Val1, sce.Val2, sce.Val3)); // (1 + 5 / 2) * 25, 50 + 50 * 5
        Recalc(env, p);
        Assert.Equal(flee + 300, p.Status.Flee);
        Assert.Equal(speed * 40 / 100, p.Status.Speed); // rate 100 - 75 = 25, raised to the floor of 40
        env.Advance(18_000);
        Assert.False(p.Sc.Has(WindhawkSc.WildWalk));
    }

    [Theory]
    [InlineData(1, 25, 100)]
    [InlineData(2, 50, 150)]
    [InlineData(3, 50, 200)]
    [InlineData(4, 75, 250)]
    public void WildWalkValues(int lv, int speedUp, int flee)
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WindhawkSc.WildWalk, 100, lv, 6000));
        var sce = p.Sc.Get(WindhawkSc.WildWalk)!;
        Assert.Equal((speedUp, flee), (sce.Val2, sce.Val3));
    }

    [Fact]
    public void GaleStormHitsEverythingInTheSplash()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client);
        var a = env.AddMob("ORK_WARRIOR", 16, 10);
        var b = env.AddMob("ORK_WARRIOR", 17, 11);
        var far = env.AddMob("ORK_WARRIOR", 25, 10);
        var hp = (Combat.Hp(a), Combat.Hp(b), Combat.Hp(far));
        CastDamage(env, p, a, WindhawkSkills.WH_GALESTORM, 1); // splash 2
        env.Advance(1000);
        Assert.True(a.IsDead || Combat.Hp(a) < hp.Item1);
        Assert.True(b.IsDead || Combat.Hp(b) < hp.Item2);
        Assert.Equal(hp.Item3, Combat.Hp(far));
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == WindhawkSkills.WH_GALESTORM);
    }

    [Fact]
    public void HawkBoomerangHitsWithTheFalcon()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var hp = Combat.Hp(mob);
        CastDamage(env, p, mob, WindhawkSkills.WH_HAWKBOOMERANG, 5);
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == WindhawkSkills.WH_HAWKBOOMERANG);
    }

    [Theory]
    [InlineData(WindhawkSkills.WH_DEEPBLINDTRAP)]
    [InlineData(WindhawkSkills.WH_SOLIDTRAP)]
    [InlineData(WindhawkSkills.WH_SWIFTTRAP)]
    [InlineData(WindhawkSkills.WH_FLAMETRAP)]
    public void TrapsHitEveryHalfSecondAndLastLongerWithAdvancedTrap(int skillId)
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client, advTrap: 3);
        var mob = env.AddMob("ORK_HERO", 13, 10);
        env.Run(() => SkillImpls.Get(skillId)!.CastEndPos2(env.Map, p, 13, 10, 5, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == skillId);
        Assert.Equal(5000 + 3000 * 3, g.Limit); // Duration1 5000 + 3000 * WH_ADVANCED_TRAP
        Assert.Equal(500, g.Interval);
        Assert.Equal(3, env.Data.Skills.Get(skillId)!.GetUnitRange(5)); // 7x7 at level 5
        env.Advance(2600);
        var hits = client.Of<ZcNotifySkill>().Count(n => n.SkillId == skillId && n.TargetId == (uint)mob.Id);
        Assert.InRange(hits, 4, 7); // about one hit every 500 ms
        // gone after 14 s
        env.Advance(12_000);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), x => x.SkillId == skillId);
    }

    [Fact]
    public void TrapsLeaveTheCasterAlone()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client);
        env.Run(() => SkillImpls.Get(WindhawkSkills.WH_FLAMETRAP)!.CastEndPos2(env.Map, p, 11, 10, 5, env.Clock.NowMs, 0));
        var hp = p.Character.Hp;
        env.Advance(1500);
        Assert.Equal(hp, p.Character.Hp);
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == WindhawkSkills.WH_FLAMETRAP);
    }
}
