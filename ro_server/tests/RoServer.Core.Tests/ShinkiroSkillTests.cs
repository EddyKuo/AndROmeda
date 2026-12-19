using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Shinkiro / Shiranui skills (Skills/ShinkiroSkills.cs). Expected values follow rathena src/map/skills/ninja/*.cpp,
/// skill.cpp, status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class ShinkiroSkillTests
{
    private const short JobShinkiro = 4304;

    private static Player Shinkiro(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobShinkiro, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['S', 'S', '_', ..] or ['N', 'J', '_', ..] or ['K', 'O', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, Player? p, int pow = 0, int spl = 0, int con = 0) =>
        new(u, BlType.Pc, new StatusData { Pow = pow, Spl = spl, Con = con }, 200, 0, 0, 1, 1, 0, p);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv, int mflag = 0)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, mflag);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (ShinkiroSkills.SS_TOKEDASU, "SS_TOKEDASU"), (ShinkiroSkills.SS_SHIMIRU, "SS_SHIMIRU"),
                     (ShinkiroSkills.SS_AKUMUKESU, "SS_AKUMUKESU"), (ShinkiroSkills.SS_SHINKIROU, "SS_SHINKIROU"),
                     (ShinkiroSkills.SS_KAGEGARI, "SS_KAGEGARI"), (ShinkiroSkills.SS_KAGENOMAI, "SS_KAGENOMAI"),
                     (ShinkiroSkills.SS_KAGEGISSEN, "SS_KAGEGISSEN"), (ShinkiroSkills.SS_FUUMASHOUAKU, "SS_FUUMASHOUAKU"),
                     (ShinkiroSkills.SS_FUUMAKOUCHIKU, "SS_FUUMAKOUCHIKU"), (ShinkiroSkills.SS_KUNAIWAIKYOKU, "SS_KUNAIWAIKYOKU"),
                     (ShinkiroSkills.SS_KUNAIKAITEN, "SS_KUNAIKAITEN"), (ShinkiroSkills.SS_KUNAIKUSSETSU, "SS_KUNAIKUSSETSU"),
                     (ShinkiroSkills.SS_SEKIENHOU, "SS_SEKIENHOU"), (ShinkiroSkills.SS_REIKETSUHOU, "SS_REIKETSUHOU"),
                     (ShinkiroSkills.SS_RAIDENPOU, "SS_RAIDENPOU"), (ShinkiroSkills.SS_KINRYUUHOU, "SS_KINRYUUHOU"),
                     (ShinkiroSkills.SS_ANTENPOU, "SS_ANTENPOU"), (ShinkiroSkills.SS_KAGEAKUMU, "SS_KAGEAKUMU"),
                     (ShinkiroSkills.SS_HITOUAKUMU, "SS_HITOUAKUMU"), (ShinkiroSkills.SS_ANKOKURYUUAKUMU, "SS_ANKOKURYUUAKUMU"),
                     (ShinkiroSkills.SS_FOUR_CHARM, "SS_FOUR_CHARM"),
                 })
        {
            Assert.Equal(id, env.Data.Skills.IdOf(name));
            Assert.NotNull(SkillImpls.Get(id));
        }
        var sc = env.Data.StatusChanges;
        Assert.Equal(ShinkiroSc.ShadowClock, sc.IdOf("SHADOW_CLOCK"));
        Assert.Equal(ShinkiroSc.ShinkirouCall, sc.IdOf("SHINKIROU_CALL"));
        Assert.Equal(ShinkiroSc.Nightmare, sc.IdOf("NIGHTMARE"));
        Assert.Equal(ShinkiroSc.FireCharmPower, sc.IdOf("FIRE_CHARM_POWER"));
        Assert.Equal(ShinkiroSc.GroundCharmPower, sc.IdOf("GROUND_CHARM_POWER"));
    }

    // Level 200 doubles the ratio (RE_LVL_DMOD(100)); POW / SPL / CON 20 add 100. The other SS_ skills are at max level.
    [Theory]
    [InlineData(ShinkiroSkills.SS_TOKEDASU, 5, 0, false, 7200)] // 3500 + 100
    [InlineData(ShinkiroSkills.SS_KAGEGARI, 10, 0, false, 20400)] // 600 + 9000 + Kagegissen 10 * 5 * 10 + 100
    [InlineData(ShinkiroSkills.SS_KAGENOMAI, 10, 0, false, 33700)] // 750 + 9000 + Kagegari 10 * 70 * 10 + 100
    [InlineData(ShinkiroSkills.SS_KAGENOMAI, 10, 0x10, false, 10110)] // a clone: * 3 / 10 after RE_LVL_DMOD
    [InlineData(ShinkiroSkills.SS_KAGEGISSEN, 10, 0, false, 52200)] // 1500 + 9500 + Kagenomai 10 * 150 * 10 + 100
    [InlineData(ShinkiroSkills.SS_FUUMASHOUAKU, 10, 0, false, 9900)] // 850 + 3500 + 10 * 5 * 10 + 100
    [InlineData(ShinkiroSkills.SS_FUUMAKOUCHIKU, 10, 0, false, 57000)] // 900 + 17500 + 10 * 100 * 10 + 100
    [InlineData(ShinkiroSkills.SS_FUUMAKOUCHIKU, 10, 0x10, false, 57400)] // + 200 when it sets off a Grasp unit
    [InlineData(ShinkiroSkills.SS_KUNAIWAIKYOKU, 10, 0, false, 14800)] // 300 + 6000 + 10 * 10 * 10 + 100
    [InlineData(ShinkiroSkills.SS_KUNAIWAIKYOKU, 10, 0x10, false, 4440)] // * 3 / 10
    [InlineData(ShinkiroSkills.SS_KUNAIKAITEN, 5, 0, false, 25700)] // 1000 + 6750 + 10 * 100 * 5 + 100
    [InlineData(ShinkiroSkills.SS_KUNAIKUSSETSU, 10, 0, false, 10800)] // 300 + 4500 + Kaiten 5 * 10 * 10 + 100
    [InlineData(ShinkiroSkills.SS_SEKIENHOU, 10, 0, false, 37400)] // 600 + 11000 + 70 * 10 * 10 + 100
    [InlineData(ShinkiroSkills.SS_SEKIENHOU, 10, 0, true, 54400)] // + 8500 with SC_FIRE_CHARM_POWER
    [InlineData(ShinkiroSkills.SS_REIKETSUHOU, 10, 0, false, 28100)] // 450 + 9500 + 40 * 10 * 10 + 100
    [InlineData(ShinkiroSkills.SS_KINRYUUHOU, 10, 0, false, 34800)] // 800 + 15000 + 15 * 10 * 10 + 100
    [InlineData(ShinkiroSkills.SS_ANTENPOU, 10, 0, false, 20100)] // 450 + 9500 + 100
    [InlineData(ShinkiroSkills.SS_ANTENPOU, 10, 0x10, false, 6030)] // * 3 / 10
    [InlineData(ShinkiroSkills.SS_KAGEAKUMU, 1, 0, false, 45200)] // 22500 + 100
    [InlineData(ShinkiroSkills.SS_ANKOKURYUUAKUMU, 1, 0, false, 35200)] // 17500 + 100
    public void Ratios(int skillId, int lv, int mflag, bool fireCharm, int expected)
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        if (fireCharm) env.Run(() => StatusChange.ScStart1(env.Map, p, p, ShinkiroSc.FireCharmPower, 100, 1, 60000));
        var mob = env.AddMob("PORING", 12, 10);
        Assert.Equal(expected, Ratio(skillId, Side(p, p, 20, 20, 20), Side(mob, null), lv, mflag));
    }

    [Fact]
    public void NightmareSkillsHitHarderOnNightmareAndEndIt()
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, ShinkiroSc.Nightmare, 100, 1, 60000));
        Assert.Equal(67800, Ratio(ShinkiroSkills.SS_KAGEAKUMU, Side(p, p, 20), Side(mob, null), 1)); // 22600 + 11300, doubled
        env.Run(() => SkillImpls.Get(ShinkiroSkills.SS_KAGEAKUMU)!.ApplyAdditionalEffects(env.Map, p, mob, 1, env.Clock.NowMs, 1, DamageLevel.None));
        Assert.False(mob.Sc.Has(ShinkiroSc.Nightmare));
    }

    [Fact]
    public void NightmareErasionClearsEnemiesAround()
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        var mob = env.AddMob("PORING", 13, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, ShinkiroSc.Nightmare, 100, 1, 60000));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, ShinkiroSkills.SS_AKUMUKESU, 1, env.Clock.NowMs, 0));
        Assert.False(mob.Sc.Has(ShinkiroSc.Nightmare));
    }

    [Fact]
    public void ShadowClockSpeedsUpAndCutsDamage()
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        var speed = p.Status.Speed;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ShinkiroSc.ShadowClock, 100, 1, 60000));
        Assert.True(p.Status.Speed < speed); // haste 50 (status.cpp:8194-8196)
        Assert.Equal(850, ShinkiroSkills.TargetDamage(p, 1000, 0x01)); // weapon
        Assert.Equal(850, ShinkiroSkills.TargetDamage(p, 1000, 0x02)); // magic
        Assert.Equal(1000, ShinkiroSkills.TargetDamage(p, 1000, 0x04)); // misc
    }

    [Fact]
    public void MirageMakesAtMostThreeClonesThatRepeatShadowDance()
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        var mirage = SkillImpls.Get(ShinkiroSkills.SS_SHINKIROU)!;
        for (var i = 0; i < 3; i++)
        {
            Assert.True(env.Run(() => mirage.CheckCastEndPos(env.Map, p, 20 + i * 4, 20, 1)));
            env.Run(() => mirage.CastEndPos2(env.Map, p, 20 + i * 4, 20, 1, env.Clock.NowMs, 0));
        }
        Assert.Equal(3, env.Run(() => ShinkiroSkills.Clones(env.Map, p).Count()));
        Assert.True(p.Sc.Has(ShinkiroSc.ShinkirouCall));
        Assert.False(env.Run(() => mirage.CheckCastEndPos(env.Map, p, 30, 30, 1))); // ActiveInstance 3
        // a monster next to the first clone, far from the caster, takes the clone's Shadow Dance
        var mob = env.AddMob("PORING", 21, 21);
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, ShinkiroSkills.SS_KAGENOMAI, 10, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.True(mob.Hp < hp || mob.IsDead);
    }

    [Fact]
    public void KunaiRefractionTurnsDistortionUnitsIntoRefractionUnits()
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        env.Run(() => SkillImpls.Get(ShinkiroSkills.SS_KUNAIKAITEN)!.CastEndPos2(env.Map, p, 10, 10, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(ShinkiroSc.ShadowClock));
        var groups = env.Run(() => SkillUnits.Groups(env.Map).Select(g => g.SkillId).ToList());
        Assert.Contains(ShinkiroSkills.SS_KUNAIKAITEN, groups);
        Assert.Contains(ShinkiroSkills.SS_KUNAIWAIKYOKU, groups);
        env.Run(() => SkillImpls.Get(ShinkiroSkills.SS_KUNAIKUSSETSU)!.CastEndPos2(env.Map, p, 10, 10, 3, env.Clock.NowMs, 0));
        groups = env.Run(() => SkillUnits.Groups(env.Map).Where(g => g.Units.Any(u => u.Alive)).Select(g => g.SkillId).ToList());
        Assert.DoesNotContain(ShinkiroSkills.SS_KUNAIWAIKYOKU, groups);
        var refraction = env.Run(() => SkillUnits.Groups(env.Map).First(g => g.SkillId == ShinkiroSkills.SS_KUNAIKUSSETSU));
        Assert.Equal(3, refraction.SkillLv); // skill_unitsetting(src, SS_KUNAIKUSSETSU, flag = skill_lv, ...)
    }

    [Fact]
    public void HuumaConstructSetsOffGraspUnitsInItsPath()
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        env.Run(() => SkillImpls.Get(ShinkiroSkills.SS_FUUMASHOUAKU)!.CastEndPos2(env.Map, p, 14, 10, 1, env.Clock.NowMs, 0));
        Assert.Contains(env.Run(() => SkillUnits.Groups(env.Map).ToList()), g => g.SkillId == ShinkiroSkills.SS_FUUMASHOUAKU);
        var mob = env.AddMob("PORING", 15, 12); // inside the burst around the Grasp unit
        var hp = mob.Hp;
        env.Run(() => SkillImpls.Get(ShinkiroSkills.SS_FUUMAKOUCHIKU)!.CastEndPos2(env.Map, p, 16, 10, 10, env.Clock.NowMs, 0));
        Assert.DoesNotContain(env.Run(() => SkillUnits.Groups(env.Map).Where(g => g.Units.Any(u => u.Alive)).ToList()),
            g => g.SkillId == ShinkiroSkills.SS_FUUMASHOUAKU);
        env.Advance(2000);
        Assert.True(mob.Hp < hp || mob.IsDead);
    }

    [Fact]
    public void FourColorsCharmFailsWithoutCharmsAndRangesAreSet()
    {
        var env = new SkillEnv();
        var p = Shinkiro(env, 10, 10);
        Assert.False(env.Run(() => SkillImpls.Get(ShinkiroSkills.SS_FOUR_CHARM)!.CheckCastBegin(env.Map, p, 1)));
        Assert.True(ExpandedJobHooks.LongRange(ShinkiroSkills.SS_KUNAIKAITEN));
        Assert.True(ExpandedJobHooks.ShortRange(ShinkiroSkills.SS_SHIMIRU));
        Assert.Equal(3, ExpandedJobHooks.MagicElement(ShinkiroSkills.SS_ANKOKURYUUAKUMU, 0x10, 7)); // the fire hit
        Assert.Equal(7, ExpandedJobHooks.MagicElement(ShinkiroSkills.SS_ANKOKURYUUAKUMU, 0, 7));
    }
}
