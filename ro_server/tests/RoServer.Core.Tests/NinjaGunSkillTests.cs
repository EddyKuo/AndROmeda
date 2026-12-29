using System.Reflection;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// Gunslinger / Rebellion and Ninja / Kagerou / Oboro skills (Skills/GunslingerSkills.cs, RebellionSkills.cs, NinjaSkills.cs,
/// KagerouOboroSkills.cs, NinjaGunHooks.cs). Expected values follow the rathena files cited in those headers (commit 1c33058);
/// the arithmetic is in the comments.
/// </summary>
public sealed class NinjaGunSkillTests
{
    private const short JobGunslinger = 24, JobNinja = 25, JobKagerou = 4211, JobOboro = 4212, JobRebellion = 4215;

    private static BattleUnit Side(Unit u, int level, BlType type = BlType.Pc, int size = 1, StatusData? st = null) =>
        new(u, type, st ?? new StatusData(), level, 0, 0, 1, size);

    private static int Ratio(int skillId, int lv, BattleUnit src, BattleUnit target)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, 0);
        return ratio;
    }

    private static IEnumerable<(string Name, int Id)> Constants(Type t, params string[] prefixes) =>
        t.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(int) && prefixes.Any(f.Name.StartsWith))
            .Select(f => (f.Name, (int)f.GetRawConstantValue()!));

    private static IEnumerable<(string Name, int Id)> AllSkills() =>
        Constants(typeof(GunslingerSkills), "GS_").Concat(Constants(typeof(NinjaSkills), "NJ_"))
            .Concat(Constants(typeof(RebellionSkills), "RL_")).Concat(Constants(typeof(KagerouOboroSkills), "KO_", "KG_", "OB_"));

    [Fact]
    public void IdsMatchTheSkillDb()
    {
        var env = new SkillEnv();
        var all = AllSkills().ToList();
        Assert.Equal(22 + 23 + 21 + 29, all.Count);
        foreach (var (name, id) in all) Assert.Equal(id, env.Data.Skills.IdOf(name));
    }

    [Fact]
    public void EveryActiveSkillHasAnImpl()
    {
        // passives: GS_SINGLEACTION, GS_SNAKEEYE, NJ_TOBIDOUGU, NJ_NINPOU, KO_RIGHT, KO_LEFT; OB_OBOROGENSOU_TRANSITION_ATK is the
        // follow-up hit of SC_GENSOU (KagerouOboroSkills.Gensou, no impl of its own)
        int[] passive = [GunslingerSkills.GS_SINGLEACTION, GunslingerSkills.GS_SNAKEEYE, NinjaSkills.NJ_TOBIDOUGU, NinjaSkills.NJ_NINPOU,
            KagerouOboroSkills.KO_RIGHT, KagerouOboroSkills.KO_LEFT, KagerouOboroSkills.OB_OBOROGENSOU_TRANSITION_ATK];
        var missing = AllSkills().Where(s => !passive.Contains(s.Id) && SkillImpls.Get(s.Id) is null).Select(s => s.Name).ToList();
        Assert.Empty(missing);
    }

    // RE_LVL_DMOD is ratio * level / 100 (or / 120); level 100 leaves the 100-based ones alone.
    [Theory]
    [InlineData(GunslingerSkills.GS_TRIPLEACTION, 10, 600)] // 100 + 50 * 10
    [InlineData(GunslingerSkills.GS_TRACKING, 10, 1200)] // 100 + 100 * 11
    [InlineData(GunslingerSkills.GS_RAPIDSHOWER, 10, 1000)] // 100 + 400 + 500
    [InlineData(GunslingerSkills.GS_DUST, 10, 600)]
    [InlineData(GunslingerSkills.GS_DESPERADO, 10, 550)] // 100 + 50 * 9
    [InlineData(NinjaSkills.NJ_SYURIKEN, 10, 150)]
    [InlineData(NinjaSkills.NJ_KUNAI, 5, 500)]
    [InlineData(NinjaSkills.NJ_HUUMA, 5, 1200)] // 100 - 150 + 1250
    [InlineData(NinjaSkills.NJ_TATAMIGAESHI, 5, 300)] // (100 + 50) * 2
    [InlineData(NinjaSkills.NJ_KASUMIKIRI, 10, 300)]
    [InlineData(NinjaSkills.NJ_KIRIKAGE, 5, 800)] // 100 - 50 + 750
    [InlineData(NinjaSkills.NJ_KOUENKA, 10, 90)]
    [InlineData(NinjaSkills.NJ_KAENSIN, 10, 50)]
    [InlineData(NinjaSkills.NJ_BAKUENRYU, 5, 900)] // 100 + 50 + 750
    [InlineData(NinjaSkills.NJ_HYOUSENSOU, 10, 70)]
    [InlineData(NinjaSkills.NJ_HYOUSYOURAKU, 5, 350)]
    [InlineData(NinjaSkills.NJ_HUUJIN, 10, 150)]
    [InlineData(NinjaSkills.NJ_RAIGEKISAI, 5, 600)]
    [InlineData(NinjaSkills.NJ_KAMAITACHI, 5, 600)]
    [InlineData(RebellionSkills.RL_MASS_SPIRAL, 5, 1000)]
    [InlineData(RebellionSkills.RL_S_STORM, 5, 2700)] // 1700 + 1000
    [InlineData(RebellionSkills.RL_FIREDANCE, 5, 700)] // 100 + 100 + 500 (no Desperado)
    [InlineData(RebellionSkills.RL_H_MINE, 5, 1200)] // 200 + 1000 without Flicker
    [InlineData(RebellionSkills.RL_R_TRIP, 5, 1750)]
    [InlineData(RebellionSkills.RL_D_TAIL, 5, 1500)] // 500 + 1000
    [InlineData(RebellionSkills.RL_FIRE_RAIN, 5, 5000)] // 3500 + 1500
    [InlineData(RebellionSkills.RL_AM_BLAST, 5, 5000)]
    [InlineData(RebellionSkills.RL_HAMMER_OF_GOD, 5, 500)] // not a player: no coins
    [InlineData(RebellionSkills.RL_R_TRIP_PLUSATK, 5, 1800)] // 300 + 1500
    [InlineData(KagerouOboroSkills.KO_SETSUDAN, 5, 500)]
    [InlineData(KagerouOboroSkills.KO_HUUMARANKA, 5, 750)]
    [InlineData(KagerouOboroSkills.KO_MAKIBISHI, 5, 100)]
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(expected, Ratio(skillId, lv, Side(mob, 100), Side(mob, 99)));
    }

    [Fact]
    public void SlugShotScalesWithSizeAndHitRateWithDistance()
    {
        var env = new SkillEnv();
        var a = env.AddMob("PORING", 10, 10);
        var b = env.AddMob("PORING", 16, 10);
        Assert.Equal(18000, Ratio(RebellionSkills.RL_SLUGSHOT, 5, Side(a, 100), Side(b, 99, BlType.Mob, size: 1))); // 6000 * 3
        Assert.Equal(40000, Ratio(RebellionSkills.RL_SLUGSHOT, 5, Side(a, 100), Side(b, 99, BlType.Pc, size: 2))); // 10000 * 4
        var hit = 100;
        SkillImpls.Get(RebellionSkills.RL_SLUGSHOT)!.ModifyHitRate(Side(a, 100), Side(b, 99), 5, ref hit);
        Assert.Equal(100 - 6 * 3, hit); // (11 - lv) * (6 - 3)
    }

    [Fact]
    public void JyumonjikiriAddsBaseLevelOnAMarkedTarget()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(1000, Ratio(KagerouOboroSkills.KO_JYUMONJIKIRI, 5, Side(mob, 120), Side(mob, 99))); // 1000 * 120 / 120
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, KagerouOboroSc.Jyumonjikiri, 100, 5, 10000));
        Assert.Equal(1600, Ratio(KagerouOboroSkills.KO_JYUMONJIKIRI, 5, Side(mob, 120), Side(mob, 99))); // + 5 * 120
        var d = new DamageData { Div = 2 };
        SkillImpls.Get(KagerouOboroSkills.KO_JYUMONJIKIRI)!.ModifyDamageData(d, Side(mob, 120), Side(mob, 99), 5);
        Assert.Equal(-2, d.Div);
    }

    [Fact]
    public void CharmsStackExpireAndChangeElement()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobKagerou, baseLv: 100);
        env.Run(() => { for (var i = 0; i < 3; i++) SpiritCharms.Add(env.Map, p, 5000, SpiritCharms.Max, SpiritCharms.TypeWater); });
        Assert.Equal(3, SpiritCharms.Count(p));
        Assert.Equal(SpiritCharms.TypeWater, SpiritCharms.Type(p));
        Assert.Contains(client.Of<ZcSpiritsAttribute>(), z => z.Type == SpiritCharms.TypeWater && z.Num == 3);
        Assert.Null(SpiritCharms.Endow(p));
        // a charm of another element replaces them (pc_addspiritcharm)
        env.Run(() => SpiritCharms.Add(env.Map, p, 5000, SpiritCharms.Max, SpiritCharms.TypeFire));
        Assert.Equal(1, SpiritCharms.Count(p));
        Assert.Equal(SpiritCharms.TypeFire, SpiritCharms.Type(p));
        env.Run(() => { for (var i = 0; i < 12; i++) SpiritCharms.Add(env.Map, p, 5000, SpiritCharms.Max, SpiritCharms.TypeFire); });
        Assert.Equal(SpiritCharms.Max, SpiritCharms.Count(p));
        Assert.Equal(SpiritCharms.TypeFire, SpiritCharms.Endow(p));
        env.Advance(6000);
        Assert.Equal(0, SpiritCharms.Count(p));
        Assert.Equal(SpiritCharms.TypeNone, SpiritCharms.Type(p));
    }

    [Fact]
    public void CharmSkillsAddTheirElementAndBoostTheNinjaSpells()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKagerou, baseLv: 100);
        var mob = env.AddMob("PORING", 12, 10);
        var impl = SkillImpls.Get(KagerouOboroSkills.KO_KAZEHU_SEIRAN)!;
        for (var i = 0; i < 4; i++) env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Equal(4, SpiritCharms.Count(p));
        Assert.Equal(SpiritCharms.TypeWind, SpiritCharms.Type(p));
        Assert.Equal(150 + 40, Ratio(NinjaSkills.NJ_HUUJIN, 10, Side(p, 100), Side(mob, 99))); // + 10 per wind charm
        Assert.Equal(600 + 400, Ratio(NinjaSkills.NJ_KAMAITACHI, 5, Side(p, 100), Side(mob, 99))); // + 100 per wind charm
        Assert.Equal(100 + 800 - 100, Ratio(KagerouOboroSkills.KO_KAIHOU, 1, Side(p, 100), Side(mob, 99))); // -100 + 200 * 4
        Assert.Equal(SpiritCharms.TypeWind, NinjaGunHooks.MagicElement(p, KagerouOboroSkills.KO_KAIHOU, null, 1, 0));
        // ten of the same element: the castbegin check refuses
        for (var i = 0; i < 6; i++) env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.False(env.Run(() => impl.CheckCastBegin(env.Map, p, 1)));
        Assert.True(env.Run(() => SkillImpls.Get(KagerouOboroSkills.KO_KAHU_ENTEN)!.CheckCastBegin(env.Map, p, 1)));
        // Kaihou and Zenkai need charms
        env.Run(() => SpiritCharms.Del(env.Map, p, 10, SpiritCharms.TypeWind));
        Assert.False(env.Run(() => SkillImpls.Get(KagerouOboroSkills.KO_KAIHOU)!.CheckCastBegin(env.Map, p, 1)));
        Assert.False(env.Run(() => SkillImpls.Get(KagerouOboroSkills.KO_ZENKAI)!.CheckCastBegin(env.Map, p, 1)));
    }

    [Fact]
    public void ZenkaiTakesTheCharmsIntoItsField()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKagerou, baseLv: 100);
        env.Run(() => { for (var i = 0; i < 3; i++) SpiritCharms.Add(env.Map, p, 60000, SpiritCharms.Max, SpiritCharms.TypeFire); });
        env.Run(() => SkillImpls.Get(KagerouOboroSkills.KO_ZENKAI)!.CastEndPos2(env.Map, p, 14, 10, 1, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == KagerouOboroSkills.KO_ZENKAI);
        Assert.Equal(3, g.Val1);
        Assert.Equal(SpiritCharms.TypeFire, g.Val2);
        Assert.Equal(18000, g.Limit); // 6000 * charms
        Assert.Equal(0, SpiritCharms.Count(p));
    }

    [Fact]
    public void GunslingerStatusesChangeTheStats()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobGunslinger, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, GunslingerSc.GatlingFever, 100, 10, 60000));
        var gf = p.Sc.Get(GunslingerSc.GatlingFever)!;
        Assert.Equal((200, 120, 50), (gf.Val2, gf.Val3, gf.Val4)); // ASPD 20 lv, ATK 20 + 10 lv, FLEE 5 lv
        Assert.Equal(0, NinjaGunHooks.Batk(p.Sc)); // equip ATK in Renewal (battle.cpp:4571-4572)
        Assert.Equal(120, GunslingerSkills.EquipAtk(p.Sc));
        Assert.Equal(100, NinjaGunHooks.Slow(p.Sc));
        Assert.Equal(10, NinjaGunHooks.AspdBonus(p.Sc));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, GunslingerSc.Increasing, 100, 1, 60000));
        var s = new StatusData { Agi = 10, Dex = 10 };
        NinjaGunHooks.Stats(p.Sc, s);
        Assert.Equal((14, 14), (s.Agi, s.Dex));
        // Madness Canceller toggles off when cast again
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, GunslingerSc.MadnessCancel, 100, 1, 60000));
        Assert.True(p.Sc.Has(GunslingerSc.MadnessCancel));
        Assert.Equal(20, NinjaGunHooks.AspdFixed(p.Sc, 0));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, GunslingerSc.MadnessCancel, 100, 1, 60000));
        Assert.False(p.Sc.Has(GunslingerSc.MadnessCancel));
    }

    [Fact]
    public void GlitteringAndRichsCoinAddCoins()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        env.Run(() => SkillImpls.Get(RebellionSkills.RL_RICHS_COIN)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Equal(10, p.SkillState.SpiritBall);
        Assert.False(env.Run(() => SkillImpls.Get(GunslingerSkills.GS_GLITTERING)!.CheckCastBegin(env.Map, p, 5)));
    }

    [Fact]
    public void NinjaStatusesBlockAndBuff()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobNinja, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, NinjaSc.Nen, 100, 5, 60000));
        var s = new StatusData { Str = 10, Int = 10 };
        NinjaGunHooks.Stats(p.Sc, s);
        Assert.Equal((15, 15), (s.Str, s.Int));
        // Tatamigaeshi stops long range weapon hits, not melee ones
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, NinjaSc.Tatamigaeshi, 100, 1, 60000));
        Assert.True(NinjaGunHooks.BlockDamage(p, 0x01 | 0x40, 0));
        Assert.False(NinjaGunHooks.BlockDamage(p, 0x01 | 0x10, 0));
        // Utsusemi lv 5 blocks (5 + 1) / 2 = 3 weapon hits
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, NinjaSc.Utsusemi, 100, 5, 60000));
        for (var i = 0; i < 3; i++) Assert.True(env.Run(() => NinjaGunHooks.BlockDamage(p, 0x01 | 0x10, 0)));
        Assert.False(p.Sc.Has(NinjaSc.Utsusemi));
    }

    [Fact]
    public void SuitonSlowsEnemiesAndEndsOffTheField()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobNinja, baseLv: 99);
        var mob = env.AddMob("PORING", 14, 10);
        env.Run(() => SkillImpls.Get(NinjaSkills.NJ_SUITON)!.CastEndPos2(env.Map, p, 14, 10, 10, env.Clock.NowMs, 0));
        env.Advance(200);
        var su = mob.Sc.Get(NinjaSc.Suiton);
        Assert.NotNull(su);
        Assert.Equal((50, 8), (su!.Val3, su.Val2)); // 3 * ((10 + 1) / 3) - 1 AGI
        Assert.Equal(50, NinjaGunHooks.Slow(mob.Sc));
        env.Run(() => { Knockback.MovePos(env.Map, mob, 25, 25, true, false); NinjaGunHooks.OnOut(env.Map, mob); });
        Assert.False(mob.Sc.Has(NinjaSc.Suiton));
    }

    [Fact]
    public void ZenyThrowsAreMiscDamage()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobNinja, baseLv: 99);
        p.Character.Zeny = 1_000_000;
        var mob = env.AddMob("PORING", 11, 10);
        var src = Side(p, 99);
        src = src with { Player = p };
        int div = 1, flag = 0;
        var cost = env.Data.Skills.Get(NinjaSkills.NJ_ZENYNAGE)!.Require.Zeny[9];
        var d = NinjaGunHooks.MiscDamage(src, Side(mob, 99, BlType.Mob), env.Data, new FuncBattleRandom(n => n / 2), NinjaSkills.NJ_ZENYNAGE, 10, ref div, ref flag);
        Assert.InRange(d!.Value, cost, 2L * cost); // zeny + rnd(0, zeny)
        Assert.True(NinjaGunHooks.KeepsZeny(NinjaSkills.NJ_ZENYNAGE));
        var mucha = env.Data.Skills.Get(KagerouOboroSkills.KO_MUCHANAGE)!.Require.Zeny[9];
        var m = NinjaGunHooks.MiscDamage(src, Side(mob, 99, BlType.Mob), env.Data, new FuncBattleRandom(n => n / 2), KagerouOboroSkills.KO_MUCHANAGE, 10, ref div, ref flag);
        Assert.InRange(m!.Value, mucha / 4, mucha / 2); // rnd(zeny / 2, zeny), halved without Throwing Mastery
        Assert.Null(NinjaGunHooks.MiscDamage(src, Side(mob, 99), env.Data, new FuncBattleRandom(n => n / 2), GunslingerSkills.GS_FLING, 1, ref div, ref flag));
    }

    [Fact]
    public void CrimsonMarkerUsesThreeSlotsAndFreesThem()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        var mobs = Enumerable.Range(0, 4).Select(i => env.AddMob("PORING", 12 + i, 10)).ToList();
        var impl = SkillImpls.Get(RebellionSkills.RL_C_MARKER)!;
        foreach (var m in mobs) env.Run(() => impl.CastEndNoDamageId(env.Map, p, m, 3, env.Clock.NowMs, 0));
        Assert.Equal(3, mobs.Count(m => m.Sc.Has(RebellionSc.CMarker)));
        Assert.False(mobs[3].Sc.Has(RebellionSc.CMarker));
        Assert.Equal(p.Id, mobs[0].Sc.Get(RebellionSc.CMarker)!.Val2);
        var s = new StatusData { Flee = 50 };
        NinjaGunHooks.Derived(mobs[0].Sc, s);
        Assert.Equal(40, s.Flee);
        env.Run(() => StatusChange.End(env.Map, mobs[0], RebellionSc.CMarker));
        Assert.DoesNotContain(mobs[0].Id, RebellionSkills.MarkersOf(p));
        // never on oneself
        Assert.False(NinjaGunHooks.Check(env.Map, p, p, RebellionSc.CMarker) ?? true);
    }

    [Fact]
    public void RebellionStatusValues()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        p.SkillState.SpiritBallOld = 4;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RebellionSc.PAlter, 100, 5, 60000));
        Assert.True(p.Sc.Has(RebellionSc.PAlter));
        Assert.Equal(40, NinjaGunHooks.Watk(p.Sc)); // 10 n
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RebellionSc.HeatBarrel, 100, 5, 60000));
        Assert.False(p.Sc.Has(RebellionSc.HeatBarrel)); // status.yml: Heat Barrel fails under Platinum Alter
        // (sc.LastEffect keeps it failing right after Platinum Alter ends too, so a second gunner checks the values)
        var q = env.AddPlayer(12, 12, out _, job: JobRebellion, baseLv: 99);
        q.SkillState.SpiritBallOld = 4;
        env.Run(() => StatusChange.ScStart1(env.Map, q, q, RebellionSc.HeatBarrel, 100, 5, 60000));
        var hb = q.Sc.Get(RebellionSc.HeatBarrel)!;
        Assert.Equal((20, 64, 50), (hb.Val2, hb.Val3, hb.Val4)); // 5n, (6 + 2 lv) n, 25 + 5 lv
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.Start(env.Map, p, mob, RebellionSc.BTrap, 10000, 3, 0, 0, 0, 10000, ScStart.NoAvoid));
        Assert.Equal(75, NinjaGunHooks.Slow(mob.Sc)); // 25 lv
    }

    [Fact]
    public void FireRainLaysAWaveOfUnits()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        env.Run(() => SkillImpls.Get(RebellionSkills.RL_FIRE_RAIN)!.CastEndPos2(env.Map, p, 15, 10, 1, env.Clock.NowMs, 0));
        // each wave lasts 100 ms (Duration1), the next comes 80 ms later
        var seen = new HashSet<(int, int)>();
        for (var t = 0; t < 10; t++)
        {
            foreach (var g in SkillUnits.Groups(env.Map).Where(g => g.SkillId == RebellionSkills.RL_FIRE_RAIN))
                foreach (var u in g.Units) seen.Add((u.X, u.Y));
            env.Advance(80);
        }
        // lv + 5 + 1 waves, three cells across each (firerain_unit_pos, skill.cpp:14391-14416; the M6-3 comparison
        // with rAthena showed 33 units for level 5)
        Assert.Equal(21, seen.Count);
        Assert.Equal(Enumerable.Range(10, 7).ToHashSet(), seen.Select(c => c.Item1).ToHashSet()); // walking east from the caster
        Assert.Equal(new HashSet<int> { 9, 10, 11 }, seen.Select(c => c.Item2).ToHashSet());
    }

    [Fact]
    public void KagerouOboroStatusValues()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobOboro, baseLv: 99); // a female Oboro, built directly
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Meikyousisui, 100, 5, 5000));
        var mk = p.Sc.Get(KagerouOboroSc.Meikyousisui)!;
        Assert.Equal((10, 5), (mk.Val2, mk.Val3)); // 2 lv % HP, lv % SP each second
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Izayoi, 100, 5, 5000));
        Assert.Equal(125, NinjaGunHooks.Matk(p.Sc) - (p.Sc.Get(KagerouOboroSc.Zangetsu)?.Val3 ?? 0)); // 25 lv
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Kyougaku, 100, 5, 5000));
        var k = p.Sc.Get(KagerouOboroSc.Kyougaku)!.Val2;
        Assert.InRange(k, 10, 14); // 2 lv + rnd(lv)
        var s = new StatusData { Str = 50, Luk = 50 };
        NinjaGunHooks.Stats(p.Sc, s);
        Assert.Equal((50 - k, 50 - k), (s.Str, s.Luk));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Kagemusya, 100, 3, 5000));
        Assert.Equal(20, p.Sc.Get(KagerouOboroSc.Kagemusya)!.Val2);
        // Kagemusya adds 20% to the Kagerou / Oboro ratios
        Assert.Equal(900, Ratio(KagerouOboroSkills.KO_HUUMARANKA, 5, Side(p, 100), Side(p, 99))); // 750 * 1.2
    }

    [Fact]
    public void OboroCastsZangetsuAndShowsTheSwing()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobOboro, baseLv: 99);
        env.Run(() => SkillImpls.Get(KagerouOboroSkills.OB_ZANGETSU)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(KagerouOboroSc.Zangetsu));
        Assert.NotEmpty(client.Of<ZcNotifySkill>());
        Assert.NotEqual(0, NinjaGunHooks.Batk(p.Sc)); // ± level / 3 + 20 or 30 lv
    }

    [Fact]
    public void MakibishiAndKaensinPlaceUnitsAroundTheCaster()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKagerou, baseLv: 99);
        env.Run(() => SkillImpls.Get(KagerouOboroSkills.KO_MAKIBISHI)!.CastEndPos2(env.Map, p, 10, 10, 3, env.Clock.NowMs, 0));
        var makibishi = SkillUnits.Groups(env.Map).Where(g => g.SkillId == KagerouOboroSkills.KO_MAKIBISHI).ToList();
        Assert.Equal(5, makibishi.Count); // lv + 2
        Assert.All(makibishi, g => Assert.All(g.Units, u => Assert.True(Math.Abs(u.X - 10) <= 1 && Math.Abs(u.Y - 10) <= 1)));
    }

    [Fact]
    public void FourColorsCharmNeedsTenCharmsAndGivesTheirPower()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4304 /* JOB_SHINKIRO */, baseLv: 200);
        var impl = SkillImpls.Get(ShinkiroSkills.SS_FOUR_CHARM)!;
        env.Run(() => { for (var i = 0; i < 9; i++) SpiritCharms.Add(env.Map, p, 60000, SpiritCharms.Max, SpiritCharms.TypeWater); });
        Assert.False(env.Run(() => impl.CheckCastBegin(env.Map, p, 1))); // skill.cpp:8934-8939: a full set
        env.Run(() => SpiritCharms.Add(env.Map, p, 60000, SpiritCharms.Max, SpiritCharms.TypeWater));
        Assert.True(env.Run(() => impl.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(ShinkiroSc.WaterCharmPower));
        Assert.Equal(SpiritCharms.Max, SpiritCharms.Count(p)); // the charms stay
    }
}
