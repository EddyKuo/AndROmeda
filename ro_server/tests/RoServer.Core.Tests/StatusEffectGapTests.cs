// What statuses do to skill damage and to a unit's values, found by letting rAthena's own formulas run over the same cases
// (docs/4-status/42-coverage/426-rathena-diff.md, §7.4). Every number is worked out from the lines named beside it.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

public sealed class StatusEffectGapTests
{
    private const ScStart Sure = ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef | ScStart.Loaded; // Loaded: the values stay as given

    private static void Give(SkillEnv env, Unit u, string status, int val1, int val2 = 0, int val3 = 0, int val4 = 0) =>
        Assert.True(StatusChange.Start(env.Map, u, u, env.Data.StatusChanges.IdOf(status), 10000, val1, val2, val3, val4, 60000, Sure), status);

    [Theory]
    [InlineData("MO_COMBOFINISH", 5, 4070, "SC_GT_ENERGYGAIN", 1, (100 + 450 + 250 + 1) * 3 / 2)] // ragingthrust.cpp:30-34
    [InlineData("RK_HUNDREDSPEAR", 10, 4054, "SC_DRAGONIC_AURA", 3, (600 + 2000 + 3 * 160) * 2)] // hundredspear.cpp:19-32
    [InlineData("RK_HUNDREDSPEAR", 10, 4054, "SC_CHARGINGPIERCE_COUNT", 10, (600 + 2000) * 2 * 2)]
    [InlineData("SC_FATALMENACE", 10, 4072, "SC_ABYSS_DAGGER", 1, (100 + 1200 + 1 + 300) * 2)] // fatalmenace.cpp:40-51
    [InlineData("SO_CLOUD_KILL", 5, 4067, "SC_DEEP_POISONING_OPTION", 1, (200 + 3) * 2 * 16)] // cloudkill.cpp:19-33
    [InlineData("AG_DESTRUCTIVE_HURRICANE_CLIMAX", 5, 4255, "SC_CLIMAX", 1, 12500)] // destructivehurricane.cpp: no RE_LVL_DMOD
    public void ASkillIsStrongerUnderItsStatus(string skill, int lv, int job, string status, int val1, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: (short)job, baseLv: 200);
        var mob = env.AddMob("GOLEM", 12, 10);
        var ratio = env.Run(() =>
        {
            Give(env, p, status, val1);
            var s = p.Status;
            (s.Str, s.Agi, s.Vit, s.Int, s.Dex, s.Luk) = (1, 1, 1, 1, 1, 1);
            var r = 100;
            SkillImpls.Get(env.Data.Skills.All.First(x => x.Name == skill).Id)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), lv, ref r, 0);
            return r;
        });
        Assert.Equal(expected, ratio);
    }

    [Theory] // BUILDIN_FUNC(percentheal), script.cpp:6062-6093
    [InlineData("SC_EXTREMITYFIST", true, false)]
    [InlineData("SC_NORECOVER_STATE", false, false)]
    [InlineData("SC_BITESCAR", false, true)]
    public void APercentHealOfAScriptKnowsTheStatus(string status, bool heals, bool givesSp)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, baseLv: 100);
        env.Run(() =>
        {
            Give(env, p, status, 1);
            (p.Character.Hp, p.Character.MaxHp, p.Character.Sp, p.Character.MaxSp) = (1, 1000, 1, 100);
            Items.ItemUse.ScriptPercentHeal(env.Map, p, 100, 100);
            return 0;
        });
        Assert.Equal(heals, p.Character.Hp > 1);
        Assert.Equal(givesSp, p.Character.Sp > 1);
    }

    [Fact]
    public void CounterSlashCountsTheThirdJobsLevelOfAFourthJob()
    {
        int Ratio(int job, int jobLevel)
        {
            var env = new SkillEnv();
            var p = env.AddPlayer(10, 10, out _, job: (short)job, baseLv: 200);
            p.Character.JobLevel = (short)jobLevel;
            p.Status.Agi = 1;
            var r = 100;
            SkillImpls.Get(GuillotineCrossSkills.GC_COUNTERSLASH)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(p), 10, ref r, 0);
            return r;
        }
        Assert.Equal(1800 * 200 / 120 + 2 + 50 * 4, Ratio(4059, 50)); // counterslash.cpp:19-25
        Assert.Equal(1800 * 200 / 120 + 2 + 70 * 4, Ratio(4254, 10)); // sd->change_level_4th
    }

    public static TheoryData<string, int[], string, Func<int, int>> PlayerValues => new()
    {
        // status.cpp lines beside each: what status_calc_* makes of the value without the status
        { "SC_BLIND", [1], "Hit", v => v - v * 25 / 100 }, // 7569-7570
        { "SC_BLIND", [1], "Flee", v => v - v * 25 / 100 }, // 7681-7682
        { "SC_FREEZING", [1], "Def", v => v - v * 30 / 100 }, // 7810-7811
        { "SC_FREEZING", [1], "Speed", v => v * 130 / 100 }, // 8106-8107
        { "SC_BURNING", [1], "Mdef2", v => v - v * 25 / 100 }, // 7999-8000
        { "SC_SKA", [1], "Mdef2", _ => 90 }, // 7992-7993
        { "SC_UNIVERSESTANCE", [3, 5], "Str", v => v + 5 }, // 6811-6812
        { "SC_UNIVERSESTANCE", [3, 5], "Luk", v => v + 5 }, // 7159-7160
        { "SC_SUNSTANCE", [3, 5], "Batk", v => v + v * 5 / 100 }, // 7324-7325
        { "SC_BATTLEORDERS", [1], "Dex", v => v + 5 }, // 7050-7051
        { "SC_STOMACHACHE", [3], "Vit", v => v - 3 }, // 6925-6926
        { "SC_ANGELUS", [10, 50], "MaxHp", v => v + 500 }, // 3186-3188: a level 200 Rune Knight without other rates
        { "SC_LUNARSTANCE", [3, 7], "MaxHp", v => v + (int)(v * 7 / 100.0) }, // 3240-3241
        { "SC_HOVERING", [1], "Speed", v => v * 90 / 100 }, // 8171-8172
        { "SC_RUSHWINDMILL", [1], "Speed", v => v * 75 / 100 }, // 8185-8186
        { "SC_CREATINGSTAR", [1], "Speed", v => v * 190 / 100 }, // 8130-8131
        { "SC_SP_SHA", [1, 50], "Speed", v => v * 150 / 100 }, // 8128-8129
        { "SC__LAZINESS", [1], "Speed", v => v * 125 / 100 }, // 8114-8115
        { "SC_DANCING", [312, 0, 1, 0x100], "Speed", v => v * 600 / 100 }, // 8076-8078, without the lesson
    };

    [Theory]
    [MemberData(nameof(PlayerValues))]
    public void AStatusChangesTheValuesOfAPlayer(string status, int[] vals, string field, Func<int, int> expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4054, baseLv: 200);
        var c = p.Character;
        (c.Str, c.Agi, c.Vit, c.Int, c.Dex, c.Luk) = (100, 60, 70, 80, 90, 50);
        p.Inventory.Add(new Items.InventoryItem { NameId = 2372, Amount = 1, Identify = true, Equip = 16 });
        int Value() => (int)typeof(StatusData).GetField(field)!.GetValue(p.Status)!;
        var (before, after) = env.Run(() =>
        {
            StatusNotify.Recalc(p, env.Data);
            var b = Value();
            Give(env, p, status, vals[0], vals.ElementAtOrDefault(1), vals.ElementAtOrDefault(2), vals.ElementAtOrDefault(3));
            StatusNotify.Recalc(p, env.Data);
            return (b, Value());
        });
        Assert.NotEqual(before, expected(before));
        Assert.Equal(expected(before), after);
    }

    [Fact]
    public void TheStarEmperorsStancesAndComfortSpeedTheAttackUp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4239, baseLv: 200);
        env.Run(() =>
        {
            Give(env, p, "SC_STARSTANCE", 3, 8);
            Assert.Equal(8, StatusChangeCalc.AspdBonus(p.Sc)); // status.cpp:8349-8350
            Give(env, p, "SC_STAR_COMFORT", 3);
            Assert.Equal(8 + 9, StatusChangeCalc.AspdBonus(p.Sc)); // 8341-8342
            Give(env, p, "SC_FREEZING", 1);
            Assert.Equal(8 + 9 - 30, StatusChangeCalc.AspdBonus(p.Sc)); // 8313-8314
        });
    }

    [Fact]
    public void AFireWallDoesNotHoldWhatIsUndeadOrOfFire()
    {
        // skill.cpp:2966-2972 and status.cpp:9325-9326: for 2 seconds after the hit damage does not stop them
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 2, baseLv: 50);
        var zombie = env.AddMob("ZOMBIE", 14, 10);
        var poring = env.AddMob("PORING", 16, 10);
        env.Run(() =>
        {
            foreach (var m in new[] { zombie, poring })
                SkillAttack.Attack(env.Map, BattleFlagType.Magic, p, p, m, SkillIds.MG_FIREWALL, 1, env.Map.Now, 0);
            var now = env.Map.Now;
            Assert.True(Combat.IsEndure(env.Map, zombie, now, visible: false));
            Assert.False(Combat.IsEndure(env.Map, zombie, now + 2000, visible: false));
            Assert.False(Combat.IsEndure(env.Map, poring, now, visible: false));
        });
    }

    [Fact]
    public void DeadlyPoisonHurtsAtOnceAndEverySecond()
    {
        // status.cpp:11151-11169 and 14242-14252: 15 % of the HP at once, then 2 + 1 % a second, both only above a quarter
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4013, baseLv: 99);
        var mob = env.AddMob("GOLEM", 14, 10);
        var max = Combat.MaxHp(mob);
        env.Run(() => StatusChange.Start(env.Map, p, mob, Sc.DPoison, 10000, 5, p.Id, 0, 0, 10000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef));
        Assert.Equal(max - max * 15 / 100, Combat.Hp(mob));
        env.Advance(3100);
        Assert.Equal(max - max * 15 / 100 - 3 * (2 + max / 100), Combat.Hp(mob));
        env.Advance(10000);
        Assert.False(mob.Sc.Has(Sc.DPoison));
    }

    [Fact]
    public void ANewStunEndsAFreeze()
    {
        // status.cpp:10667-10675, OPT1 stacking
        var env = new SkillEnv();
        var mob = env.AddMob("GOLEM", 14, 10);
        env.Run(() =>
        {
            StatusChange.Start(env.Map, mob, mob, Sc.Freeze, 10000, 1, 0, 0, 0, 10000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
            StatusChange.Start(env.Map, mob, mob, Sc.Stun, 10000, 1, 0, 0, 0, 5000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
        });
        Assert.False(mob.Sc.Has(Sc.Freeze));
        Assert.True(mob.Sc.Has(Sc.Stun));
        Assert.Equal(env.Data.StatusChanges.Get(Sc.Stun)!.Opt1, mob.Sc.Opt1);
    }

    [Theory]
    [InlineData("SC_CRITICALWOUND", 3, 60, 0)] // status.cpp:11751-11756
    [InlineData("SC_CRITICALWOUND", 8, 60, 0)]
    [InlineData("SC_ARMORCHANGE", 3, 60, -60)] // status.cpp:11766-11779
    [InlineData("SC_REGENERATION", 1, 2, 1)] // status.cpp:11451-11458
    [InlineData("SC_EMERGENCY_MOVE", 1, 25, 0)] // status.cpp:12704-12706
    public void AStatusStartsWithRathenasValues(string status, int val1, int val2, int val3)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 7, baseLv: 99);
        var id = env.Data.StatusChanges.IdOf(status);
        env.Run(() => StatusChange.Start(env.Map, p, p, id, 10000, val1, 0, 0, 0, 60000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef));
        Assert.Equal((val2, val3), (p.Sc.Get(id)!.Val2, p.Sc.Get(id)!.Val3));
    }

    [Theory]
    [InlineData("SC_SOULCURSE", 7, 200)] // battle.cpp:687-700
    [InlineData("SC_BURNT", 3, 500)] // battle.cpp:619-625
    [InlineData("SC_WIDEWEB", 3, 200)] // battle.cpp:612-618
    [InlineData("SC_SOULCURSE", 3, 100)]
    public void AnElementHitsHarderOnATargetWithTheStatus(string status, int element, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 14, 10);
        var id = env.Data.StatusChanges.IdOf(status);
        env.Run(() =>
        {
            StatusChange.Start(env.Map, mob, mob, id, 10000, 1, 0, 0, 0, 60000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
            Assert.True(mob.Sc.Has(id), status);
            Assert.Equal(expected, WeaponAttack.AttrFix(env.Data, new MapBattleRandom(env.Map.Random), 100, element, 0, 1, 0, null, mob.Sc, mob));
            if (status == "SC_WIDEWEB") Assert.False(mob.Sc.Has(id)); // the fire burns it away
        });
    }

    [Fact]
    public void AFireWallStandsLongerUnderAViolentGale()
    {
        // skill.cpp:5790-5793
        long Limit(bool gale)
        {
            var env = new SkillEnv();
            var p = env.AddPlayer(10, 10, out _, job: 2, baseLv: 50);
            return env.Run(() =>
            {
                if (gale) Give(env, p, "SC_VIOLENTGALE", 1, 0, 0);
                return SkillUnits.Place(env.Map, p, SkillIds.MG_FIREWALL, 5, 14, 10, env.Map.Now)!.Limit;
            });
        }
        Assert.Equal(Limit(false) * 3 / 2, Limit(true));
    }

    [Fact]
    public void TenCharmsRaiseTheMasteryDamageAgainstTheElementTheyBeat()
    {
        var env = new SkillEnv(); // battle.cpp:2317-2324
        var p = env.AddPlayer(10, 10, out _, job: 4211, baseLv: 100);
        env.Run(() =>
        {
            for (var i = 0; i < 9; i++) SpiritCharms.Add(env.Map, p, 60000, 10, SpiritCharms.TypeFire);
            Assert.Equal(0, SpiritCharms.MasteryRate(p, 2));
            SpiritCharms.Add(env.Map, p, 60000, 10, SpiritCharms.TypeFire);
            Assert.Equal(30, SpiritCharms.MasteryRate(p, 2)); // fire charms, an earth target
            Assert.Equal(0, SpiritCharms.MasteryRate(p, 3));
        });
    }

    [Fact]
    public void ABlindMonsterOnlySeesTheNextCell()
    {
        // mob.cpp:1894-1897
        bool Attacked(bool blind)
        {
            var env = new SkillEnv();
            var p = env.AddPlayer(10, 10, out _, job: 7, baseLv: 99);
            var mob = env.AddMob("KOBOLD_1", 15, 10);
            if (blind) env.Run(() => StatusChange.Start(env.Map, mob, mob, Sc.Blind, 10000, 1, 0, 0, 0, 60000, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef));
            env.Run(() => MobAi.SubHard(env.Map, mob, env.Map.Now));
            return mob.TargetId == p.Id;
        }
        Assert.True(Attacked(false));
        Assert.False(Attacked(true));
    }

    [Fact]
    public void AnAsuraStrikeOnNothingStillCostsEverything()
    {
        // skill.cpp:5189-5222
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 15, baseLv: 99);
        env.Learn(p, SkillIds.MO_EXTREMITYFIST, 5);
        var mob = env.AddMob("GOLEM", 13, 10);
        env.Run(() =>
        {
            p.Character.Sp = 500;
            for (var i = 0; i < 5; i++) SpiritBalls.Add(env.Map, p, 600_000, 5);
            Give(env, p, "SC_EXPLOSIONSPIRITS", 1, 100);
        });
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, SkillIds.MO_EXTREMITYFIST, 5)));
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, Combat.Hp(mob), 0)); // it dies during the cast
        env.Advance(2500);
        Assert.Equal(0, p.Character.Sp);
        Assert.Equal(0, SpiritBalls.Count(p));
        Assert.True(p.Sc.Has(MonkSc.ExtremityFist));
        Assert.False(p.Sc.Has(MonkSc.ExplosionSpirits));
    }

    [Fact]
    public void EndowsAndFortuneRaiseTheBonusesOfAPlayer()
    {
        // status.cpp:4828-4835 and 4863-4866, RENEWAL
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 9, baseLv: 99);
        env.Run(() =>
        {
            Give(env, p, "SC_FIREWEAPON", 5);
            Give(env, p, "SC_FORTUNE", 10, 100);
        });
        var b = env.Data.Status.Calc(p).Bonus;
        Assert.Equal((5, 0, 20), (b.MagicAtkEle[3], b.MagicAtkEle[1], b.CritAtkRate));
    }

    [Fact]
    public void TheLessonOfABardRaisesTheMaximumOfHisSp()
    {
        var env = new SkillEnv(); // status.cpp:3358-3359
        var p = env.AddPlayer(10, 10, out _, job: 19, baseLv: 99, intStat: 50);
        p.Character.Sex = "M";
        var before = env.Data.Status.Calc(p).MaxSp;
        p.Skills[SkillIds.BA_MUSICALLESSON] = 10;
        Assert.InRange(env.Data.Status.Calc(p).MaxSp, before * 11 / 10, before * 11 / 10 + 1);
    }

    [Theory]
    [InlineData(SkillIds.TF_STEAL, false)] // unit.cpp:2542-2559: beginning a skill ends the cloaking
    [InlineData(SkillIds.TF_POISON, false)]
    [InlineData(0, true)]
    public void ASkillShowsACloakedAssassin(int skillId, bool stays)
    {
        var env = new SkillEnv();
        var p = AssassinSkillTests.Assassin(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.AS_CLOAKING, 10, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(Sc.Cloaking));
        if (skillId != 0) env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, skillId, 1));
        Assert.Equal(stays, p.Sc.Has(Sc.Cloaking));
    }

    [Fact]
    public void AMonstersCloakingOutlastsItsSkills()
    {
        var env = new SkillEnv(); // status.cpp:11277-11283: monster_cloak_check_type 4
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, Sc.Cloaking, 100, 10, 30_000));
        Assert.Equal(4, mob.Sc.Get(Sc.Cloaking)!.Val4);
    }

    [Fact]
    public void TheNewMoonEndsWithTheSeventhAttack()
    {
        var env = new SkillEnv(); // battle.cpp:7212-7213, status.cpp:12729-12733
        var p = env.AddPlayer(10, 10, out _, job: 4239, baseLv: 99);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, StarEmperorSc.NewMoon, 100, 5, 60_000));
        for (var i = 0; i < 6; i++) env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Clock.NowMs));
        Assert.True(p.Sc.Has(StarEmperorSc.NewMoon));
        env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Clock.NowMs));
        Assert.False(p.Sc.Has(StarEmperorSc.NewMoon));
    }
}
