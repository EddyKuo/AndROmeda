using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Monster ground units (Skills/MonsterUnitSkills.cs). Expected values follow rathena src/map/skills/npc/*.cpp,
/// skill.cpp and battle.cpp (commit 1c33058) as cited in that file.
/// </summary>
public sealed class MonsterUnitSkillTests
{
    [Fact]
    public void IdsMatchTheDatabase()
    {
        var env = new SkillEnv();
        foreach (var (id, name, unit) in new[]
                 {
                     (MonsterUnitSkills.NPC_EVILLAND, "NPC_EVILLAND", MonsterUnitSkills.UntEvilLand),
                     (MonsterUnitSkills.NPC_VENOMFOG, "NPC_VENOMFOG", MonsterUnitSkills.UntVenomFog),
                     (MonsterUnitSkills.NPC_ICEMINE, "NPC_ICEMINE", MonsterUnitSkills.UntIceMine),
                     (MonsterUnitSkills.NPC_FLAMECROSS, "NPC_FLAMECROSS", MonsterUnitSkills.UntFlameCross),
                     (MonsterUnitSkills.NPC_HELLBURNING, "NPC_HELLBURNING", MonsterUnitSkills.UntHellBurning),
                     (MonsterUnitSkills.NPC_CANE_OF_EVIL_EYE, "NPC_CANE_OF_EVIL_EYE", MonsterUnitSkills.UntCaneOfEvilEye),
                 })
        {
            Assert.Equal(id, env.Data.Skills.IdOf(name));
            Assert.Equal(unit, env.Data.Skills.Get(id)!.UnitId);
        }
    }

    [Fact]
    public void LayoutsAreSanctuarysAndTheCross()
    {
        var env = new SkillEnv();
        Assert.Equal(21, MonsterUnitSkills.Layout(env.Data.Skills.Get(MonsterUnitSkills.NPC_EVILLAND)!)!.Count);
        var cross = MonsterUnitSkills.Layout(env.Data.Skills.Get(MonsterUnitSkills.NPC_FLAMECROSS)!)!;
        Assert.Equal(8, cross.Count);
        Assert.DoesNotContain((0, 0), cross); // skill.cpp:14282-14289: the centre is left out
    }

    [Theory]
    [InlineData(MonsterUnitSkills.NPC_VENOMFOG, 3, 1000)] // 100 + 600 + 100 * 3
    [InlineData(MonsterUnitSkills.NPC_HELLBURNING, 1, 1000)] // 100 + 900
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 11, 10);
        var side = Combat.Side(mob);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(side, side, lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void IceMineDamageIsWeaponAttackTimesTwentyPerLevel()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        Assert.Equal((long)Combat.Side(mob).Status.Rhw.Atk * 20 * 3, MonsterUnitSkills.MagicBase(Combat.Side(mob), MonsterUnitSkills.NPC_ICEMINE, 3));
        Assert.Null(MonsterUnitSkills.MagicBase(Combat.Side(mob), MonsterUnitSkills.NPC_VENOMFOG, 3));
    }

    [Fact]
    public void EvilLandHealsUndeadMonstersAndHurtsPlayers()
    {
        var env = new SkillEnv();
        var caster = env.AddMob("ORK_WARRIOR", 30, 30);
        var p = env.AddPlayer(10, 10, out _);
        p.Character.MaxHp = p.Character.Hp = 5000;
        var zombie = env.AddMob("ZOMBIE", 11, 10); // undead
        env.Run(() => Combat.StatusDamage(env.Map, null, zombie, zombie.MaxHp / 2, 0));
        var zombieHp = Combat.Hp(zombie);
        env.Run(() => SkillUnits.Place(env.Map, caster, MonsterUnitSkills.NPC_EVILLAND, 1, 10, 10, env.Clock.NowMs));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.UnitId == MonsterUnitSkills.UntEvilLand);
        env.Advance(1000);
        Assert.True(Combat.Hp(zombie) > zombieHp);
        Assert.True(p.Character.Hp < 5000);
        Assert.Equal(100, MonsterUnitSkills.HealBase(MonsterUnitSkills.NPC_EVILLAND, 1));
        Assert.Equal(666, MonsterUnitSkills.HealBase(MonsterUnitSkills.NPC_EVILLAND, 7));
    }

    [Fact]
    public void FlameCrossHitsAPlayerOnAnArm()
    {
        var env = new SkillEnv();
        var caster = env.AddMob("ORK_WARRIOR", 30, 30);
        var p = env.AddPlayer(12, 10, out _);
        p.Character.MaxHp = p.Character.Hp = 100000;
        env.Run(() => SkillUnits.Place(env.Map, caster, MonsterUnitSkills.NPC_FLAMECROSS, 1, 10, 10, env.Clock.NowMs));
        env.Advance(1000);
        Assert.True(p.Character.Hp < 100000);
    }
}
