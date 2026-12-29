// Statuses and passives of the player's status calculation that the careers use: speed potions, foods against Cash Shop foods,
// the passives of guns, maces, books, dances and Super Novices, Slow Potion, an Assassin's Improve Dodge on foot, SC_DEF_RATE.
// rathena src/map/status.cpp, battle.cpp and skill.cpp (commit 1c33058); each test names its lines. The scripts of the
// foods themselves (status.yml Script) need the script layer: Integration.Tests/StatusScriptTests.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class StatusPassiveTests
{
    private static Player Add(SkillEnv env, short job = 0, int weapon = 0, int agi = 1, int baseLv = 99)
    {
        var p = env.AddPlayer(10, 10, out _, job: job, baseLv: baseLv);
        p.Character.Agi = (short)agi;
        if (weapon != 0) p.Inventory.Add(new InventoryItem { Index = 0, NameId = weapon, Amount = 1, Equip = (uint)EquipPos.HandR });
        return Recalc(env, p);
    }

    private static Player Recalc(SkillEnv env, Player p)
    {
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        return p;
    }

    private static bool Start(SkillEnv env, Player p, int type, int val1, int val2 = 0) =>
        env.Run(() => StatusChange.Start(env.Map, p, p, type, 10000, val1, val2, 0, 0, 60000, ScStart.NoAvoid));

    [Fact]
    public void ASpeedPotionRaisesTheAspd() // status.cpp:8285-8290
    {
        var env = new SkillEnv();
        var p = Add(env, agi: 100);
        var bare = p.Status.Amotion;
        Assert.True(Start(env, p, 55, 4)); // Concentration Potion (645): SC_ASPDPOTION0,1800000,4
        var one = p.Status.Amotion;
        Assert.Equal(bare - 20, one); // + 4 * AGI 100 / 200 = 2 ASPD
        Assert.True(Start(env, p, 57, 9)); // Berserk Potion (657): SC_ASPDPOTION2,1800000,9
        // the strongest one alone counts: 9 * 100 / 200 = 4.5
        Assert.InRange(bare - p.Status.Amotion, 40, 50);
        Assert.Equal(200, p.Sc.Get(57)!.Val2); // 50 * (2 + 2), status.cpp:11131-11136
    }

    [Theory]
    [InlineData(203, 303)] // STR
    [InlineData(204, 304)] // AGI
    [InlineData(205, 305)] // VIT
    [InlineData(206, 307)] // INT
    [InlineData(207, 306)] // DEX
    [InlineData(208, 308)] // LUK
    public void AWeakerFoodDoesNotStartOverTheOtherKind(int food, int cash) // status.cpp:10464-10511
    {
        var env = new SkillEnv();
        var p = Add(env);
        Assert.True(Start(env, p, cash, 10));
        Assert.False(Start(env, p, food, 9));
        Assert.True(Start(env, p, food, 10));
        env.Run(() => StatusChange.End(env.Map, p, cash));
        Assert.False(Start(env, p, cash, 5));
    }

    [Fact]
    public void GunPassivesNeedAGun() // status.cpp:4491-4498, 2392-2393
    {
        var env = new SkillEnv();
        var gun = Add(env, job: 24, weapon: 13101, agi: 100); // Six Shooter
        var (hit, range, amotion) = (gun.Status.Hit, gun.Status.Rhw.Range, gun.Status.Amotion);
        gun.Skills[GunslingerSkills.GS_SINGLEACTION] = 10;
        gun.Skills[GunslingerSkills.GS_SNAKEEYE] = 10;
        Recalc(env, gun);
        Assert.Equal((hit + 30, range + 10), (gun.Status.Hit, gun.Status.Rhw.Range));
        Assert.InRange(amotion - gun.Status.Amotion, 20, 30); // (10 + 1) / 2 = 5, * 100 / 200
        var knife = Add(env, weapon: 1201);
        hit = knife.Status.Hit;
        knife.Skills[GunslingerSkills.GS_SINGLEACTION] = 10;
        knife.Skills[GunslingerSkills.GS_SNAKEEYE] = 10;
        Assert.Equal(hit, Recalc(env, knife).Status.Hit);
    }

    [Fact]
    public void SnakeEyeLengthensTheGunSkills() // skill.cpp:342-347: GS_SNAKEEYE, not GS_SPREADATTACK
    {
        var env = new SkillEnv();
        var p = Add(env, job: 24, weapon: 13101);
        var shot = env.Data.Skills.Get(GunslingerSkills.GS_PIERCINGSHOT)!;
        var range = SkillTree.Range2(p, shot, 1, env.Data);
        p.Skills[GunslingerSkills.GS_SPREADATTACK] = 10;
        Assert.Equal(range, SkillTree.Range2(p, shot, 1, env.Data));
        p.Skills[GunslingerSkills.GS_SNAKEEYE] = 10;
        Assert.Equal(range + 10, SkillTree.Range2(p, shot, 1, env.Data));
    }

    [Fact]
    public void MaceMasteryGivesCriticalsWithAMaceOnly() // status.cpp:4531-4532 (RENEWAL)
    {
        var env = new SkillEnv();
        foreach (var (weapon, add) in new[] { (1501, 100), (1201, 0) }) // Club, Knife
        {
            var p = Add(env, weapon: weapon);
            var cri = p.Status.Cri;
            p.Skills[SkillIds.PR_MACEMASTERY] = 10;
            Assert.Equal(cri + add, Recalc(env, p).Status.Cri);
        }
    }

    [Fact]
    public void DanceLessonsGiveCriticals() // status.cpp:4529-4530
    {
        var env = new SkillEnv();
        var p = Add(env);
        var cri = p.Status.Cri;
        p.Skills[SkillIds.DC_DANCINGLESSON] = 10;
        Assert.Equal(cri + 100, Recalc(env, p).Status.Cri);
    }

    [Fact]
    public void AdvancedBookQuickensABook() // status.cpp:2388-2389
    {
        var env = new SkillEnv();
        var p = Add(env, job: 16, weapon: 1550, agi: 100); // Sage, Book
        var amotion = p.Status.Amotion;
        p.Skills[SkillIds.SA_ADVANCEDBOOK] = 10; // (10 - 1) / 2 + 1 = 5
        Assert.InRange(amotion - Recalc(env, p).Status.Amotion, 20, 30);
    }

    [Fact]
    public void BreakthroughAndTranscendenceGiveHpSpMatkAndHealing() // status.cpp:3159-3162, 3323-3326, 7432-7435, skill.cpp:626-638
    {
        var env = new SkillEnv();
        var p = Add(env);
        var (hp, sp, matk) = (p.Status.MaxHp, p.Status.MaxSp, p.Status.MatkMin);
        int Heal() => MagicAttack.Heal(BattleUnits.Of(p), BattleUnits.Of(p), env.Data, new MapBattleRandom(new SeededRandom(1)), SkillIds.PR_SANCTUARY, 5, heal: true);
        Assert.Equal(500, Heal());
        p.Skills[5075] = 5; // NV_BREAKTHROUGH
        Recalc(env, p);
        Assert.Equal((hp + 2000, sp + 200, matk), (p.Status.MaxHp, p.Status.MaxSp, p.Status.MatkMin));
        Assert.Equal(550, Heal());
        p.Skills[5077] = 5; // NV_TRANSCENDENCE
        Recalc(env, p);
        Assert.Equal((hp + 4000, sp + 400, matk + 100), (p.Status.MaxHp, p.Status.MaxSp, p.Status.MatkMin));
        Assert.Equal(625, Heal());
        Start(env, p, 267, 20); // SC_INCHEALRATE (skill.cpp:671-675)
        Assert.Equal(725, Heal());
    }

    [Fact]
    public void WalkSpeedOfAssassinsAndSlowPotions() // status.cpp:8155-8156, 8098-8099, 8221-8222
    {
        var env = new SkillEnv();
        var p = Add(env, job: 12);
        Assert.Equal(150, p.Status.Speed);
        p.Skills[SkillIds.TF_MISS] = 10;
        Assert.Equal(135, Recalc(env, p).Status.Speed);
        Start(env, p, 64, 100); // Slow Potion: SC_SLOWDOWN,5000,100
        Assert.Equal(285, p.Status.Speed);
        env.Run(() => StatusChange.End(env.Map, p, 64));
        Start(env, p, 277, 50); // SC_WALKSPEED
        Assert.Equal(270, p.Status.Speed);
        var thief = Add(env, job: 6);
        thief.Skills[SkillIds.TF_MISS] = 10;
        Assert.Equal(150, Recalc(env, thief).Status.Speed); // a Thief does not walk faster
    }

    [Fact]
    public void DefenseAndDamagePotionsChangeTheDamage() // battle.cpp:932-933, 1151-1152, 2004-2007
    {
        var env = new SkillEnv();
        var a = Add(env, job: 2, baseLv: 99);
        var b = Add(env);
        long Magic() => env.Run(() => MagicAttack.Calc(BattleUnits.Of(a), BattleUnits.Of(b), env.Data, new MapBattleRandom(new SeededRandom(1)), SkillIds.MG_COLDBOLT, 1, 0).Damage1);
        a.Character.Int = 99;
        Recalc(env, a);
        var plain = Magic();
        Start(env, b, 265, 30); // Carp Skewer: SC_MDEF_RATE,5000,30
        var less = Magic();
        long soft = b.Status.Mdef2; // comes off after the 30 %: the card part runs before the MDEF (battle.cpp:6004-6097)
        Assert.InRange(less, (plain + soft) * 70 / 100 - soft - 2, (plain + soft) * 70 / 100 - soft + 2);
        env.Run(() => StatusChange.End(env.Map, b, 265));
        Assert.True(plain == Magic(), $"{plain} != {Magic()}: MDEF {b.Status.Mdef}+{b.Status.Mdef2}, MATK {a.Status.MatkMin}-{a.Status.MatkMax}");
        Start(env, a, 740, 15); // Blue Herb Activator: SC_ADD_MATK_DAMAGE,500000,15
        var more = Magic();
        Assert.True(more >= plain * 113 / 100 && more <= plain * 116 / 100,
            $"{plain} -> {more}: MDEF {b.Status.Mdef}+{b.Status.Mdef2}, MATK {a.Status.MatkMin}-{a.Status.MatkMax}, INT {a.Status.Int}, element {b.Status.DefEle}");
    }
}
