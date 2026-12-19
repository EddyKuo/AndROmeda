// Item bonuses that BonusPort parses and the battle / status / skill code now reads (docs/4-status/42-coverage/425-server-item-bonus-coverage.md).
// One test per group; the rathena lines are in the code under test.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using Xunit;

namespace RoServer.Core.Tests;

public sealed class ItemBonusReadTests
{
    private const int JobMage = 2;
    private const int RcDemiHuman = 7;

    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    private static Player Mage(SkillEnv env)
    {
        var p = env.AddPlayer(10, 10, out _, job: JobMage, baseLv: 50, intStat: 60, dex: 40);
        env.Learn(p, SkillIds.MG_FIREBOLT, 10);
        return p;
    }

    // ---- magic: battle_calc_cardfix BF_MAGIC (MagicCardFix) ----

    [Fact]
    public void MagicAddRaceRaisesMagicDamage()
    {
        var env = new SkillEnv();
        var p = Mage(env);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        var race = Combat.Side(mob).Race;
        long Dmg() => MagicAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, new ZeroRandom(), SkillIds.MG_FIREBOLT, 1, 0).Damage1;
        var before = Dmg();
        p.Status.Bonus.MagicAddRace[(race + 1) % 10] += 20; // another race: no change
        Assert.Equal(before, Dmg());
        p.Status.Bonus.MagicAddRace[race] += 20;
        Assert.True(Dmg() > before * 11 / 10); // +20% before MDEF (the cardfix comes ahead of the defense)
    }

    [Fact]
    public void TargetSubEleCutsMagicDamage()
    {
        var env = new SkillEnv();
        var p = Mage(env);
        var target = env.AddPlayer(13, 10, out _);
        long Dmg() => MagicAttack.Calc(Combat.Side(p), Combat.Side(target), env.Data, new ZeroRandom(), SkillIds.MG_FIREBOLT, 1, 0).Damage1;
        var before = Dmg();
        target.Status.Bonus.SubEleScript[3 /* ELE_FIRE */] += 50;
        Assert.InRange(Dmg(), before / 2 - 2, before / 2 + 2);
    }

    // ---- skill timing and cost (SkillItemBonus) ----

    [Fact]
    public void SkillCooldownAndBlowBonusesAreFoundBySkill()
    {
        var env = new SkillEnv();
        var p = Mage(env);
        p.Status.Bonus.SkillCooldown.Add(new ItemBonus { Id = SkillIds.MG_FIREBOLT, Val = -500 });
        p.Status.Bonus.SkillBlown.Add(new ItemBonus { Id = SkillIds.MG_FIREBOLT, Val = 2 });
        Assert.Equal(-500, SkillItemBonus.Cooldown(p, SkillIds.MG_FIREBOLT));
        Assert.Equal(0, SkillItemBonus.Cooldown(p, SkillIds.MG_COLDBOLT));
        Assert.Equal(2, SkillItemBonus.Blow(p, SkillIds.MG_FIREBOLT));
        Assert.Equal(0, SkillItemBonus.Blow(null, SkillIds.MG_FIREBOLT));
    }

    // ---- drains (battle_drain) ----

    [Fact]
    public void DrainRateAboveThousandAlwaysDrainsAPercent()
    {
        var b = new BonusState();
        b.RightWeapon.HpDrainRateRate = 1001;
        b.RightWeapon.HpDrainRatePer = 5;
        b.RightWeapon.SpDrainRace[RcDemiHuman] = 3;
        var (hp, sp) = ItemDrain.Amount(b, 1000, 1000, RcDemiHuman, 0, new SeededRandom(1));
        Assert.Equal((50, 3), (hp, sp));
        Assert.Equal(1, ItemDrain.CalcDrain(10, 1001, 5, new SeededRandom(1))); // at least 1
        Assert.Equal((0, 0), ItemDrain.Amount(b, 1000, 1000, -5, -5, new SeededRandom(1))); // no race, no class
    }

    // ---- regen and loss (pc_regen, pc_bleeding) ----

    [Fact]
    public void RegenBonusHealsEveryRateAndLossNeverKills()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        p.Character.Hp = 5;
        p.Status.Bonus.HpRegen.Add(new RegenBonus(3, 1000));
        env.Run(() => NaturalHeal.RegenBonuses(env.Map, p, 2500));
        Assert.Equal(11, p.Character.Hp); // two ticks, 500 ms carried over
        p.Status.Bonus.HpRegen.Clear();
        p.Status.Bonus.HpLoss.Add(new RegenBonus(100, 1000));
        env.Run(() => NaturalHeal.RegenBonuses(env.Map, p, 1000));
        Assert.Equal(1, p.Character.Hp);
    }

    // ---- autospell / addeff lists (pc_bonus_autospell, pc_bonus_addeff) ----

    [Fact]
    public void AutoSpellFromTheSameCardDoesNotStack()
    {
        var env = new SkillEnv();
        var b = new BonusState();
        b.Deferred.Add(new DeferredBonus(3, SpType.SP_AUTOSPELL, [SkillIds.MG_FIREBOLT, 3, 50], null, LrFlag.None, 4001));
        b.Deferred.Add(new DeferredBonus(3, SpType.SP_AUTOSPELL, [SkillIds.MG_FIREBOLT, 3, 50], null, LrFlag.None, 4001));
        b.Deferred.Add(new DeferredBonus(3, SpType.SP_AUTOSPELL, [SkillIds.MG_FIREBOLT, 3, 50], null, LrFlag.None, 4002));
        var l = ItemAutoEffects.Of(env.Data, b);
        Assert.Equal(2, l.AutoSpell.Count); // autospell_stacking: no; another card is its own entry
        var a = l.AutoSpell[0];
        Assert.Equal((SkillIds.MG_FIREBOLT, 3, 50), (a.Id, a.Lv, a.Rate));
        Assert.Equal(0x1 | 0x10 | 0x40 | 0x200, a.BattleFlag); // BF_WEAPON, both ranges, BF_NORMAL by default
        Assert.Equal(1, a.Flag); // a damage skill is cast on the target
    }

    [Fact]
    public void AddEffGetsDefaultFlagsAndMergesRates()
    {
        var env = new SkillEnv();
        var b = new BonusState();
        b.Deferred.Add(new DeferredBonus(2, SpType.SP_ADDEFF, [Sc.Stun, 300], null, LrFlag.None));
        b.Deferred.Add(new DeferredBonus(2, SpType.SP_ADDEFF, [Sc.Stun, 200], null, LrFlag.None));
        b.Deferred.Add(new DeferredBonus(2, SpType.SP_ADDEFF, [Sc.Poison, 100], null, LrFlag.Arrow));
        var l = ItemAutoEffects.Of(env.Data, b);
        Assert.Equal(2, l.AddEff.Count);
        var stun = l.AddEff[0];
        Assert.Equal((500, 0x02 | 0x04 | 0x08 | 0x10), (stun.Rate, stun.Flag)); // ATF_TARGET, both ranges, ATF_WEAPON
        Assert.True(stun.Duration > 0); // skill_get_time2 of the status's skill
        Assert.Equal((0, 100), (l.AddEff[1].Rate, l.AddEff[1].ArrowRate)); // an arrow's effect only for ranged hits
    }

    [Fact]
    public void AddEffStartsTheStatusOnAHit()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var target = env.AddPlayer(11, 10, out _);
        p.Status.Bonus.Deferred.Add(new DeferredBonus(2, SpType.SP_ADDEFF, [Sc.Stun, 10000], null, LrFlag.None));
        env.Run(() => ItemAutoEffects.OnAttack(env.Map, p, target, 0, 0x1 | 0x10 | 0x200));
        Assert.True(target.Sc.Has(Sc.Stun));
    }

    // ---- status: speed, perfect hit, double attack ----

    [Fact]
    public void ItemSpeedBonusSlowsOrHastes()
    {
        var sc = new StatusChanges();
        Assert.Equal(150 * 125 / 100, StatusChangeCalc.Speed(sc, 150, itemSpeed: 25));
        Assert.Equal(150 * 75 / 100, StatusChangeCalc.Speed(sc, 150, itemSpeed: -25));
        Assert.Equal(150, StatusChangeCalc.Speed(sc, 150));
    }

    // ---- drops (mob_getdroprate) ----

    [Fact]
    public void DropAddRaceRaisesTheDropRate()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.Data.Mobs.Get("ORK_WARRIOR")!;
        var before = Items.MobRewards.GetDropRate(p, mob, 1000, 100, env.Data.Battle);
        p.Status.Bonus.DropAddRace[mob.Race] += 50;
        Assert.Equal(before * 3 / 2, Items.MobRewards.GetDropRate(p, mob, 1000, 100, env.Data.Battle));
    }
}
