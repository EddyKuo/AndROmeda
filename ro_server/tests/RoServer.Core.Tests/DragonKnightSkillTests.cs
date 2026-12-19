using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>
/// Dragon Knight skills (Skills/DragonKnightSkills.cs). Expected values follow rathena src/map/skills/swordman/*.cpp,
/// skill.cpp, status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class DragonKnightSkillTests
{
    private const short JobDragonKnight = 4252;
    private const int RcFormless = 0, RcDemihuman = 7;

    private static Player DragonKnight(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: JobDragonKnight, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['D', 'K', '_', ..] or ['R', 'K', '_', ..] or ['K', 'N', '_', ..] or ['S', 'M', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, int pow = 0, int race = RcFormless, int maxHp = 0, int maxSp = 0) =>
        new(u, BlType.Pc, new StatusData { Pow = pow, MaxHp = maxHp, MaxSp = maxSp }, level, race, 0, 1, 1);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, 0);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (DragonKnightSkills.DK_CHARGINGPIERCE, "DK_CHARGINGPIERCE"), (DragonKnightSkills.DK_TWOHANDDEF, "DK_TWOHANDDEF"),
                     (DragonKnightSkills.DK_HACKANDSLASHER, "DK_HACKANDSLASHER"), (DragonKnightSkills.DK_DRAGONIC_AURA, "DK_DRAGONIC_AURA"),
                     (DragonKnightSkills.DK_MADNESS_CRUSHER, "DK_MADNESS_CRUSHER"), (DragonKnightSkills.DK_VIGOR, "DK_VIGOR"),
                     (DragonKnightSkills.DK_STORMSLASH, "DK_STORMSLASH"), (DragonKnightSkills.DK_DRAGONIC_BREATH, "DK_DRAGONIC_BREATH"),
                     (DragonKnightSkills.DK_DRAGONIC_PIERCE, "DK_DRAGONIC_PIERCE"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(DragonKnightSc.ChargingPierce, sc.IdOf("CHARGINGPIERCE"));
        Assert.Equal(DragonKnightSc.ChargingPierceCount, sc.IdOf("CHARGINGPIERCE_COUNT"));
        Assert.Equal(DragonKnightSc.DragonicAura, sc.IdOf("DRAGONIC_AURA"));
        Assert.Equal(DragonKnightSc.Vigor, sc.IdOf("VIGOR"));
        Assert.Equal(ApPort.ScTemporaryCommunion, sc.IdOf("TEMPORARY_COMMUNION"));
        Assert.Equal(DragonKnightSc.Vigor, env.Data.Skills.Get(DragonKnightSkills.DK_VIGOR)!.Sc);
        Assert.Equal(125, env.Data.Skills.Get(DragonKnightSkills.DK_VIGOR)!.Require.Ap[0]); // ApCost
    }

    [Theory]
    [InlineData(DragonKnightSkills.DK_DRAGONIC_AURA, 10, 99, 0, 36600)]      // 100 + 3650 * 10
    [InlineData(DragonKnightSkills.DK_DRAGONIC_AURA, 10, 200, 100, 75200)]   // (36600 + 1000) * 2
    [InlineData(DragonKnightSkills.DK_DRAGONIC_PIERCE, 5, 99, 0, 4550)]      // 900 + 3650
    [InlineData(DragonKnightSkills.DK_DRAGONIC_PIERCE, 5, 200, 100, 10500)]  // (4550 + 700) * 2
    [InlineData(DragonKnightSkills.DK_HACKANDSLASHER, 10, 200, 100, 22400)]  // (500 + 10000 + 700) * 2
    [InlineData(DragonKnightSkills.DK_STORMSLASH, 5, 99, 50, 4300)]          // 300 + 3750 + 250
    [InlineData(DragonKnightSkills.DK_MADNESS_CRUSHER, 5, 99, 0, 23500)]     // 1750 + 21750 (a monster: no weapon)
    public void Ratios(int skillId, int lv, int level, int pow, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(expected, Ratio(skillId, Side(mob, level, pow), Side(mob, 99), lv));
    }

    [Fact]
    public void DragonicAuraAddsAgainstDemihumansAndRaisesBreathAndPierce()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out _);
        // Aura 10 on a demi-human: 36600 + 1500
        Assert.Equal(38100, Ratio(DragonKnightSkills.DK_DRAGONIC_AURA, Side(p, 99), Side(p, 99, race: RcDemihuman), 10));
        // Breath 10, POW 0, max HP 100000, max SP 1000 without the aura:
        // 250 + 4000 = 4250, + 10 * 25000 * 5 / 100 = 12500, + 10 * 1000 * 5 / 100 = 500 -> 17250
        Assert.Equal(17250, Ratio(DragonKnightSkills.DK_DRAGONIC_BREATH, Side(p, 99, maxHp: 100000, maxSp: 1000), Side(p, 99), 10));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, DragonKnightSc.DragonicAura, 100, 10, 300000));
        // with it: 4250 + 17500 + 700 = 22450
        Assert.Equal(22450, Ratio(DragonKnightSkills.DK_DRAGONIC_BREATH, Side(p, 99, maxHp: 100000, maxSp: 1000), Side(p, 99), 10));
        Assert.Equal(4550 + 450, Ratio(DragonKnightSkills.DK_DRAGONIC_PIERCE, Side(p, 99), Side(p, 99), 5));
        // Dragon Breath base: with DK_DRAGONIC_AURA learned the POW / 5 counts, and the aura adds 10% per level
        Assert.Equal(1000L * (90 + 50 + 20) / 100 * 2, DragonKnightSkills.DragonBreathAura(Side(p, 99, pow: 100) with { Player = p }, 1000, 5));
        Assert.False(DragonKnightSkills.NoPatk(Combat.Side(p), RuneKnightSkills.RK_DRAGONBREATH));
    }

    [Fact]
    public void DragonicAuraCastStartsTheStatus()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => SkillImpls.Get(DragonKnightSkills.DK_DRAGONIC_AURA)!.CastEndDamageId(env.Map, p, mob, 10, env.Clock.NowMs, 0));
        Assert.Equal(10, p.Sc.Get(DragonKnightSc.DragonicAura)!.Val1);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == DragonKnightSkills.DK_DRAGONIC_AURA);
    }

    [Fact]
    public void ChargingPierceCountsToTenAndDoublesMadnessCrusher()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => DragonKnightSkills.AfterAttack(env.Map, p, mob, DragonKnightSkills.DK_MADNESS_CRUSHER, 100));
        Assert.False(p.Sc.Has(DragonKnightSc.ChargingPierceCount)); // needs SC_CHARGINGPIERCE
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, DragonKnightSc.ChargingPierce, 100, 10, 180000));
        for (var i = 0; i < 10; i++) env.Run(() => DragonKnightSkills.AfterAttack(env.Map, p, mob, SkillIds.KN_PIERCE, 100));
        Assert.Equal(10, p.Sc.Get(DragonKnightSc.ChargingPierceCount)!.Val1);
        var mobSide = Side(mob, 99);
        // a player with no weapon: 23500 doubled
        Assert.Equal(47000, Ratio(DragonKnightSkills.DK_MADNESS_CRUSHER, Side(p, 99), mobSide, 5));
        env.Run(() => DragonKnightSkills.AfterAttack(env.Map, p, mob, DragonKnightSkills.DK_MADNESS_CRUSHER, 100));
        Assert.False(p.Sc.Has(DragonKnightSc.ChargingPierceCount)); // the 11th hit uses the charge up
        env.Run(() => DragonKnightSkills.AfterAttack(env.Map, p, mob, SkillIds.KN_PIERCE, 0));
        Assert.False(p.Sc.Has(DragonKnightSc.ChargingPierceCount)); // no damage, no count
    }

    [Fact]
    public void VigorCostsHpAndRaisesShortNormalAttacks()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out _);
        env.Run(() => SkillImpls.Get(DragonKnightSkills.DK_VIGOR)!.CastEndNoDamageId(env.Map, p, p, 10, env.Clock.NowMs, 0));
        var v = p.Sc.Get(DragonKnightSc.Vigor)!;
        Assert.Equal(10, v.Val2); // 100 - 10 * 9
        var hp = p.Character.Hp;
        env.Run(() => ThirdJobExtras.WeaponCalcCost(env.Map, p));
        Assert.Equal(hp - 10, p.Character.Hp);
        var mob = env.AddMob("PORING", 12, 10);
        Assert.Equal(1000 + 1000 * 250 / 100, DragonKnightSkills.VigorDamage(Combat.Side(p), Side(mob, 99), 1000, 0x10));
        Assert.Equal(1000 + 1000 * 350 / 100, DragonKnightSkills.VigorDamage(Combat.Side(p), Side(mob, 99, race: RcDemihuman), 1000, 0x10));
        Assert.Equal(1000, DragonKnightSkills.VigorDamage(Combat.Side(p), Side(mob, 99), 1000, 0x40)); // BF_LONG
    }

    [Fact]
    public void HackAndSlasherIsRangedWithASpearAndTwoHandDefAddsSizeReduction()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out _);
        p.Status.Weapon = 5; // W_2HSPEAR
        Assert.True(DragonKnightSkills.LongRange(Combat.Side(p), DragonKnightSkills.DK_HACKANDSLASHER));
        p.Status.Weapon = 3; // W_2HSWORD
        Assert.False(DragonKnightSkills.LongRange(Combat.Side(p), DragonKnightSkills.DK_HACKANDSLASHER));
        var b = new BonusState();
        DragonKnightSkills.PcPassives(p, b);
        Assert.Equal([10, 15, 18], b.WeaponSubSize[..3]);
    }

    [Fact]
    public void DragonicBreathNeedsTheDragon()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out var client);
        var s = env.Data.Skills.Get(DragonKnightSkills.DK_DRAGONIC_BREATH)!;
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, s, 10)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == DragonKnightSkills.DK_DRAGONIC_BREATH && a.Cause == 25);
        p.Character.Option |= UnitOption.OptionDragon1;
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, s, 10)));
    }

    // ---- Servant Weapon family ----

    private static void Self(SkillEnv env, Player p, int skillId, int lv) =>
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, skillId, lv, env.Clock.NowMs, 0));

    [Fact]
    public void ServantIdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        Assert.Equal(DragonKnightSkills.DK_SERVANTWEAPON, env.Data.Skills.IdOf("DK_SERVANTWEAPON"));
        Assert.Equal(DragonKnightSkills.DK_SERVANTWEAPON_ATK, env.Data.Skills.IdOf("DK_SERVANTWEAPON_ATK"));
        Assert.Equal(DragonKnightSkills.DK_SERVANT_W_SIGN, env.Data.Skills.IdOf("DK_SERVANT_W_SIGN"));
        Assert.Equal(DragonKnightSkills.DK_SERVANT_W_PHANTOM, env.Data.Skills.IdOf("DK_SERVANT_W_PHANTOM"));
        Assert.Equal(DragonKnightSkills.DK_SERVANT_W_DEMOL, env.Data.Skills.IdOf("DK_SERVANT_W_DEMOL"));
        Assert.Equal(DragonKnightSc.ServantWeapon, env.Data.StatusChanges.IdOf("SERVANTWEAPON"));
        Assert.Equal(DragonKnightSc.ServantSign, env.Data.StatusChanges.IdOf("SERVANT_SIGN"));
    }

    [Fact]
    public void ServantRatios()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var src = Side(mob, 200);
        var t = Side(mob, 99);
        // RE_LVL_DMOD(100) doubles at base level 200
        Assert.Equal((600 + 850 * 5) * 2, Ratio(DragonKnightSkills.DK_SERVANTWEAPON_ATK, src, t, 5)); // 9700
        Assert.Equal((200 + 300 * 5) * 2, Ratio(DragonKnightSkills.DK_SERVANT_W_PHANTOM, src, t, 5)); // 3400
        Assert.Equal(500 * 5 * 2, Ratio(DragonKnightSkills.DK_SERVANT_W_DEMOL, src, t, 5)); // 5000
        Assert.Equal((500 + 5 * 20) * 2, Ratio(DragonKnightSkills.DK_SERVANT_W_DEMOL, Side(mob, 200, pow: 20), t, 1));
    }

    [Fact]
    public void ServantWeaponGivesFiveServantsAndRefillsThem()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out var client);
        Self(env, p, DragonKnightSkills.DK_SERVANTWEAPON, 5);
        Assert.True(p.Sc.Has(DragonKnightSc.ServantWeapon));
        Assert.Equal(5, p.SkillState.ServantBall);
        Assert.Contains(client.Of<ZcSpirits>(), s => s.Aid == (uint)p.Id && s.Num == 5);
        env.Run(() => DragonKnightSkills.DelServantBall(env.Map, p, 3));
        Assert.Equal(2, p.SkillState.ServantBall);
        env.Advance(500); // Duration2 at level 5 is 500 ms
        Assert.Equal(5, p.SkillState.ServantBall);
        env.Run(() => StatusChange.End(env.Map, p, DragonKnightSc.ServantWeapon));
        Assert.Equal(0, p.SkillState.ServantBall);
    }

    [Fact]
    public void SignAndDemolitionNeedServantsButPhantomDoesNot()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out var client);
        var sign = env.Data.Skills.Get(DragonKnightSkills.DK_SERVANT_W_SIGN)!;
        var phantom = env.Data.Skills.Get(DragonKnightSkills.DK_SERVANT_W_PHANTOM)!;
        var demol = env.Data.Skills.Get(DragonKnightSkills.DK_SERVANT_W_DEMOL)!;
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, sign, 1)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == DragonKnightSkills.DK_SERVANT_W_SIGN && a.Cause == (byte)SkillFail.Spirits);
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, demol, 1)));
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, phantom, 1)));
        env.Run(() => DragonKnightSkills.AddServantBall(env.Map, p, 5));
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, sign, 1)));
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, demol, 1)));
        // Phantom with 3 of the 5 it costs: uses the 3 (servantball_old = 3)
        env.Run(() => DragonKnightSkills.DelServantBall(env.Map, p, 2));
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, phantom, 1)));
        Assert.Equal(3, p.SkillState.ServantBallOld);
        env.Run(() => UnitSkill.Consume(env.Map, p, sign, 1, 1));
        Assert.Equal(2, p.SkillState.ServantBall); // Sign costs one servant
    }

    [Fact]
    public void SignMarksTheTargetAndPhantomAndDemolitionOnlyHitMarkedTargets()
    {
        var env = new SkillEnv();
        var p = DragonKnight(env, 10, 10, out _);
        var marked = env.AddMob("PORING", 12, 10);
        var other = env.AddMob("PORING", 10, 12);
        var phantom = SkillImpls.Get(DragonKnightSkills.DK_SERVANT_W_PHANTOM)!;
        Assert.False(env.Run(() => phantom.CheckUseTarget(env.Map, p, marked, 1)));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, marked, DragonKnightSkills.DK_SERVANT_W_SIGN, 1, env.Clock.NowMs, 0));
        Assert.Equal(p.Id, marked.Sc.Get(DragonKnightSc.ServantSign)!.Val1);
        Assert.Equal(marked.Id, p.SkillState.ServantSign[0]);
        Assert.True(env.Run(() => phantom.CheckUseTarget(env.Map, p, marked, 1)));
        // Sign level 1 has one slot: a second target fails in unit_skilluse_id2, the marked one is still fine
        var sign = SkillImpls.Get(DragonKnightSkills.DK_SERVANT_W_SIGN)!;
        Assert.False(env.Run(() => sign.CheckUseTarget(env.Map, p, other, 1)));
        Assert.True(env.Run(() => sign.CheckUseTarget(env.Map, p, marked, 1)));
        Assert.True(env.Run(() => sign.CheckUseTarget(env.Map, p, other, 2)));

        var hpMarked = marked.Hp;
        var hpOther = other.Hp;
        env.Run(() => DragonKnightSkills.AddServantBall(env.Map, p, 5));
        p.SkillState.ServantBallOld = 0;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, DragonKnightSkills.DK_SERVANT_W_DEMOL, 5, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(marked.Hp < hpMarked || marked.IsDead);
        Assert.Equal(hpOther, other.Hp);

        // the mark ends with its duration and frees the caster's slot
        env.Run(() => StatusChange.End(env.Map, marked, DragonKnightSc.ServantSign));
        Assert.Equal(0, p.SkillState.ServantSign[0]);
    }
}
