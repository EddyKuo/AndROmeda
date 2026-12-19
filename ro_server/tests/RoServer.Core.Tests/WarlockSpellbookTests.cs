using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Warlock spell books, Comet, Earth Strain, WL_RADIUS and Stasis (Skills/WarlockSkills.cs, Data/SpellbookDb.cs).</summary>
public sealed class WarlockSpellbookTests
{
    private const short JobWarlock = 4055;
    private const int WzMeteor = 83, WzVermilion = 85, MgFireBolt = 19;

    private static Player Warlock(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobWarlock, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith("MG_") || s.Name.StartsWith("WZ_") || s.Name.StartsWith("WL_")).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    private static void Read(SkillEnv env, Player p, int lv) =>
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_READING_SB_READING)!.CastEndNoDamageId(env.Map, p, p, lv, env.Clock.NowMs, 0));

    [Fact]
    public void SpellbookDbMapsBooksToSkills()
    {
        var db = SkillData_.Spellbook;
        Assert.Equal(10, db.Count);
        var meteor = db.FindBook(TestData.Items, 100067); // WL_MB_MS
        Assert.NotNull(meteor);
        Assert.Equal(WzMeteor, meteor!.SkillId);
        Assert.Equal(10, meteor.Points);
        Assert.Null(db.FindBook(TestData.Items, 501));
    }

    [Fact]
    public void ReadingSealsSpellsAndReleaseCastsTheLastOne()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("ORC_LORD", 13, 10);
        Read(env, p, 3); // WL_MB_MS: Meteor Storm
        var max = p.Sc.Get(WarlockSc.MaxSpellbook);
        Assert.NotNull(max);
        Assert.Equal(WzMeteor, max!.Val1);
        Assert.Equal(10, max.Val2); // the caster's WZ_METEOR level
        var points = p.Sc.Get(WarlockSc.FreezeSp)!.Val2;
        Read(env, p, 2); // WL_MB_LOV: Lord of Vermilion goes in the next slot down
        Assert.Equal(WzVermilion, p.Sc.Get(WarlockSc.MaxSpellbook - 1)!.Val1);
        Assert.True(p.Sc.Get(WarlockSc.FreezeSp)!.Val2 > points);

        env.Advance(Math.Max(0, p.CanActTick - env.Clock.NowMs) + 1);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_RELEASE)!.CastEndDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(WarlockSc.MaxSpellbook)); // the highest slot is released first
        Assert.True(p.Sc.Has(WarlockSc.MaxSpellbook - 1));
        Assert.True(p.CanActTick > env.Clock.NowMs); // the released skill's delay
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == WzMeteor);

        env.Run(() => SkillImpls.Get(WarlockSkills.WL_RELEASE)!.CastEndDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(WarlockSc.FreezeSp)); // the last spell takes Freeze Spell with it
    }

    [Fact]
    public void ReadingAnUnlearnedSpellPutsTheCasterToSleep()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        p.Skills.Remove(WzMeteor);
        Read(env, p, 3);
        Assert.False(p.Sc.Has(WarlockSc.MaxSpellbook));
        Assert.True(p.Sc.Has(Sc.Sleep));
    }

    [Fact]
    public void FreezeSpellDrainsSpEveryTenSecondsAndDropsTheBooksWhenEmpty()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        Read(env, p, 3);
        var sp = p.Character.Sp;
        env.Advance(10_100);
        Assert.Equal(sp - p.Sc.Get(WarlockSc.FreezeSp)!.Val2, p.Character.Sp);
        p.Character.Sp = 0;
        env.Advance(10_100);
        Assert.False(p.Sc.Has(WarlockSc.FreezeSp));
        Assert.False(p.Sc.Has(WarlockSc.MaxSpellbook));
    }

    [Fact]
    public void CometHitsOnceAndPoisons()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("ORC_LORD", 15, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_COMET)!.CastEndPos2(env.Map, p, 15, 10, 5, env.Clock.NowMs, 0));
        env.Advance(1500);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        if (!mob.IsDead) Assert.True(mob.Sc.Has(WarlockSc.MagicPoison));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == WarlockSkills.WL_COMET);
    }

    [Fact]
    public void A100msUnitHitsOnTheFirstUnitTimerRun()
    {
        // skill_unit_timer runs every 100 ms with its own phase (skill.cpp:16329, 12217-12218): a unit with Duration 100
        // still gets the first run, whether it starts the map's unit timer or lands in step with a running one.
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("ORC_LORD", 15, 10);
        var mob2 = env.AddMob("ORC_LORD", 25, 10);
        var wall = env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.MG_SAFETYWALL, 1, 5, 5, env.Clock.NowMs))!; // keeps the timer running
        env.Advance(100);
        foreach (var (target, x) in new[] { (mob, 15), (mob2, 25) })
        {
            var hp = Combat.Hp(target);
            var g = env.Run(() => SkillUnits.Place(env.Map, p, WarlockSkills.WL_COMET, 5, x, 10, env.Clock.NowMs))!;
            Assert.Equal(100, g.Limit); // no padding
            env.Advance(100);
            Assert.True(target.IsDead || Combat.Hp(target) < hp);
            env.Advance(100);
            Assert.DoesNotContain(g, SkillUnits.Groups(env.Map));
            if (x == 15) env.Run(() => SkillUnits.DelGroup(env.Map, wall)); // the second Comet starts the timer again
        }
    }

    [Fact]
    public void EarthStrainSendsWavesTowardsTheTarget()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 16, 10); // undead 1: an earth-element target (Orc Lord, earth 4) would take 0 damage
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_EARTHSTRAIN)!.CastEndPos2(env.Map, p, 16, 10, 5, env.Clock.NowMs, 0));
        Assert.Equal(9, SkillTimers.Of(p).Count); // lv + 4 waves, 140 ms apart
        var lines = new List<SkillUnitGroup>(); // each wave lasts Duration1 100 ms
        for (var t = 0; t < 1500; t += 20)
        {
            env.Advance(20);
            foreach (var g in SkillUnits.Groups(env.Map).Where(g => g.SkillId == WarlockSkills.WL_EARTHSTRAIN))
                if (!lines.Contains(g)) lines.Add(g);
        }
        Assert.Equal(9, lines.Count);
        Assert.All(lines[0].Units, u => Assert.Equal(lines[0].Units[0].X, u.X)); // facing east: vertical lines
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void RadiusAddsRangeAndCutsFixedCast()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var comet = env.Data.Skills.Get(WarlockSkills.WL_COMET)!;
        Assert.Equal(11 + 3, SkillTree.Range2(p, comet, 1, env.Data));
        Assert.Equal((p.Status.Int + 99) / 15 + 15, WarlockSkills.RadiusFixcast(p, WarlockSkills.WL_COMET));
        Assert.Equal(0, WarlockSkills.RadiusFixcast(p, MgFireBolt));
    }

    [Fact]
    public void StasisBlocksMagicAndSongs()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WarlockSc.Stasis, 100, 1, 10_000));
        Assert.True(p.Sc.Has(WarlockSc.Stasis));
        Assert.True(WarlockSkills.StasisBlocks(p, env.Data.Skills.Get(MgFireBolt)!));
        Assert.False(WarlockSkills.StasisBlocks(p, env.Data.Skills.Get(SkillIds.NV_FIRSTAID)!));
    }
}
