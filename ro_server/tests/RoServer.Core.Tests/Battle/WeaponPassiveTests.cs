// The masteries, HIT, critical and status parts of battle_calc_weapon_attack that single jobs bring: Running with bare hands,
// the Angers, Mild Wind, Main Ranger, Sword Training, Weapon Research, Divine Protection, ammunition by skill.
// rathena src/map/battle.cpp (commit 1c33058); each test names its lines.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests.Battle;

public sealed class WeaponPassiveTests
{
    /// <summary>Rolls the lowest weapon ATK, always hits, never criticals unless asked.</summary>
    private sealed class Fixed(int hit = 0, int cri = 999) : IBattleRandom
    {
        public int Next(int n) => n == 1000 ? cri : n == 100 ? hit : 0;
    }

    private const short Taekwon = 4046, StarGladiator = 4047;

    private static Player Add(SkillEnv env, short job, int weapon = 0, int str = 40, int baseLv = 99)
    {
        var p = env.AddPlayer(10, 10, out _, job: job, baseLv: baseLv);
        p.Character.Str = (short)str;
        if (weapon != 0) p.Inventory.Add(new InventoryItem { Index = 0, NameId = weapon, Amount = 1, Equip = (uint)EquipPos.HandR });
        Recalc(env, p);
        return p;
    }

    private static void Recalc(SkillEnv env, Player p) => env.Run(() => p.Status = env.Data.Status.Calc(p));

    /// <summary>A target without DEF, FLEE or LUK: what is left is the attack.</summary>
    private static BattleUnit Dummy(int race = 0, int ele = 0, int size = 1, int flee = -1000) =>
        new(null!, BlType.Mob, new StatusData { Size = size, Flee = flee }, 1, race, ele, 1, size);

    private static long Hit(SkillEnv env, Player p, BattleUnit target, int skill = 0, int lv = 0, IBattleRandom? rnd = null) =>
        env.Run(() => WeaponAttack.Calc(BattleUnits.Of(p), target, env.Data, rnd ?? new Fixed(), skill, lv).Damage1);

    [Fact]
    public void BareHandsTakeTheMasteryOfRunning() // 2373-2375: 10 ATK a level, falls through to MO_IRONHAND
    {
        var env = new SkillEnv();
        var p = Add(env, Taekwon);
        var before = Hit(env, p, Dummy());
        p.Skills[TaekwonSkills.TK_RUN] = 10;
        Assert.Equal(before + 100, Hit(env, p, Dummy()));
        var book = Add(env, Taekwon, weapon: 1550); // Book: no bare hand
        var with = Hit(env, book, Dummy());
        book.Skills[TaekwonSkills.TK_RUN] = 10;
        Assert.Equal(with, Hit(env, book, Dummy()));
    }

    [Theory]
    // battle_attack_sc_bonus 4675-4710: (99 + DEX 1 + LUK 1) / (12 - 3 * lv), at most 25 % a level; the star's has STR 40 too
    [InlineData(TaekwonSkills.SG_SUN_ANGER, 1, 11)] // 101 / 9
    [InlineData(TaekwonSkills.SG_MOON_ANGER, 3, 33)] // 101 / 3
    [InlineData(TaekwonSkills.SG_STAR_ANGER, 3, 47)] // 141 / 3
    public void AngerIsCappedAtTwentyFivePercentALevel(int skill, int lv, int rate)
    {
        var env = new SkillEnv();
        var p = Add(env, StarGladiator);
        p.Skills[skill] = lv;
        var mob = env.AddMob("PORING", 12, 10);
        // SC_MIRACLE takes every monster for the star's; without it (and without a hated class) there is nothing
        Assert.Equal(0, TaekwonSkills.AngerRate(p, mob, 40, 1, 1));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, TaekwonSc.Miracle, 100, 1, 60000));
        Assert.Equal(skill == TaekwonSkills.SG_STAR_ANGER ? rate : 0, TaekwonSkills.AngerRate(p, mob, 40, 1, 1));
        Assert.Equal(skill == TaekwonSkills.SG_STAR_ANGER ? 25 * lv : 0, TaekwonSkills.AngerRate(p, mob, 400, 1, 1)); // the limit
    }

    [Fact]
    public void AngerRaisesTheHit()
    {
        var env = new SkillEnv();
        var p = Add(env, StarGladiator);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, TaekwonSc.Miracle, 100, 1, 60000));
        var before = Hit(env, p, Combat.Side(mob));
        p.Skills[TaekwonSkills.SG_STAR_ANGER] = 3; // 141 / 3 = 47 %
        var after = Hit(env, p, Combat.Side(mob));
        Assert.InRange(after, before * 145 / 100, before * 149 / 100);
    }

    [Fact]
    public void MildWindGivesTheStatusAtkItsElement() // 3901-3909
    {
        var env = new SkillEnv();
        var p = Add(env, Taekwon);
        var fire = Dummy(ele: 3); // ELE_FIRE
        var plain = Hit(env, p, fire);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SageSc.WaterWeapon, 100, 1, 60000));
        Recalc(env, p);
        var endowed = Hit(env, p, fire); // the bare hand has no weapon ATK: only the status ATK counts
        Assert.Equal(plain, endowed);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, TaekwonSc.SevenWind, 100, 3, 60000));
        Assert.Equal(plain * 3 / 2, Hit(env, p, fire)); // water on fire 1: 150 %
    }

    [Theory]
    [InlineData(2, 25)] // RC_BRUTE
    [InlineData(3, 25)] // RC_PLANT
    [InlineData(5, 25)] // RC_FISH
    [InlineData(4, 0)] // RC_INSECT
    public void MainRangerAgainstBrutesPlantsAndFish(int race, int add) // 2295-2296
    {
        var env = new SkillEnv();
        var p = Add(env, 0);
        var before = Hit(env, p, Dummy(race));
        p.Skills[RangerSkills.RA_RANGERMAIN] = 5;
        Assert.Equal(before + add, Hit(env, p, Dummy(race)));
    }

    [Fact]
    public void SwordTrainingAndBreakthrough() // 2303-2306, 2334-2335
    {
        var env = new SkillEnv();
        var p = Add(env, 0, weapon: 1201); // Knife
        var before = Hit(env, p, Dummy());
        p.Skills[2474] = 5; // GN_TRAINING_SWORD
        Assert.Equal(before + 50, Hit(env, p, Dummy()));
        p.Skills[5075] = 5; // NV_BREAKTHROUGH: 15 * 5 + 25
        Assert.Equal(before + 150, Hit(env, p, Dummy()));
    }

    [Fact]
    public void WeaponResearchAndDoubleAttackAddHit() // 3297-3310
    {
        var env = new SkillEnv();
        var p = Add(env, 0, weapon: 1201);
        var flee = p.Status.Hit - 50; // 50 % to hit
        bool Hits(int roll) => env.Run(() => WeaponAttack.Calc(BattleUnits.Of(p), Dummy(flee: flee), env.Data, new Fixed(roll))).Level != DamageLevel.Flee;
        Assert.True(Hits(49));
        Assert.False(Hits(50));
        p.Skills[SkillIds.BS_WEAPONRESEARCH] = 10; // 50 + 50 * 20 / 100
        Assert.True(Hits(59));
        Assert.False(Hits(60));
        p.Skills[2474] = 5; // GN_TRAINING_SWORD with a dagger: + 15
        Assert.True(Hits(74));
        Assert.False(Hits(75));
    }

    [Fact]
    public void ACriticalDoubleAttackHasItsOwnType() // 5435-5445: DMG_MULTI_HIT_CRITICAL
    {
        var env = new SkillEnv();
        var p = Add(env, 6, weapon: 1201); // Thief
        p.Skills[SkillIds.TF_DOUBLE] = 10;
        p.Character.Luk = 50;
        Recalc(env, p);
        var d = env.Run(() => WeaponAttack.Calc(BattleUnits.Of(p), Dummy(), env.Data, new Fixed(cri: 0)));
        Assert.Equal((2, DamageType.MultiHitCritical), (d.Div, d.Type));
        d = env.Run(() => WeaponAttack.Calc(BattleUnits.Of(p), Dummy(), env.Data, new Fixed(cri: 999)));
        Assert.Equal((2, DamageType.MultiHit), (d.Div, d.Type));
    }

    [Fact]
    public void TheCriticalBonusIsHalfForASkill() // 5541-5553
    {
        var env = new SkillEnv();
        var p = Add(env, 0, weapon: 1201);
        p.Character.Luk = 50;
        Recalc(env, p);
        p.Skills[SkillIds.TF_DOUBLE] = 0;
        long Crit(int skill, int lv) => Hit(env, p, Dummy(), skill, lv, new Fixed(cri: 0));
        var normal = Crit(0, 0);
        var skill = env.Data.Skills.All.First(s => s.Nk.Contains("Critical") && s.SkillType == 1 && s.Id is NinjaSkills.NJ_KIRIKAGE);
        var cast = Crit(skill.Id, 1);
        p.Status.Bonus.CritAtkRate = 100;
        Assert.InRange(Crit(0, 0), normal * 2 - 3, normal * 2 + 3);
        Assert.InRange(Crit(skill.Id, 1), cast * 3 / 2 - 5, cast * 3 / 2 + 5);
    }

    [Fact]
    public void AmmunitionCountsForTheSkillsThatUseIt() // 2925-2958, 3431-3449
    {
        var env = new SkillEnv();
        var p = Add(env, 0, weapon: 1701); // Bow
        p.Status.ArrowAtk = 100;
        var bow = Hit(env, p, Dummy());
        var strafe = Hit(env, p, Dummy(), SkillIds.AC_DOUBLE, 1);
        var bash = Hit(env, p, Dummy(), SkillIds.SM_BASH, 1);
        p.Status.ArrowAtk = 0;
        Assert.Equal(bow - 100, Hit(env, p, Dummy()));
        Assert.True(strafe > Hit(env, p, Dummy(), SkillIds.AC_DOUBLE, 1));
        Assert.Equal(bash, Hit(env, p, Dummy(), SkillIds.SM_BASH, 1)); // Bash uses no arrow, whatever is in the hand
        var hand = Add(env, 0);
        var empty = Hit(env, hand, Dummy(), NinjaSkills.NJ_KUNAI, 1);
        hand.Status.ArrowAtk = 100; // a kunai thrown with bare hands
        Assert.True(Hit(env, hand, Dummy(), NinjaSkills.NJ_KUNAI, 1) > empty);
    }

    [Fact]
    public void TheAmmunitionsElementCounts() // 3480-3481
    {
        var env = new SkillEnv();
        var p = Add(env, 0);
        p.Status.ArrowAtk = 200;
        var plain = Hit(env, p, Dummy(ele: 3), NinjaSkills.NJ_SYURIKEN, 1);
        p.Status.Bonus.ArrowEle = 1; // ELE_WATER on fire
        Assert.True(Hit(env, p, Dummy(ele: 3), NinjaSkills.NJ_SYURIKEN, 1) > plain);
    }

    [Fact]
    public void AWeaponSkillHasTheElementOfTheWeapon() // skill_db "Element: Weapon", battle.cpp:3460-3476
    {
        var env = new SkillEnv();
        Assert.Equal(SkillData.EleWeapon, env.Data.Skills.Get(SkillIds.SM_BASH)!.GetElement(1));
        Assert.Equal(SkillData.EleEndowed, env.Data.Skills.Get(467 /* SL_STIN */)!.GetElement(1));
        Assert.Equal(SkillData.EleRandom, env.Data.Skills.Get(183 /* NPC_RANDOMATTACK */)!.GetElement(1));
        Assert.Equal(3, env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!.GetElement(1));
        var p = Add(env, 7, weapon: 1201);
        var rnd = new Water(); // whoever asks for a random element gets water
        var neutral = Hit(env, p, Dummy(ele: 2), SkillIds.SM_BASH, 10, rnd);
        Assert.Equal(neutral, Hit(env, p, Dummy(ele: 1), SkillIds.SM_BASH, 10, rnd));
        p.Status.Rhw.Ele = 3; // a fire weapon: 150 % on earth, 90 % on water, level 1
        Assert.True(Hit(env, p, Dummy(ele: 2), SkillIds.SM_BASH, 10, rnd) > neutral);
        Assert.True(Hit(env, p, Dummy(ele: 1), SkillIds.SM_BASH, 10, rnd) < neutral);
    }

    [Fact]
    public void TheBonusTablesHaveTheSizesOfTheHeaders() // a Class_All above the size is thrown away as an invalid bonus
    {
        string H(string f) => Path.Combine(TestData.Paths.Root, "src", "map", f);
        var cls = RathenaConstants.ReadEnum(H("mob.hpp"), "enum e_aegis_monsterclass : int8 {");
        Assert.Equal(BonusDims.ClassAll, cls["CLASS_ALL"]);
        Assert.Equal(BonusDims.ClassMax, cls["CLASS_MAX"]);
        Assert.All(Enum.GetValues<MobClass>(), c => Assert.Equal((int)c, cls["CLASS_" + c]));
        var ele = RathenaConstants.ReadEnum(H("map.hpp"), "enum e_element : int8{");
        Assert.Equal((BonusDims.EleAll, BonusDims.EleMax), (ele["ELE_ALL"], ele["ELE_MAX"]));
        var race = RathenaConstants.ReadEnum(H("map.hpp"), "enum e_race : int8{");
        Assert.Equal((BonusDims.RcAll, BonusDims.RcMax), (race["RC_ALL"], race["RC_MAX"]));
        var race2 = RathenaConstants.ReadEnum(H("map.hpp"), "enum e_race2 : uint8{");
        Assert.Equal(BonusDims.Rc2Max, race2["RC2_MAX"]);
    }

    private sealed class Water : IBattleRandom
    {
        public int Next(int n) => n == AttrFixDb.EleAll ? 1 : n == 1000 ? 999 : 0;
    }

    [Fact]
    public void DivineProtectionAndMainRangerAreSoftDef() // 4807-4828
    {
        var env = new SkillEnv();
        var p = Add(env, 0);
        var undead = env.AddMob("ZOMBIE", 12, 10);
        var willow = env.AddMob("WILOW", 13, 10);
        long Taken(Mob m) => env.Run(() => WeaponAttack.Calc(Combat.Side(m), BattleUnits.Of(p), env.Data, new Fixed()).Damage1);
        long z = Taken(undead), w = Taken(willow);
        p.Skills[SkillIds.AL_DP] = 2; // (99 / 25 + 3) * 2 + 0.5 = 14
        Assert.Equal(Math.Max(1, z - 14), Taken(undead));
        Assert.Equal(w, Taken(willow));
        p.Skills[RangerSkills.RA_RANGERMAIN] = 1; // 5 against a plant
        Assert.Equal(Math.Max(1, w - 5), Taken(willow));
    }

    [Fact]
    public void MadnessCancellerAndDrumAddEquipAtk() // 4556-4572: once, not twice as the status ATK does
    {
        var env = new SkillEnv();
        var p = Add(env, 0);
        var before = Hit(env, p, Dummy());
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, GunslingerSc.MadnessCancel, 100, 1, 60000));
        Recalc(env, p);
        Assert.Equal(before + 100, Hit(env, p, Dummy()));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, BardSc.DrumBattle, 100, 5, 60000)); // 15 + 5 * 5
        Recalc(env, p);
        Assert.Equal(before + 140, Hit(env, p, Dummy()));
    }

    [Fact]
    public void ShurikensHaveThrowingMastery() // 3821-3824
    {
        var env = new SkillEnv();
        var p = Add(env, 0);
        var before = Hit(env, p, Dummy(), NinjaSkills.NJ_SYURIKEN, 1);
        p.Skills[NinjaSkills.NJ_TOBIDOUGU] = 10; // 3 a level; the skill's ratio is 100 + 5
        Assert.Equal(before + 30 * 105 / 100, Hit(env, p, Dummy(), NinjaSkills.NJ_SYURIKEN, 1), 1.0);
    }
}
