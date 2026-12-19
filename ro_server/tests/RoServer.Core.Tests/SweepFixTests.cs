// Fixes for the differences the live skill sweep found between ro_server and rAthena
// (docs/4-status/43-testing/436-skill-cases-roserver.md). Expected behaviour from rathena (commit 1c33058), cited per test.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SweepFixTests
{
    private static Player Learned(SkillEnv env, int job, int baseLv, out FakeClient client, params string[] prefixes)
    {
        var p = env.AddPlayer(10, 10, out client, job: (short)job, baseLv: baseLv, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(x => s.Name.StartsWith(x, StringComparison.Ordinal))))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    private static InventoryItem Give(SkillEnv env, Player p, int nameId, int amount = 1)
    {
        var it = new InventoryItem { Index = p.Inventory.Count == 0 ? 0 : p.Inventory.Max(i => i.Index) + 1, NameId = nameId, Amount = amount, Identify = true };
        p.Inventory.Add(it);
        p.Status.Weight += (env.Data.Items.Get(nameId)?.Weight ?? 0) * amount;
        return it;
    }

    private static readonly Lazy<HomunculusDb> Homs = new(() => HomunculusDb.Load(TestData.Paths, TestData.Items, SkillData_.Skills));

    private static GameData WithHomunculi(GameData d) => new()
    {
        Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
        AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
        Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
        Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, Homunculi = Homs.Value,
    };

    // skill.cpp:4242-4246, 5440-5446: a skill with no implementation returns before skill_consume_requirement, so the arrow stays
    [Fact]
    public void UnimplementedSkillKeepsTheArrow()
    {
        var env = new SkillEnv();
        var p = Learned(env, 3, 99, out var client, "AC_");
        var arrow = Give(env, p, 1750, 10);
        arrow.Equip = (uint)EquipPos.Ammo;
        var mob = env.AddMob("PORING", 12, 10);
        var id = env.Data.Skills.All.First(s => SkillImpls.Get(s.Id) is null && UnitSkill.CastTypeOf(s) == CastType.Damage
            && s.Id is > 0 and < 10000).Id;
        p.SkillState.ArrowAtk = true;
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, id, 1, env.Map.Now, 0));
        Assert.Equal(10, arrow.Amount);
    }

    // clif.cpp:6007-6018, pc.cpp:2170-2171: display_skill_fail 2 hides USESKILL_FAIL_SKILLINTERVAL unless showdelay is on
    [Fact]
    public void SkillIntervalMessageIsHiddenByDefault()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        UnitSkill.Fail(p, SkillIds.MO_CHAINCOMBO, SkillFail.SkillInterval);
        Assert.Empty(client.Of<ZcAckTouseskill>());
        UnitSkill.Fail(p, SkillIds.MO_CHAINCOMBO, SkillFail.Level);
        Assert.Single(client.Of<ZcAckTouseskill>());
        p.SkillState.ShowDelay = true; // @showdelay
        UnitSkill.Fail(p, SkillIds.MO_CHAINCOMBO, SkillFail.SkillInterval);
        Assert.Equal(2, client.Of<ZcAckTouseskill>().Count());
    }

    // unit.cpp:1880-1915: a player gets an act delay at attack and cast begin, none at cast end; a monster the reverse
    [Fact]
    public void PlayerGetsNoAttackDelayAtCastEnd()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var before = (p.CanActTick, p.AttackableTime);
        Combat.SetAttackDelay(env.Map, p, env.Map.Now, Combat.DelayEvent.CastEnd);
        Assert.Equal(before, (p.CanActTick, p.AttackableTime));
        Combat.SetAttackDelay(env.Map, p, env.Map.Now, Combat.DelayEvent.CastBegin);
        Assert.True(p.CanActTick > before.CanActTick);

        var mob = env.AddMob("PORING", 12, 10);
        var mb = mob.AttackableTime;
        Combat.SetAttackDelay(env.Map, mob, env.Map.Now, Combat.DelayEvent.CastBegin);
        Assert.Equal(mb, mob.AttackableTime);
        Combat.SetAttackDelay(env.Map, mob, env.Map.Now, Combat.DelayEvent.CastEnd);
        Assert.True(mob.AttackableTime > mb);
    }

    // pc.cpp:10867-10869: pc_jobchange maps the job through pc_mapid2jobid with the character's sex
    [Theory]
    [InlineData("F", 20, 20)]
    [InlineData("F", 19, 20)]
    [InlineData("M", 20, 19)]
    [InlineData("F", 4212, 4212)]
    [InlineData("F", 4211, 4212)]
    [InlineData("M", 4212, 4211)]
    [InlineData("F", 4223, 4224)] // Baby Kagerou -> Baby Oboro
    [InlineData("M", 4224, 4223)]
    public void JobChangeFollowsTheSex(string sex, int job, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, baseLv: 99);
        p.Character.Sex = sex;
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, job, -1)));
        Assert.Equal(expected, (int)p.Character.Class);
    }

    // skill.cpp:4807-4823: PartyOnly skills on someone else need BCT_PARTY; Phantom Thrust and Clearance fail with TOTARGET
    [Fact]
    public void PartyOnlySkillsWorkOnPartyMembers()
    {
        var env = new SkillEnv();
        var ab = Learned(env, 4057, 175, out var client, "AB_", "AL_", "PR_");
        var mate = env.AddPlayer(11, 10, out _, baseLv: 99);
        var stranger = env.AddPlayer(10, 11, out _, baseLv: 99);
        ab.Character.PartyId = mate.Character.PartyId = 601;
        env.Run(() => UnitSkill.RequestId(env.Map, ab, ArchBishopSkills.AB_CLEARANCE, 1, mate.Id));
        env.Advance(10000);
        Assert.DoesNotContain(client.Of<ZcAckTouseskill>(), f => f.SkillId == ArchBishopSkills.AB_CLEARANCE);
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == ArchBishopSkills.AB_CLEARANCE && u.TargetAid == (uint)mate.Id);

        env.Advance(10000); // Cooldown 10000
        client.Clear();
        env.Run(() => UnitSkill.RequestId(env.Map, ab, ArchBishopSkills.AB_CLEARANCE, 1, stranger.Id));
        env.Advance(10000);
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == ArchBishopSkills.AB_CLEARANCE && f.Cause == 11);
    }

    // pc.cpp:12201-12226, 12459-12478: arrows stay with a musical instrument and come off with the weapon (ammo_unequip)
    [Fact]
    public void ArrowsFollowTheWeapon()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 19, baseLv: 99);
        var bow = Give(env, p, 1701);
        var violin = Give(env, p, 1901);
        var arrow = Give(env, p, 1750, 10);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, bow.Index, (uint)EquipPos.Arms)));
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, arrow.Index, (uint)EquipPos.Ammo)));
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, violin.Index, (uint)EquipPos.Arms)));
        Assert.NotEqual(0u, arrow.Equip); // an instrument can shoot arrows
        Assert.True(env.Run(() => InventoryOps.Unequip(p, env.Data, violin)));
        Assert.Equal(0u, arrow.Equip);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, violin.Index, (uint)EquipPos.Arms)));
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, arrow.Index, (uint)EquipPos.Ammo)));
        Assert.NotEqual(0u, arrow.Equip);
    }

    // skill.cpp:4442-4445: a skill with a skill unit cast on oneself is placed at the caster's cell
    [Fact]
    public void SelfCastUnitSkillIsGroundPlaced()
    {
        var env = new SkillEnv();
        var p = Learned(env, 4066, 175, out var client, "LG_", "CR_", "SM_", "KN_");
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, RoyalGuardSkills.LG_BANDING, 1, p.Id)));
        env.Advance(3000);
        Assert.True(p.Sc.Has(RoyalGuardSc.Banding));
    }

    // pc.cpp:10985-10990 with pc_isequip's job and class checks (pc.cpp:1771-1842, 1962-1966): a job change takes off
    // what the new job cannot wear (a Thief cannot hold a Trident)
    [Fact]
    public void JobChangeTakesOffWhatTheNewJobCannotUse()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 7, baseLv: 99); // Knight
        var trident = Give(env, p, 1460);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, trident.Index, (uint)EquipPos.Arms)));
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 6, -1))); // Thief
        Assert.Equal(0u, trident.Equip);
        Assert.False(env.Run(() => InventoryOps.Equip(p, env.Data, trident.Index, (uint)EquipPos.Arms)));
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 14, -1))); // Crusader
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, trident.Index, (uint)EquipPos.Arms)));
    }

    // db/re/status.yml:1724-1732 and status.cpp:13165: Sightblaster has Options: Sight but no SendOption flag, so no ZC_STATE_CHANGE
    [Fact]
    public void SightblasterSendsNoOptionPacket()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 9, baseLv: 99);
        client.Clear();
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.SightBlaster, 100, 1, 10000));
        Assert.True(p.Sc.Has(Sc.SightBlaster));
        Assert.Empty(client.Of<ZcStateChange>());
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Sight, 100, 1, 10000)); // Sight has SendOption
        Assert.Single(client.Of<ZcStateChange>());
    }
}
