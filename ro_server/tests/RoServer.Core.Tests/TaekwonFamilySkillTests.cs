using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// The Taekwon family (TK_, SG_, SL_, SJ_, SP_), the Doram (SU_) and the Spirit Handler (SH_) skills:
/// Skills/TaekwonSkills.cs, SoulLinkerSkills.cs, StarEmperorSkills.cs, SoulReaperSkills.cs, SummonerSkills.cs,
/// SpiritHandlerSkills.cs. Expected values follow rathena (commit 1c33058) as cited in those files.
/// </summary>
public sealed class TaekwonFamilySkillTests
{
    private static readonly string[] Prefixes = ["TK_", "SG_", "SL_", "SJ_", "SP_", "SU_", "SH_"];

    private static BattleUnit Side(Unit u, int level, StatusData? s = null) => new(u, BlType.Pc, s ?? new StatusData(), level, 0, 0, 1, 1);

    [Fact]
    public void EveryActiveSkillOfTheseJobsIsRegistered()
    {
        var env = new SkillEnv();
        var missing = new List<string>();
        foreach (var sk in env.Data.Skills.All)
        {
            if (!Prefixes.Any(sk.Name.StartsWith) || sk.Inf == 0) continue; // passives have no impl in rathena either
            if (sk.Id == SummonerSkills.SU_SV_ROOTTWIST_ATK) continue; // only the Root Twist timer casts it (skill.cpp:3898-3907)
            if (SkillImpls.Get(sk.Id) is null) missing.Add(sk.Name);
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void StatusIdsMatchTheDatabase()
    {
        var sc = new SkillEnv().Data.StatusChanges;
        Assert.Equal(TaekwonSc.Run, sc.IdOf("RUN"));
        Assert.Equal(TaekwonSc.Spirit, sc.IdOf("SPIRIT"));
        Assert.Equal(TaekwonSc.Warm, sc.IdOf("WARM"));
        Assert.Equal(StarEmperorSc.LunarStance, sc.IdOf("LUNARSTANCE"));
        Assert.Equal(StarEmperorSc.GravityControl, sc.IdOf("GRAVITYCONTROL"));
        Assert.Equal(SoulReaperSc.SoulEnergy, sc.IdOf("SOULENERGY"));
        Assert.Equal(SoulReaperSc.SoulCurse, sc.IdOf("SOULCURSE"));
        Assert.Equal(SummonerSc.TunaParty, sc.IdOf("TUNAPARTY"));
        Assert.Equal(SummonerSc.DoramSvsp, sc.IdOf("DORAM_SVSP"));
        Assert.Equal(SpiritHandlerSc.Hogogong, sc.IdOf("HOGOGONG"));
        Assert.Equal(SpiritHandlerSc.BlessingOfMCDebuff, sc.IdOf("BLESSING_OF_M_C_DEBUFF"));
    }

    [Fact]
    public void SkillIdsMatchTheDatabase()
    {
        var env = new SkillEnv();
        foreach (var t in new[] { typeof(TaekwonSkills), typeof(SoulLinkerSkills), typeof(StarEmperorSkills), typeof(SoulReaperSkills),
                     typeof(SummonerSkills), typeof(SpiritHandlerSkills) })
            foreach (var f in t.GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(int) && Prefixes.Any(f.Name.StartsWith)))
                Assert.Equal((int)f.GetRawConstantValue()!, env.Data.Skills.IdOf(f.Name));
    }

    // Level 200 sides: RE_LVL_DMOD(100) doubles the ratio.
    [Theory]
    [InlineData(SoulReaperSkills.SP_SPA, 5, 3500)] // (100 + 400 + 250*5) * 2
    [InlineData(SummonerSkills.SU_PICKYPECK, 5, 700)] // 100 + 100 + 500, target at full HP
    [InlineData(SummonerSkills.SU_BITE, 1, 200)] // 100 + 100
    [InlineData(SpiritHandlerSkills.SH_HYUN_ROK_CANNON, 5, 25400)] // (100 - 100 + 1450 + 2250*5) * 2
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(mob, 200), Side(mob, 99), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void SoulBallsAddCapAndRefreshTheEnergyStatus()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        env.Run(() => SoulBalls.Add(env.Map, p, 3, 5));
        Assert.Equal(3, p.SkillState.SoulBall);
        Assert.True(p.Sc.Has(SoulReaperSc.SoulEnergy));
        env.Run(() => SoulBalls.Add(env.Map, p, 10, 5));
        Assert.Equal(5, p.SkillState.SoulBall);
        env.Run(() => SoulBalls.Del(env.Map, p, 5));
        Assert.Equal(0, p.SkillState.SoulBall);
        Assert.False(p.Sc.Has(SoulReaperSc.SoulEnergy));
        Assert.True(SoulReaperSkills.UsesSouls(SoulReaperSkills.SP_KAUTE));
        Assert.False(SoulReaperSkills.UsesSouls(SoulReaperSkills.SP_SOULREVOLVE));
    }

    [Fact]
    public void SoulStatusValues()
    {
        int v2 = 0, v3 = 0, v4 = 0, tt = 0;
        long tick = 60000;
        SoulReaperSkills.StartValues(SoulReaperSc.SoulGolem, 5, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal((300, 40), (v2, v3)); // 60*lv, 15+5*lv
        v2 = 3; tick = 2000;
        SoulReaperSkills.StartValues(SoulReaperSc.SoulCollect, 1, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal((14, 2000, StatusChange.Infinite), (v2, tt, tick)); // 5 + 3 * SP_SOULENERGY
    }

    [Fact]
    public void TunaPartyShieldTakesTheDamageFirst()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, SummonerSc.TunaParty, 100, 1, 60000));
        var sce = mob.Sc.Get(SummonerSc.TunaParty)!;
        sce.Val2 = 100;
        long dmg = 60;
        env.Run(() => SummonerSkills.TunaShield(env.Map, mob, ref dmg));
        Assert.Equal(0, dmg);
        dmg = 70;
        env.Run(() => SummonerSkills.TunaShield(env.Map, mob, ref dmg));
        Assert.Equal(30, dmg);
        Assert.False(mob.Sc.Has(SummonerSc.TunaParty));
    }

    [Fact]
    public void StoopCutsDamageByNinetyPercent()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, SummonerSc.SuStoop, 100, 1, 60000));
        Assert.Equal(100, TaekwonHooks.TargetDamage(mob, 1000));
    }

    [Fact]
    public void SummonerValues()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        int v2 = 0, v3 = 0, v4 = 0, tt = 0;
        long tick = 10000;
        SummonerSkills.StartValues(env.Map, null, mob, SummonerSc.CatnipPowder, 3, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal((-50, 75), (v2, v3));
        SummonerSkills.StartValues(env.Map, null, mob, SummonerSc.ArclouseDash, 5, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal((40, 25), (v2, v3)); // 15+5lv AGI, 25 speed
        Assert.True(SummonerSkills.IsFallingUnit(SummonerSkills.SU_CN_METEOR2));
        long limit = 0; var flag = 600;
        SummonerSkills.UnitValues(SummonerSkills.SU_CN_METEOR, ref limit, ref flag);
        Assert.Equal((600L, 0), (limit, flag));
    }

    [Fact]
    public void SpiritLinksOnlyFitTheirClass()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.False(env.Run(() => SoulLinkerSkills.SpiritFits(env.Map, mob, SoulLinkerSkills.SL_MONK)));
        Assert.False(SoulLinkerSkills.HasSpirit(mob, SoulLinkerSkills.SL_MONK));
    }

    [Fact]
    public void DaysOfSunMoonStar()
    {
        var d = new DateTime(2026, 1, 10); // day 10: even and a multiple of 5
        Assert.True(TaekwonSkills.IsDayOfSun(d));
        Assert.False(TaekwonSkills.IsDayOfMoon(d));
        Assert.True(TaekwonSkills.IsDayOfStar(d));
        Assert.True(TaekwonSkills.IsDayOfMoon(d.AddDays(1)));
    }

    [Fact]
    public void KicksAreCombos()
    {
        Assert.Equal(1, TaekwonHooks.IsCombo(TaekwonSkills.TK_STORMKICK));
        Assert.Equal(1, TaekwonHooks.IsCombo(TaekwonSkills.TK_JUMPKICK));
        Assert.Equal(0, TaekwonHooks.IsCombo(TaekwonSkills.TK_RUN));
        var sc = new StatusChanges();
        Assert.Equal(-1, TaekwonSkills.EndowElement(sc));
    }

    [Fact]
    public void HyunRokColoursPickTheElement()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(0, SpiritHandlerSkills.Element(mob, SpiritHandlerSkills.SH_HYUN_ROK_CANNON, 0));
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, SpiritHandlerSc.ColorsOfHyunRok4, 100, 4, 60000));
        Assert.Equal(3, SpiritHandlerSkills.Element(mob, SpiritHandlerSkills.SH_HYUN_ROK_CANNON, 0)); // ELE_FIRE
        Assert.Equal(3, SpiritHandlerSkills.Element(mob, SummonerSkills.SU_CN_METEOR, 0));
        Assert.Equal(0, SpiritHandlerSkills.Element(mob, SummonerSkills.SU_BITE, 0));
    }

    [Fact]
    public void FestivalsAddTraits()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, SpiritHandlerSc.MarineFestival, 100, 5, 60000));
        var s = new StatusData();
        ExpandedJobHooks.Stats(mob.Sc, s);
        Assert.Equal((10, 10, 10), (s.Pow, s.Con, s.Crt)); // 2 * lv
    }

    [Fact]
    public void KiSulRampageTicksEverySecond()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, SpiritHandlerSc.KiSulRampage, 100, 1, 3000));
        var sce = mob.Sc.Get(SpiritHandlerSc.KiSulRampage)!;
        Assert.Equal(1000, env.Run(() => SpiritHandlerSkills.Tick(env.Map, mob, sce, env.Clock.NowMs)));
    }

    [Fact]
    public void CastsStartTheirStatuses()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        void Cast(int id, int lv) => env.Run(() => SkillImpls.Get(id)!.CastEndNoDamageId(env.Map, p, p, lv, env.Clock.NowMs, 0));
        Cast(SoulReaperSkills.SP_SOULGOLEM, 3);
        Assert.Equal(180, p.Sc.Get(SoulReaperSc.SoulGolem)!.Val2); // 60 * lv
        Cast(SpiritHandlerSkills.SH_COLORS_OF_HYUN_ROK, 2);
        Assert.True(p.Sc.Has(SpiritHandlerSc.ColorsOfHyunRok2));
        Cast(SpiritHandlerSkills.SH_COLORS_OF_HYUN_ROK, 7);
        Assert.False(p.Sc.Has(SpiritHandlerSc.ColorsOfHyunRok2));
        Cast(SummonerSkills.SU_GROOMING, 1);
        Assert.Equal(100, p.Sc.Get(SummonerSc.Grooming)!.Val2);
        Cast(SpiritHandlerSkills.SH_MARINE_FESTIVAL_OF_KI_SUL, 5);
        Assert.Equal(10, p.Sc.Get(SpiritHandlerSc.MarineFestival)!.Val2);
    }

    /// <summary>skill_attack (skill.cpp:2939-2946): only level 7 of Estin and Estun lets the caster use Esma, and Esma uses it up.</summary>
    [Theory]
    [InlineData(SoulLinkerSkills.SL_STUN, 7, true)]
    [InlineData(SoulLinkerSkills.SL_STIN, 7, true)]
    [InlineData(SoulLinkerSkills.SL_STUN, 6, false)]
    public void EstunOpensEsma(int skillId, int lv, bool opens)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => SkillImpls.Get(skillId)!.CastEndDamageId(env.Map, p, mob, lv, env.Clock.NowMs, 0));
        Assert.Equal(opens, SoulLinkerSkills.SmaReady(p));
        env.Run(() => SkillImpls.Get(SoulLinkerSkills.SL_SMA)!.CastEndDamageId(env.Map, p, mob, 10, env.Clock.NowMs, 0));
        Assert.False(SoulLinkerSkills.SmaReady(p));
    }

    /// <summary>
    /// The TK_READY* stances and TK_DODGE have no Duration in skill_db: status.cpp:10815-10833 makes them
    /// INFINITE_TICK, so they stay until cast again (the sweep saw SC_READYSTORM end 1 ms after it started).
    /// </summary>
    [Theory]
    [InlineData(TaekwonSkills.TK_READYSTORM, 138)]
    [InlineData(TaekwonSkills.TK_READYDOWN, 139)]
    [InlineData(TaekwonSkills.TK_DODGE, 142)]
    public void StancesLastUntilCastAgain(int skillId, int sc)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        void Cast() => env.Run(() => SkillImpls.Get(skillId)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Cast();
        env.Advance(60_000);
        Assert.True(p.Sc.Has(sc));
        Cast();
        Assert.False(p.Sc.Has(sc));
    }

    /// <summary>
    /// status_change_clear(bl, 0) keeps only NoRemoveOnDead statuses (status.cpp:13389-13398). SC_WARM is NoClearance
    /// but not NoRemoveOnDead, so death ends it; before, SG_STAR_WARM after a death failed on the old SC_WARM.
    /// </summary>
    [Fact]
    public void DeathEndsWarmButKeepsTheStances()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, TaekwonSc.Warm, 100, 3, 0, 0, 0, 60_000));
        env.Run(() => SkillImpls.Get(TaekwonSkills.TK_READYSTORM)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        env.Run(() => StatusChange.ClearOnDeath(env.Map, p));
        Assert.False(p.Sc.Has(TaekwonSc.Warm));
        Assert.True(p.Sc.Has(138)); // SC_READYSTORM: NoRemoveOnDead
    }

    /// <summary>
    /// A kick window opened during a continuous attack: TK_DOWNKICK (Inf Self, NoTargetSelf) goes to ud.target
    /// (unit.cpp:2111-2129), but only once the attack's canact delay has passed (clif.cpp:12935-12940 drops it
    /// with a hidden USESKILL_FAIL_SKILLINTERVAL before). The sweep must resend at a stride that is not the attack's
    /// cycle; round 4 resent every 200 ms and kept landing inside the delay.
    /// </summary>
    [Fact]
    public void DownKickDuringAnAttackGoesToTheTargetAfterTheActDelay()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4046, baseLv: 99);
        env.Learn(p, TaekwonSkills.TK_READYDOWN, 1);
        env.Learn(p, TaekwonSkills.TK_DOWNKICK, 7);
        var mob = env.AddMob("BAPHOMET", 11, 10);
        env.Run(() => mob.ModeOverride = (MobMode)0); // a still target that does not hit back
        env.Run(() => SkillImpls.Get(TaekwonSkills.TK_READYDOWN)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        env.Run(() => Combat.UnitAttack(env.Map, p, mob.Id, 1));
        for (var i = 0; i < 200 && p.CanActTick <= env.Clock.NowMs; i++) env.Advance(10); // the first hit
        Assert.Equal(mob.Id, p.Target);
        env.Run(() => TaekwonSkills.StartKickWindow(env.Map, p, TaekwonSkills.TK_DOWNKICK, 0, 2, 1500));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, TaekwonSkills.TK_DOWNKICK, 7, p.Id)));
        env.Advance(p.CanActTick - env.Clock.NowMs);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, TaekwonSkills.TK_DOWNKICK, 7, p.Id)));
        Assert.False(p.Sc.Has(MonkSc.Combo));
    }

    [Fact]
    public void TunaBellyHealsAShareOfMaxHp()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var max = Combat.MaxHp(mob);
        env.Run(() => Combat.StatusDamage(env.Map, mob, mob, max / 2, 0));
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(SummonerSkills.SU_TUNABELLY)!.CastEndNoDamageId(env.Map, mob, mob, 1, env.Clock.NowMs, 0));
        Assert.Equal(Math.Min(max, hp + 10 * max / 100), Combat.Hp(mob)); // (2*1-1)*10 %
    }
}
