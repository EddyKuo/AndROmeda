// Heal-type skills on undead targets (heal57, 2026-12-19). Expected behaviour from rathena (commit 1c33058):
//   skill.cpp:4413-4428 skill_castend_nodamage_id: AL_HEAL, ALL_RESURRECTION, PR_ASPERSIO and AB_HIGHNESSHEAL cast by a
//     player on an undead target (battle_check_undead, battle.cpp:7778-7794; undead_detect_type 0 = undead element) turn
//     into skill_castend_damage_id (heal.cpp:61-64, aspersio.cpp, highnessheal.cpp, resurrection.cpp: skill_attack BF_MAGIC);
//     on a non-enemy they fail with clif_skill_fail; a monster caster is not affected and heals;
//   battle.cpp:5891-5899 the damage: skill_calc_heal(..., heal = false) (half the heal, skill.cpp:607-608, the MATK part
//     and Highness Heal's global bonus after it, skill.cpp:693-742) or 40 for Aspersio; then attr_fix (Holy) unless
//     IgnoreElement (Aspersio); all four ignore MDEF (skill_db IgnoreDefense) except Resurrection;
//   skill.cpp:6919-6943 UNT_SANCTUARY: undead or demon enemies take skill_attack BF_MAGIC (val1 = lv + 3 hits,
//     skill.cpp:5817-5820, the group ends at 0, skill.cpp:12414-12418); everyone else heals, status_isimmune heals 0.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class UndeadHealTests
{
    private const int EvilDruidCard = 4141, GoldenThiefBugCard = 4128, CottonShirt = 2302 /* Cotton_Shirt_, 1 slot */, Guard = 2102 /* Guard_, 1 slot */;

    /// <summary>status_base_matk_min / _max for a player without a weapon (status.cpp, RENEWAL: the same value).</summary>
    private static int BaseMatk(Player p) =>
        p.Status.Int + p.Status.Int / 2 + p.Status.Dex / 5 + p.Status.Luk / 3 + p.Character.BaseLevel / 4;

    /// <summary>The two card scripts these tests need (item_db_etc.yml: Evil Druid "bonus bDefEle,Ele_Undead;", Golden Thief
    /// Bug "bonus bNoMagicDamage,100;"); Core tests run no item scripts, and each env has its own StatusCalcPort.</summary>
    private static FixedBonuses Cards() => new FixedBonuses()
        .Add(EvilDruidCard, SpType.SP_DEFELE, 9 /* Ele_Undead */)
        .Add(GoldenThiefBugCard, SpType.SP_NO_MAGIC_DAMAGE, 100);

    /// <summary>A player wearing an item with one card.</summary>
    private static void Wear(Func<Func<bool>, bool> run, GameData data, Player p, int nameId, int card, EquipPos pos)
    {
        data.Status.Scripts ??= Cards();
        var it = new InventoryItem { Index = p.Inventory.Count, NameId = nameId, Amount = 1, Identify = true };
        it.Cards[0] = card;
        p.Inventory.Add(it);
        Assert.True(run(() => InventoryOps.Equip(p, data, it.Index, (uint)pos)));
    }

    [Fact]
    public void HealOnAnUndeadMonsterDealsHalfTheHealAsHolyDamage()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out var client);
        var mob = env.AddMob("ORC_ZOMBIE", 12, 10); // undead element 1, 1586 HP
        var hp = mob.Hp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.AL_HEAL, 10, mob.Id)));
        env.Advance(1000);
        // skill_calc_heal default branch: (99 + INT) / 5 * 30 * 10 / 10, halved for the damage part, plus the base MATK;
        // Holy on Undead 1 is 125 % (db/re/attr_fix.yml)
        var expected = ((99 + p.Status.Int) / 5 * 30 * 10 / 10 / 2 + BaseMatk(p)) * 125 / 100;
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.AL_HEAL);
        Assert.Equal((uint)mob.Id, hit.TargetId);
        Assert.Equal(expected, hit.Damage);
        Assert.Equal(hp - expected, mob.Hp);
        Assert.DoesNotContain(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.AL_HEAL); // no heal shown
    }

    [Fact]
    public void HighnessHealOnAnUndeadMonsterUsesItsGlobalBonus()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out var client);
        var mob = env.AddMob("MD_ZOMBIE_80", 12, 10); // undead element 1, 4990 HP
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, ArchBishopSkills.AB_HIGHNESSHEAL, 1, env.Clock.NowMs, 0));
        env.Advance(1000); // battle_delay_damage
        // skill.cpp:545-547: (INT + 99) / 5 * 30, halved, + MATK, times 2 + 0.3 * (lv - 1) = 2, then Holy on Undead 1
        var expected = ((p.Status.Int + 99) / 5 * 30 / 2 + BaseMatk(p)) * 2 * 125 / 100;
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == ArchBishopSkills.AB_HIGHNESSHEAL);
        Assert.Equal(expected, hit.Damage);
        Assert.Equal(hp - expected, mob.Hp);
    }

    [Fact]
    public void AspersioOnAnUndeadMonsterDealsFortyIgnoringTheElement()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out var client);
        var mob = env.AddMob("ORC_ZOMBIE", 12, 10);
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.PR_ASPERSIO, 5, env.Clock.NowMs, 0));
        env.Advance(1000);
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.PR_ASPERSIO);
        Assert.Equal(40, hit.Damage); // battle.cpp:5897-5899; IgnoreElement and IgnoreDefense in skill_db
        Assert.Equal(hp - 40, mob.Hp);
        Assert.False(mob.Sc.Has(Sc.Aspersio));
    }

    [Fact]
    public void ResurrectionOnAnUndeadMonsterIsAnAttack()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out var client);
        var mob = env.AddMob("MD_ZOMBIE_80", 12, 10);
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.ALL_RESURRECTION, 4, env.Clock.NowMs, 0));
        env.Advance(1000);
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.ALL_RESURRECTION);
        Assert.True(hit.Damage > 0);
        Assert.Equal(Math.Max(0, hp - hit.Damage), mob.Hp);
    }

    [Fact]
    public void HealOnAnUndeadPlayerWhoIsNotAnEnemyFails()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out var client);
        var druid = env.AddPlayer(12, 10, out var druidClient, job: 1);
        Wear(env.Run, env.Data, druid, CottonShirt, EvilDruidCard, EquipPos.Armor);
        Assert.Equal(9, druid.Status.DefEle); // ELE_UNDEAD
        env.Run(() => Combat.StatusDamage(env.Map, null, druid, druid.Character.Hp / 2, 0));
        var hp = druid.Character.Hp;
        var sp = p.Character.Sp;
        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, druid, SkillIds.AL_HEAL, 10, env.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == SkillIds.AL_HEAL && a.Cause == 0 && a.Flag == 0);
        Assert.Equal(hp, druid.Character.Hp);
        Assert.Equal(sp, p.Character.Sp); // returns before the requirement is spent
        Assert.Empty(client.Of<ZcNotifySkill>());
        Assert.DoesNotContain(druidClient.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.AL_HEAL);
    }

    [Fact]
    public void HealOnAnUndeadPlayerOnAVersusMapHurts()
    {
        var env = new LeftoverGapTests.WorldEnv();
        env.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        var p = env.AddPlayer(10, 10, 8 /* Priest */, out var client, "AL_");
        var druid = env.AddPlayer(12, 10, 1, out _);
        Wear(env.Run, env.Data, druid, CottonShirt, EvilDruidCard, EquipPos.Armor);
        Assert.Equal(9, druid.Status.DefEle);
        var hp = druid.Character.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, druid, SkillIds.AL_HEAL, 10, env.Map.Now, 0));
        env.Advance(1000);
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.AL_HEAL);
        Assert.True(hit.Damage > 0);
        Assert.Equal(Math.Max(0, hp - hit.Damage), druid.Character.Hp);
    }

    [Fact]
    public void HealFromAMonsterHealsAnUndeadMonster()
    {
        var env = new SkillEnv();
        var caster = env.AddMob("ORC_ZOMBIE", 20, 20);
        var mob = env.AddMob("ORC_ZOMBIE", 21, 20);
        env.Run(() => Combat.StatusDamage(env.Map, null, mob, 1000, 0));
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, caster, mob, SkillIds.AL_HEAL, 5, env.Clock.NowMs, 0));
        Assert.True(mob.Hp > hp, $"{hp} -> {mob.Hp}"); // skill.cpp:4421: only a player caster turns it into an attack
    }

    [Fact]
    public void SanctuaryHurtsUndeadAndDemonMonstersLevelPlusThreeTimes()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 2, 2, out _);
        var zombie = env.AddMob("ORC_ZOMBIE", 30, 30); // undead
        var devil = env.AddMob("DEVIRUCHI", 31, 31);   // demon race, dark element
        int zhp = zombie.Hp, dhp = devil.Hp;
        env.Run(() => SkillImpls.Get(SkillIds.PR_SANCTUARY)!.CastEndPos2(env.Map, p, 30, 31, 1, env.Clock.NowMs, 0));
        env.Advance(6000);
        // lv 1: 100 halved, no MATK part (skill.cpp:698-703); Holy on Undead 1 and on Dark 1 are both 125 %: 62 a hit.
        // The caster stands out of sight of the cells, so the hits are counted from the HP.
        Assert.Equal(zhp + dhp - 4 * 62, zombie.Hp + devil.Hp); // val1 = lv + 3 hits in all
        Assert.True(zombie.Hp < zhp && devil.Hp < dhp);
        Assert.Equal(0, (zhp - zombie.Hp) % 62);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.PR_SANCTUARY);
    }

    [Fact]
    public void SanctuaryHealsAnImmuneTargetByZero()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out _);
        var friend = env.AddPlayer(12, 11, out var friendClient, job: 1);
        Wear(env.Run, env.Data, friend, Guard, GoldenThiefBugCard, EquipPos.HandL);
        Assert.Equal(100, RebellionSkills.StatusIsImmune(env.Map, friend));
        env.Run(() => Combat.StatusDamage(env.Map, null, friend, friend.Character.Hp / 2, 0));
        var hp = friend.Character.Hp;
        env.Run(() => SkillImpls.Get(SkillIds.PR_SANCTUARY)!.CastEndPos2(env.Map, p, 12, 12, 3, env.Clock.NowMs, 0));
        env.Advance(1500);
        Assert.Equal(hp, friend.Character.Hp); // skill.cpp:6935-6936: status_isimmune heals 0
        Assert.Contains(friendClient.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.AL_HEAL && u.Level == 0);
    }
}
