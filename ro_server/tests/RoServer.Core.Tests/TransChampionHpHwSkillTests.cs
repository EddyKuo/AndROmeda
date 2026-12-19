using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Champion, High Priest and High Wizard skills (Skills/ChampionSkills.cs, HighPriestSkills.cs, HighWizardSkills.cs).</summary>
public sealed class TransChampionHpHwSkillTests
{
    private static Player Make(SkillEnv env, short job, string[] prefixes, out FakeClient client, int intStat = 1)
    {
        var p = env.AddPlayer(10, 10, out client, job: job, baseLv: 99, intStat: intStat, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(x => s.Name.StartsWith(x, StringComparison.Ordinal))))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    private static Player Champion(SkillEnv env, out FakeClient c) => Make(env, 4016, ["AL_", "MO_", "CH_"], out c);
    private static Player HighPriest(SkillEnv env, out FakeClient c) => Make(env, 4009, ["AL_", "PR_", "HP_", "MG_SRECOVERY"], out c, intStat: 50);
    private static Player HighWizard(SkillEnv env, out FakeClient c) => Make(env, 4010, ["MG_", "WZ_", "HW_"], out c, intStat: 99);

    private static int Ratio(SkillEnv env, Unit src, Unit target, int skillId, int lv)
    {
        var r = 100;
        env.Run(() => SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref r, 0));
        return r;
    }

    [Fact]
    public void ChampionCombosFollowComboFinish()
    {
        var env = new SkillEnv();
        var p = Champion(env, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => { for (var i = 0; i < 5; i++) SpiritBalls.Add(env.Map, p, 600_000, 5); });
        Assert.Equal(1, Combo.IsCombo(ChampionSkills.CH_TIGERFIST));
        Assert.Equal(1, Combo.IsCombo(ChampionSkills.CH_CHAINCRUSH));
        Assert.False(MonkSkills.CheckCombo(p, ChampionSkills.CH_TIGERFIST)); // no window
        env.Run(() => Combo.Run(env.Map, p, p, mob, SkillIds.MO_COMBOFINISH, 5, env.Clock.NowMs));
        Assert.Equal(SkillIds.MO_COMBOFINISH, p.Sc.Get(MonkSc.Combo)?.Val1);
        Assert.True(MonkSkills.CheckCombo(p, ChampionSkills.CH_TIGERFIST));
        Assert.True(MonkSkills.CheckCombo(p, ChampionSkills.CH_CHAINCRUSH));
        env.Run(() => Combo.Run(env.Map, p, p, mob, ChampionSkills.CH_TIGERFIST, 5, env.Clock.NowMs));
        Assert.Equal(ChampionSkills.CH_TIGERFIST, p.Sc.Get(MonkSc.Combo)?.Val1);
        Assert.False(MonkSkills.CheckCombo(p, ChampionSkills.CH_TIGERFIST)); // RENEWAL: Tiger Fist only after Combo Finish
        Assert.True(MonkSkills.CheckCombo(p, ChampionSkills.CH_CHAINCRUSH));
        // Chain Crush opens the Asura window only under Fury
        env.Run(() => Combo.Run(env.Map, p, p, mob, ChampionSkills.CH_CHAINCRUSH, 10, env.Clock.NowMs));
        Assert.False(p.Sc.Has(MonkSc.Combo));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MonkSc.ExplosionSpirits, 100, 5, 180_000));
        env.Run(() => Combo.Run(env.Map, p, p, mob, ChampionSkills.CH_CHAINCRUSH, 10, env.Clock.NowMs));
        Assert.Equal(ChampionSkills.CH_CHAINCRUSH, p.Sc.Get(MonkSc.Combo)?.Val1);
        Assert.True(MonkSkills.CheckCombo(p, SkillIds.MO_EXTREMITYFIST));
        Assert.Contains(client.Of<ZcSkillinfoUpdate2>(), u => u.SkillId == SkillIds.MO_EXTREMITYFIST && u.Inf == 4);
    }

    [Fact]
    public void ChampionRatios()
    {
        var env = new SkillEnv();
        var p = Champion(env, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        Assert.Equal(100 + 100 + 500 + p.Status.Str, Ratio(env, p, mob, ChampionSkills.CH_PALMSTRIKE, 5));
        Assert.Equal(100 + 400 + 750, Ratio(env, p, mob, ChampionSkills.CH_TIGERFIST, 5));
        Assert.Equal(2000, Ratio(env, p, mob, ChampionSkills.CH_CHAINCRUSH, 10));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SuraSc.GtEnergyGain, 100, 1, 60_000));
        Assert.Equal(3000, Ratio(env, p, mob, ChampionSkills.CH_CHAINCRUSH, 10)); // +50% with Gentle Touch - Energy Gain
    }

    [Fact]
    public void PalmStrikeHitsOneSecondAfterTheCast()
    {
        var env = new SkillEnv();
        var p = Champion(env, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, ChampionSkills.CH_PALMSTRIKE, 5, env.Clock.NowMs, 0));
        Assert.Equal(hp, mob.Hp);
        Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == p.Id && a.Type == (byte)DamageType.Endure);
        env.Advance(1000 + p.Status.Amotion + 500);
        Assert.True(mob.Hp < hp);
    }

    [Fact]
    public void TigerFistRootsAndZenCallsFiveSpheres()
    {
        var env = new SkillEnv();
        var p = Champion(env, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        for (var i = 0; i < 30 && !mob.Sc.Has(Sc.Ankle); i++)
            env.Run(() => SkillImpls.Get(ChampionSkills.CH_TIGERFIST)!.ApplyAdditionalEffects(env.Map, p, mob, 5, env.Clock.NowMs, 1, DamageLevel.Def));
        Assert.True(mob.Sc.Has(Sc.Ankle));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, ChampionSkills.CH_SOULCOLLECT, 1, env.Clock.NowMs, 0));
        Assert.Equal(5, SpiritBalls.Count(p));
    }

    [Fact]
    public void AssumptioRaisesDefAndHealingButFailsOnMonsters()
    {
        var env = new SkillEnv();
        var p = HighPriest(env, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, HighPriestSkills.HP_ASSUMPTIO, 5, env.Clock.NowMs, 0));
        Assert.False(mob.Sc.Has(HighPriestSc.Assumptio));
        var friend = env.AddPlayer(11, 11, out _, job: 4);
        var def = friend.Status.Def;
        var rnd = new MapBattleRandom(new SeededRandom(1));
        var before = MagicAttack.Heal(Combat.Side(p), Combat.Side(friend), env.Data, rnd, SkillIds.AL_HEAL, 10, heal: true);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, friend, HighPriestSkills.HP_ASSUMPTIO, 5, env.Clock.NowMs, 0));
        Assert.True(friend.Sc.Has(HighPriestSc.Assumptio));
        Assert.Equal(def + 250, friend.Status.Def);
        var after = MagicAttack.Heal(Combat.Side(p), Combat.Side(friend), env.Data, new MapBattleRandom(new SeededRandom(1)), SkillIds.AL_HEAL, 10, heal: true);
        Assert.True(after > before);
    }

    [Fact]
    public void BasilicaManaRechargeAndMeditatio()
    {
        var env = new SkillEnv();
        var p = HighPriest(env, out _);
        Assert.Equal(100 - 4 * 5, p.Status.Bonus.DspRate); // HP_MANARECHARGE 5
        var noMed = env.AddPlayer(12, 12, out _, job: 4009, baseLv: 99, intStat: 50, dex: 99);
        Assert.True(p.Status.MaxSp > noMed.Status.MaxSp); // HP_MEDITATIO +10%
        var rnd = () => new MapBattleRandom(new SeededRandom(1));
        Assert.True(MagicAttack.Heal(Combat.Side(p), null, env.Data, rnd(), SkillIds.AL_HEAL, 5, heal: true)
            > MagicAttack.Heal(Combat.Side(noMed), null, env.Data, rnd(), SkillIds.AL_HEAL, 5, heal: true));
        var dark = p.Status.Bonus.RightWeapon.AddEle[7];
        var holy = p.Status.Bonus.MagicAtkEle[6];
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, HighPriestSkills.HP_BASILICA, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(HighPriestSc.Basilica));
        Assert.Equal(dark + 25, p.Status.Bonus.RightWeapon.AddEle[7]);
        Assert.Equal(holy + 15, p.Status.Bonus.MagicAtkEle[6]);
    }

    [Fact]
    public void MagicPowerRaisesMatkForItsDuration()
    {
        var env = new SkillEnv();
        var p = HighWizard(env, out _);
        var (min, max) = (p.Status.MatkMin, p.Status.MatkMax);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, HighWizardSkills.HW_MAGICPOWER, 10, env.Clock.NowMs, 0));
        Assert.Equal(50, p.Sc.Get(HighWizardSc.MagicPower)!.Val3);
        Assert.Equal(min + min * 50 / 100, p.Status.MatkMin);
        Assert.Equal(max + max * 50 / 100, p.Status.MatkMax);
    }

    [Fact]
    public void MagicCrasherAndNapalmVulcanHit()
    {
        var env = new SkillEnv();
        var p = HighWizard(env, out _);
        Assert.Equal(p.Status.MatkMin, HighWizardSkills.MagicCrasherAtk(new StatusData { MatkMin = p.Status.MatkMin, MatkMax = p.Status.MatkMin }, new MapBattleRandom(new SeededRandom(1))));
        var mob = env.AddMob("GOLEM", 11, 10);
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, HighWizardSkills.HW_MAGICCRASHER, 1, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.True(mob.Hp < hp);
        Assert.Equal(350, Ratio(env, p, mob, HighWizardSkills.HW_NAPALMVULCAN, 5));
        var other = env.AddMob("GOLEM", 12, 10);
        var hp2 = other.Hp;
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, HighWizardSkills.HW_NAPALMVULCAN, 5, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.True(other.Hp < hp2); // splash
    }

    [Fact]
    public void GanbanteinRemovesUnitsAndGravitationHits()
    {
        var env = new SkillEnv();
        var p = HighWizard(env, out _);
        env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.MG_SAFETYWALL, 10, 15, 15, env.Clock.NowMs));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.MG_SAFETYWALL);
        var impl = SkillImpls.Get(HighWizardSkills.HW_GANBANTEIN)!;
        for (var i = 0; i < 20 && SkillUnits.Groups(env.Map).Any(g => g.SkillId == SkillIds.MG_SAFETYWALL); i++)
            env.Run(() => impl.CastEndPos2(env.Map, p, 15, 15, 1, env.Clock.NowMs, 0));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.MG_SAFETYWALL);

        var mob = env.AddMob("GOLEM", 20, 20);
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 20, 20, HighWizardSkills.HW_GRAVITATION, 5, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == HighWizardSkills.HW_GRAVITATION);
        env.Advance(1500);
        Assert.True(mob.Hp < hp);
        Assert.Equal(500, Ratio(env, p, mob, HighWizardSkills.HW_GRAVITATION, 5));
    }

    [Fact]
    public void SoulDrainGivesSpOnAMagicKill()
    {
        var env = new SkillEnv();
        var p = HighWizard(env, out var client);
        p.Character.Sp = 10;
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, p, p, mob, SkillIds.MG_COLDBOLT, 10, env.Clock.NowMs, 0));
        env.Advance(3000);
        Assert.True(mob.IsDead);
        Assert.Equal(10 + mob.Level * (95 + 15 * 10) / 100, p.Character.Sp);
        Assert.Contains(client.Of<ZcRecovery>(), r => r.Type == World.Sp.Sp_);
    }
}
