// The 1st / 2nd / transcendent job wrap-up of 2026-12-15 (docs/4-status/42-coverage/423-server-skills-coverage.md 〈一二轉收尾（2026-12-15）〉).
// Expected behaviour from rathena (commit 1c33058), cited per test.
using System.Reflection;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class OneTwoJobWrapUpTests
{
    private static void Link(SkillEnv env, Unit u, int slSkill) =>
        env.Run(() => StatusChange.Start(env.Map, u, u, TaekwonSc.Spirit, 10000, 5, slSkill, 0, 0, 600_000, ScStart.NoAvoid));

    private static void SetPoint(Player p, int point) =>
        typeof(PvpState).GetProperty(nameof(PvpState.Point))!.SetValue(PvpState.Of(p), point);

    /// <summary>A copy of the data whose battle config has one value changed, so the shared test data stays as it is.</summary>
    private static GameData WithBattle(GameData data, string key, int value)
    {
        var copy = (GameData)typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(data, null)!;
        var bc = new BattleConfig();
        var field = typeof(BattleConfig).GetField("_values", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var src = (System.Collections.Concurrent.ConcurrentDictionary<string, int>)field.GetValue(data.Battle)!;
        var dst = (System.Collections.Concurrent.ConcurrentDictionary<string, int>)field.GetValue(bc)!;
        foreach (var (k, v) in src) dst[k] = v;
        dst[key] = value;
        typeof(GameData).GetProperty(nameof(GameData.Battle))!.SetValue(copy, bc);
        return copy;
    }

    // coldbolt.cpp / firebolt.cpp / lightningbolt.cpp 12-40: the matching technic option multiplies the ratio by 5; under
    // SC_SPELLFIST a short-range hit uses val3 (bolt level) x 100 + val1 (Spell Fist level) x 50 - 50 on top of 100.
    [Fact]
    public void BoltsUseTheTechnicOptionAndTheSpellFistRatio()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 2, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.Start(env.Map, p, p, ElementalMasterSpiritSc.FlameTechnicOption, 10000, 1, 0, 0, 0, 600_000, ScStart.NoAvoid));
        int Ratio(int skillId, int mflag)
        {
            var r = 100;
            SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 1, ref r, mflag);
            return r;
        }
        Assert.Equal(500, Ratio(SkillIds.MG_FIREBOLT, 0));
        Assert.Equal(100, Ratio(SkillIds.MG_COLDBOLT, 0)); // Flame Technic is the fire bolt's
        env.Run(() => StatusChange.Start(env.Map, p, p, SorcererSc.SpellFist, 10000, 5, 0, 10, 0, 600_000, ScStart.NoAvoid));
        Assert.Equal(100 + 1000 + 200 - 100, Ratio(SkillIds.MG_COLDBOLT, 0x10));
        Assert.Equal(100, Ratio(SkillIds.MG_COLDBOLT, 0)); // only the Spell Fist hit (BF_SHORT)
    }

    // stonecurse.cpp:28-31: SC_PETROLOGY_OPTION adds its val3 (50) to the petrify rate; earthspike.cpp:22-23: SC_EARTH_CARE_OPTION
    // adds 800 % of the ratio.
    [Fact]
    public void ElementalOptionsRaiseEarthSpike()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 9, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        int Ratio()
        {
            var r = 100;
            SkillImpls.Get(SkillIds.WZ_EARTHSPIKE)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 5, ref r, 0);
            return r;
        }
        var before = Ratio();
        env.Run(() => StatusChange.Start(env.Map, p, p, ElementalMasterSpiritSc.EarthCareOption, 10000, 1, 0, 0, 0, 600_000, ScStart.NoAvoid));
        Assert.Equal(before + before * 800 / 100, Ratio());
    }

    // skill.cpp:10442-10456: the Assassin link halves Sonic Blow's delay outside GvG; battle.cpp:4576-4584 and sonicblow.cpp:30-36
    // are covered by the damage path. The Crusader link does the same for Shield Boomerang.
    [Fact]
    public void LinksHalveSonicBlowAndShieldBoomerangDelay()
    {
        var env = new SkillEnv();
        var sin = env.AddPlayer(10, 10, out _, job: 12, baseLv: 99);
        var sb = env.Data.Skills.Get(SkillIds.AS_SONICBLOW)!;
        var before = UnitSkill.DelayFix(env.Data, sin, sb, 10);
        Link(env, sin, SoulLinkerSkills.SL_ASSASIN);
        Assert.Equal(before / 2, UnitSkill.DelayFix(env.Data, sin, sb, 10));

        var cru = env.AddPlayer(12, 10, out _, job: 14, baseLv: 99);
        var boom = env.Data.Skills.Get(SkillIds.CR_SHIELDBOOMERANG)!;
        var b2 = UnitSkill.DelayFix(env.Data, cru, boom, 5);
        Link(env, cru, SoulLinkerSkills.SL_CRUSADER);
        Assert.Equal(b2 / 2, UnitSkill.DelayFix(env.Data, cru, boom, 5));
    }

    // skill.cpp:9695-9706: with the Wizard link the gemstones are checked but kept (not for Ganbantein).
    [Fact]
    public void WizardLinkKeepsTheGemstones()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 9, baseLv: 99);
        p.Inventory.Add(new Items.InventoryItem { Index = 0, NameId = 716 /* Red_Gemstone */, Amount = 5, Identify = true });
        Link(env, p, SoulLinkerSkills.SL_WIZARD);
        var qm = env.Data.Skills.Get(SkillIds.MG_STONECURSE)!;
        env.Run(() => UnitSkill.Consume(env.Map, p, qm, 5, 2));
        Assert.Equal(5, p.Inventory.Single(i => i.NameId == 716).Amount);
        env.Run(() => StatusChange.End(env.Map, p, TaekwonSc.Spirit));
        env.Run(() => UnitSkill.Consume(env.Map, p, qm, 5, 2));
        Assert.Equal(4, p.Inventory.Single(i => i.NameId == 716).Amount);
    }

    // skill.cpp:943-948: Ice Wall is refused on a map with the noicewall flag.
    [Fact]
    public void IceWallIsRefusedOnNoIceWallMaps()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = env.AddPlayer(10, 10, 9, out _, "WZ_");
        Assert.False(env.Run(() => UnitSkill.IsNotOk(env.Map, p, SkillIds.WZ_ICEWALL)));
        env.World.MapFlags.Values[("test", MapFlags.NoIceWall)] = 1;
        Assert.True(env.Run(() => UnitSkill.IsNotOk(env.Map, p, SkillIds.WZ_ICEWALL)));
    }

    // highnessheal.cpp:49-55: with heal_exp set, healing another player gives heal x heal_exp / 100 job EXP (at least 1);
    // exp.conf has heal_exp 0, which gives nothing. AL_HEAL never does: heal.cpp:17 leaves dstsd nullptr, so the test at
    // heal.cpp:52 fails (live, batch 19: rathena with heal_exp 100 gave no job EXP for Heal).
    [Fact]
    public void HealExpGivesJobExpForHealingOthers()
    {
        var env = new SkillEnv();
        var priest = env.AddPlayer(10, 10, out _, job: 4009, baseLv: 99, intStat: 50);
        env.Learn(priest, ArchBishopSkills.AB_HIGHNESSHEAL, 5);
        var hurt = env.AddPlayer(11, 10, out _, job: 1, baseLv: 50);
        void Cast(Player target, int skill, int lv)
        {
            target.Character.Hp = 1;
            env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, priest, target, skill, lv, env.Clock.NowMs, 0));
        }
        var before = priest.Character.JobExp;
        Cast(hurt, ArchBishopSkills.AB_HIGHNESSHEAL, 5);
        Assert.Equal(before, priest.Character.JobExp); // heal_exp 0

        env.Map.Data = WithBattle(env.Data, "heal_exp", 10);
        Cast(hurt, SkillIds.AL_HEAL, 10);
        Assert.Equal(before, priest.Character.JobExp); // AL_HEAL: never
        Cast(hurt, ArchBishopSkills.AB_HIGHNESSHEAL, 5);
        Assert.True(priest.Character.JobExp > before);
        var selfBefore = priest.Character.JobExp;
        Cast(priest, ArchBishopSkills.AB_HIGHNESSHEAL, 5);
        Assert.Equal(selfBefore, priest.Character.JobExp); // not for healing yourself
    }

    // resurrection.cpp:58-72: with resurrection_exp set, reviving a higher-level player gives the caster base EXP from the
    // base level gap and job EXP from the job level gap. rathena multiplies the job EXP by the base level gap `lv`
    // (resurrection.cpp:67) although it tests `jlv`; ro_server uses `jlv` (user decision 2026-12-19, 05 §7.2).
    [Fact]
    public void ResurrectionExpUsesTheJobLevelGapForJobExp()
    {
        var env = new SkillEnv();
        var priest = env.AddPlayer(10, 10, out _, job: 8, baseLv: 50);
        priest.Character.JobLevel = 10;
        var dead = env.AddPlayer(11, 10, out _, job: 1, baseLv: 60);
        dead.Character.JobLevel = 40;
        env.Run(() => Combat.StatusDamage(env.Map, priest, dead, dead.Character.Hp + 100, 0));
        dead.Character.BaseExp = 1000; // after the death penalty
        dead.Character.JobExp = 1000;
        env.Map.Data = WithBattle(env.Data, "resurrection_exp", 10000);
        var (baseBefore, jobBefore) = (priest.Character.BaseExp, priest.Character.JobExp);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, priest, dead, SkillIds.ALL_RESURRECTION, 4, env.Clock.NowMs, 0));
        Assert.False(dead.IsDead);
        Assert.Equal(baseBefore + 1000 * 10 * 10000 / 1_000_000, priest.Character.BaseExp); // base gap 10: 100
        Assert.Equal(jobBefore + 1000 * 30 * 10000 / 1_000_000, priest.Character.JobExp);   // job gap 30: 300 (rathena: 100)
    }

    // resurrection.cpp:23-75: no reviving on GvG maps (fail packet), and a player with negative PvP points on a PvP map stays
    // dead; otherwise level 4 revives at 80 % HP.
    [Fact]
    public void ResurrectionFollowsTheMapRules()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var priest = env.AddPlayer(10, 10, 8, out var client, "AL_", "PR_");
        var dead = env.AddPlayer(11, 10, 1, out _);
        env.Run(() => Combat.StatusDamage(env.Map, priest, dead, dead.Character.Hp + 100, 0));
        Assert.True(dead.IsDead);

        env.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        SetPoint(dead, -1);
        env.Run(() => AcolyteSkills.Revive(env.Map, priest, dead, 4, SkillIds.ALL_RESURRECTION));
        Assert.True(dead.IsDead);
        SetPoint(dead, 5);
        env.World.MapFlags.Values[("test", MapFlags.Pvp)] = 0;

        env.World.MapFlags.Values[("test", MapFlags.Gvg)] = 1;
        env.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        client.Clear();
        env.Run(() => AcolyteSkills.Revive(env.Map, priest, dead, 4, SkillIds.ALL_RESURRECTION));
        Assert.True(dead.IsDead);
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == SkillIds.ALL_RESURRECTION);
        env.World.MapFlags.Values[("test", MapFlags.Gvg)] = 0;
        env.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 0;

        env.Run(() => AcolyteSkills.Revive(env.Map, priest, dead, 4, SkillIds.ALL_RESURRECTION));
        Assert.False(dead.IsDead);
        Assert.Equal(dead.Character.MaxHp * 80 / 100, dead.Character.Hp);
    }

    // skill_unitsetting (skill.cpp:5778) with traps_setting 2 (RENEWAL default): a Land Mine is shown as UNT_DUMMYSKILL to
    // a player outside the setter's party (skill.cpp:11651-11690, clif.cpp:5449-5450); skill_reveal_trap_inarea
    // (skill.cpp:4078-4108) from Detect shows it to everyone.
    [Fact]
    public void HiddenTrapsShowAsDummyUntilDetected()
    {
        var env = new SkillEnv();
        var hunter = env.AddPlayer(10, 10, out var own, job: 11, baseLv: 99);
        var mate = env.AddPlayer(9, 10, out var mateClient, job: 1, baseLv: 99);
        var other = env.AddPlayer(8, 10, out var otherClient, job: 1, baseLv: 99);
        hunter.Character.PartyId = mate.Character.PartyId = 42;
        env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_LANDMINE, 5, 12, 10, env.Clock.NowMs));
        var real = Assert.Single(own.Of<ZcSkillEntry>()).Job;
        Assert.NotEqual(SkillUnits.UntDummySkill, real);
        Assert.Equal(real, Assert.Single(mateClient.Of<ZcSkillEntry>()).Job);
        Assert.Equal(SkillUnits.UntDummySkill, Assert.Single(otherClient.Of<ZcSkillEntry>()).Job);

        otherClient.Clear();
        env.Run(() => UnitSkill.CastEndPos2(env.Map, hunter, 12, 10, SkillIds.HT_DETECTING, 4, env.Clock.NowMs, 0));
        Assert.Equal(real, Assert.Single(otherClient.Of<ZcSkillEntry>()).Job);
    }

    // skill_pos_maxcount_check with UF_NOREITERATION (skill.cpp:477-489, skill_check_unit_range): a second Safety Wall on a
    // cell that already has one is refused.
    [Fact]
    public void NoReiterationRefusesAStackedSafetyWall()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 8, baseLv: 99);
        Assert.True(env.Run(() => SkillUnits.PosMaxCountCheck(env.Map, p, 14, 10, SkillIds.MG_SAFETYWALL, 10, 0x1, false)));
        env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.MG_SAFETYWALL, 10, 14, 10, env.Clock.NowMs));
        Assert.False(env.Run(() => SkillUnits.PosMaxCountCheck(env.Map, p, 14, 10, SkillIds.MG_SAFETYWALL, 10, 0x1, false)));
        Assert.True(env.Run(() => SkillUnits.PosMaxCountCheck(env.Map, p, 20, 10, SkillIds.MG_SAFETYWALL, 10, 0x1, false)));
    }

    // grandcross.cpp:12-18: the caster's own Grand Cross hit counts as a weapon attack, not magic, for the counter effects.
    [Fact]
    public void GrandCrossOnTheCasterCountsAsWeapon()
    {
        var impl = SkillImpls.Get(SkillIds.CR_GRANDCROSS)!;
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 14, baseLv: 99);
        var type = (int)BattleFlagType.Magic;
        env.Run(() => impl.ApplyCounterAdditionalEffects(env.Map, p, p, 10, env.Clock.NowMs, ref type));
        Assert.Equal(0x0001, type & 0x0001);
        Assert.Equal(0, type & 0x0002);
    }
}
