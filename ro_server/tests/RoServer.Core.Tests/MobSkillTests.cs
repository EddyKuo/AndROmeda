// M2-3 monster skills: mob_skill_db / mob_chat_db loading, mobskill_use from the database, slaves summoned on spawn
// and killed with their master, the HP-rate heal condition, NPC_METAMORPHOSIS / mob_class_change and looting.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Protocol;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class MobSkillTests
{
    private static readonly Lazy<MobSummonDb> Summon = new(() => MobSummonDb.Load(TestData.Paths, TestData.Mobs));
    private static readonly Lazy<MobSkillDb> Db = new(() => MobSkillDb.Load(TestData.Paths, TestData.Mobs, SkillData_.Skills, TestData.Battle));

    private static SkillEnv Env(int seed = 1)
    {
        var env = new SkillEnv(seed);
        var d = env.Data;
        env.Map.Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
            Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, CreateArrow = d.CreateArrow,
            MobSummon = Summon.Value, MobSkills = Db.Value,
        };
        return env;
    }

    private static Mob Spawn(SkillEnv env, string aegis, int x, int y, int id)
    {
        var data = env.Data.Mobs.Get(aegis)!;
        var md = new Mob(id, data, null, data.Name, -1, x, y);
        Assert.Equal(0, env.Run(() => Spawner.Spawn(env.Map, md)));
        return md;
    }

    [Fact]
    public void DatabaseReadsOsirisRowsAndChat()
    {
        var db = Db.Value;
        var rows = db.Of(1038); // Osiris
        Assert.NotEmpty(rows);
        var spawn = Assert.Single(rows, r => r.Cond1 == MobSkillCond.Spawn);
        Assert.Equal(196, spawn.SkillId); // NPC_SUMMONSLAVE
        Assert.Equal(7, spawn.SkillLv);
        Assert.Equal(1029, spawn.Val[0]); // Isis
        Assert.Contains(rows, r => r.SkillId == 687 && r.Cond1 == MobSkillCond.DamagedGt && r.Cond2 == 50000);
        Assert.True(db.MobCount > 1000);
    }

    [Fact]
    public void StatusIdsMatchStatusDb()
    {
        var sc = SkillData_.StatusChanges;
        Assert.Equal(MobSkills.ScModeChange, sc.IdOf("SC_MODECHANGE"));
        Assert.Equal(MobSkills.ScKeeping, sc.IdOf("SC_KEEPING"));
        Assert.Equal(MobSkills.ScBarrier, sc.IdOf("SC_BARRIER"));
    }

    [Fact]
    public void MvpSummonsSlavesOnSpawnAndTheyDieWithIt()
    {
        var env = Env();
        var osiris = Spawn(env, "OSIRIS", 20, 20, 130_000_001);
        env.Advance(100);
        var slaves = env.Run(() => env.Map.Units.OfType<Mob>().Where(m => m.MasterId == osiris.Id).ToList());
        Assert.Equal(7, slaves.Count); // NPC_SUMMONSLAVE level 7, onspawn
        Assert.All(slaves, s => Assert.Equal(1029, s.Data.Id));
        Assert.Equal(7, env.Run(() => MobSkills.CountSlave(env.Map, osiris)));

        env.Run(() => Combat.StatusDamage(env.Map, null, osiris, osiris.Hp, 0, 3));
        env.Advance(100);
        Assert.True(osiris.IsDead);
        Assert.All(slaves, s => Assert.True(s.IsDead));
    }

    [Fact]
    public void LowHpMistressHealsItself()
    {
        var env = Env();
        var md = Spawn(env, "MISTRESS", 20, 20, 130_000_011);
        env.Run(() =>
        {
            Combat.StatusDamage(env.Map, null, md, md.MaxHp - md.MaxHp / 5, 0); // 20 %: friendhpltmaxrate 60 / myhpltmaxrate 30
            md.SetState(MobSkillState.Berserk); // the attack state
        });
        var before = md.Hp;
        Assert.True(env.Run(() => MobSkills.Use(env.Map, md, env.Map.Now, -1)));
        env.Advance(1000);
        Assert.True(md.Hp > before);
        Assert.Equal(SkillIds.AL_HEAL, md.AfterSkillId);
        Assert.False(env.Run(() => MobSkills.Use(env.Map, md, env.Map.Now, -1) && md.Cast.SkillId == SkillIds.AL_HEAL)); // 5 s delay
    }

    [Fact]
    public void FullHpMistressDoesNotHeal()
    {
        var env = Env();
        var md = Spawn(env, "MISTRESS", 20, 20, 130_000_012);
        env.Run(() => md.SetState(MobSkillState.Berserk));
        env.Run(() => MobSkills.Use(env.Map, md, env.Map.Now, -1));
        env.Advance(1000);
        Assert.NotEqual(SkillIds.AL_HEAL, md.AfterSkillId);
    }

    [Fact]
    public void FabreMetamorphosisTurnsIntoPupa()
    {
        var env = Env();
        var md = Spawn(env, "FABRE", 20, 20, 130_000_021);
        var idx = MobSkills.Rows(env.Map, md).ToList().FindIndex(r => r.SkillId == MobSkills.NPC_METAMORPHOSIS);
        Assert.True(idx >= 0);
        env.Run(() =>
        {
            md.SkillIdx = idx;
            Assert.True(UnitSkill.UseId(env.Map, md, md.Id, MobSkills.NPC_METAMORPHOSIS, 1, 2000, false));
        });
        env.Advance(2500);
        Assert.Equal(1008, md.Data.Id); // Pupa
        Assert.Equal(md.MaxHp, md.Hp); // monster_class_change_full_recover
        Assert.Equal(-1, md.SkillIdx);
    }

    [Fact]
    public void ClassChangeRefusesTheSameClass()
    {
        var env = Env();
        var md = Spawn(env, "FABRE", 20, 20, 130_000_022);
        Assert.False(env.Run(() => MobSkills.ClassChange(env.Map, md, 1007)));
        Assert.True(env.Run(() => MobSkills.ClassChange(env.Map, md, 1002)));
        Assert.Equal(1002, md.Data.Id);
    }

    [Fact]
    public void PoringLootsAnItemAndDropsItOnDeath()
    {
        var env = Env();
        var md = Spawn(env, "PORING", 20, 20, 130_000_031);
        var item = new InventoryItem { NameId = 512, Amount = 1, Identify = true }; // Apple
        var fi = env.Run(() => FloorItems.Add(env.Map, env.Map.Data!, item, 1, 22, 20, 0, 0, 0, 4, null, false, Dir.Center, BlType.Item));
        Assert.NotNull(fi);
        for (var i = 0; i < 40 && md.LootItems.Count == 0; i++)
        {
            env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now)); // mob_ai_hard without a player around
            env.Advance(200);
        }
        var loot = Assert.Single(md.LootItems);
        Assert.Equal(512, loot.Item.NameId);
        Assert.False(env.Run(() => env.Map.Units.Any(u => u.Id == fi!.Id)));

        env.Run(() => Combat.StatusDamage(env.Map, null, md, md.Hp, 0, 3));
        env.Advance(1000);
        Assert.True(env.Run(() => env.Map.Units.OfType<FloorItem>().Any(f => f.Item.NameId == 512)));
    }

    /// <summary>mob_getfriendhprate_sub skips the caster without monster_ai 0x10 (mob.cpp:4087-4124): a Cookie at 53 % does not
    /// heal itself through friendhpltmaxrate 60 (seen live), but heals another Cookie at 53 %.</summary>
    [Fact]
    public void CookieFriendHealSkipsItself()
    {
        var env = Env();
        var md = Spawn(env, "COOKIE", 20, 20, 130_000_041);
        env.Run(() => Combat.StatusDamage(env.Map, null, md, md.MaxHp * 47 / 100, 0));
        Assert.False(env.Run(() => MobSkills.Use(env.Map, md, env.Map.Now, -1)));

        var friend = Spawn(env, "COOKIE", 22, 20, 130_000_042);
        env.Run(() => Combat.StatusDamage(env.Map, null, friend, friend.MaxHp * 47 / 100, 0));
        Assert.True(env.Run(() => MobSkills.Use(env.Map, md, env.Map.Now, -1)));
        Assert.Equal(SkillIds.AL_HEAL, md.Cast.SkillId);
        Assert.Equal(friend.Id, md.Cast.TargetId);
    }

    /// <summary>clif_skillcasting sends the element only for ELE_NONE &lt; property &lt; ELE_ALL (clif.cpp:5945-5949); NPC_COMBOATTACK
    /// (ELE_WEAPON, 12) went out as 12 live.</summary>
    [Fact]
    public void CastingSendsNeutralForWeaponElement()
    {
        var env = Env();
        var md = Spawn(env, "MARIONETTE", 20, 20, 130_000_051);
        var p = env.AddPlayer(21, 20, out var client);
        client.Clear();
        env.Run(() => UnitSkill.Casting(env.Map, md, p, p.X, p.Y, 171, 1, 12, 700)); // NPC_COMBOATTACK
        env.Run(() => UnitSkill.Casting(env.Map, md, p, p.X, p.Y, 187, 1, 4, 0)); // NPC_WINDATTACK
        var acks = client.Of<ZcUseskillAck>().ToList();
        Assert.Equal(2, acks.Count);
        Assert.Equal(0u, acks[0].Element);
        Assert.Equal(4u, acks[1].Element);
    }

    /// <summary>NPC_IMMUNE_PROPERTY level 4: SC_IMMUNE_PROPERTY_FIRE, a fire hit does nothing, a water hit still lands
    /// (propertyimmune.cpp, battle.cpp:1305-1378).</summary>
    [Fact]
    public void ImmunePropertyStopsOnlyItsElement()
    {
        var env = Env();
        var sc = env.Data.StatusChanges;
        string[] names = ["NOTHING", "WATER", "GROUND", "FIRE", "WIND", "POISON", "SAINT", "DARKNESS", "TELEKINESIS", "UNDEAD"];
        for (var i = 0; i < names.Length; i++) Assert.Equal(sc.IdOf("SC_IMMUNE_PROPERTY_NOTHING") + i, sc.IdOf("SC_IMMUNE_PROPERTY_" + names[i]));

        var md = Spawn(env, "PORING", 20, 20, 130_000_061);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, md, md, MobSkills.NPC_IMMUNE_PROPERTY, 4, env.Map.Now, 0));
        Assert.True(md.Sc.Has(sc.IdOf("SC_IMMUNE_PROPERTY_FIRE")));
        long fire = 100, water = 100;
        Assert.False(StatusDamage.Block(md, 0x12, ref fire, 0, null, 0, element: 3));
        Assert.Equal(0, fire);
        Assert.False(StatusDamage.Block(md, 0x12, ref water, 0, null, 0, element: 1));
        Assert.Equal(100, water);
    }

    /// <summary>SC_MAXPAIN: a short weapon hit on the holder is stored and NPC_MAXPAIN_ATK hits the attacker for lv/10 of it
    /// (battle.cpp:5350-5355, 5704-5716).</summary>
    [Fact]
    public void MaxPainAnswersAWeaponHit()
    {
        var env = Env();
        var md = Spawn(env, "PORING", 20, 20, 130_000_071);
        var p = env.AddPlayer(21, 20, out var client, baseLv: 99);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, md, md, 716, 10, env.Map.Now, 0)); // NPC_MAXPAIN level 10
        Assert.True(md.Sc.Has(NpcSc.MaxPain));
        client.Clear();
        var before = p.Character.Hp;
        env.Run(() => StatusDamage.Reflect(env.Map, BattleFlagType.Weapon, 50, 0x10 | 0x01, 0, p, md, 0, env.Map.Now)); // BF_WEAPON|BF_SHORT
        env.Advance(1000);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == MobSkills.NPC_MAXPAIN_ATK && n.Aid == (uint)md.Id && n.TargetId == (uint)p.Id);
        Assert.True(p.Character.Hp < before);
    }

    /// <summary>SC_INVINCIBLE's ASPD (val4 700) goes through the monster aspd_rate (status.cpp:8449-8451, 6418-6430).</summary>
    [Fact]
    public void InvincibleSpeedsUpAMonsterAttack()
    {
        var env = Env();
        var md = Spawn(env, "PORING", 20, 20, 130_000_081);
        var amotion = md.Status.Amotion;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, md, md, NpcStatusSkills.NPC_INVINCIBLE, 1, env.Map.Now, 0));
        Assert.Equal(Math.Max(100, amotion * 300 / 1000), md.Status.Amotion);
    }

    /// <summary>NPC_RUN sets md->state.can_escape: unit_set_walkdelay type 0 does not stop it (unit.cpp:2019-2024); the walk
    /// end clears it (unit.cpp:643-646).</summary>
    [Fact]
    public void EscapingMonsterIsNotStoppedByDamage()
    {
        var env = Env();
        var md = Spawn(env, "PORING", 20, 20, 130_000_091);
        var p = env.AddPlayer(22, 20, out _);
        env.Run(() =>
        {
            MobAi.Target(env.Map, md, p);
            UnitSkill.CastEndNoDamageId(env.Map, md, md, MobSkills.NPC_RUN, 1, env.Map.Now, 0);
        });
        Assert.True(md.CanEscape);
        Assert.False(env.Run(() => Combat.SetWalkDelay(env.Map, md, env.Map.Now, 500, 0)));
        env.Advance(10_000);
        Assert.False(md.CanEscape);
    }
}
