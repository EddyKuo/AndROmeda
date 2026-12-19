// Player-look monsters (mob_avail.yml), player clones (mob_clone_spawn), invincible.nodamage and looted floor items.
// Expected values come from rathena (commit 1c33058): mob.cpp 5881-6204 (MobAvailDatabase), 4585-4806 (clones),
// 2126-2131 (clif_takeitem), 3627-3630 (player-look death); clif.cpp 350-363 (clif_bl_type); status.cpp 1556-1557.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class MobLookCloneTests
{
    private const string AvailYaml = """
        Header:
          Type: MOB_AVAIL_DB
          Version: 1
        Body:
          - Mob: B_EREMES
            Sprite: JOB_ASSASSIN_CROSS
            Sex: Male
            HairStyle: 5
            HairColor: 3
            ClothColor: 99
            Weapon: Katar
            Shield: Guard
            HeadTop: Sunglasses
            Options:
              Falcon: true
              Cart1: true
              Hide: true
          - Mob: PORING
            Sprite: JOB_NOVICE
          - Mob: DROPS
            Sprite: DROPS
            PetEquip: Backpack
          - Mob: LUNATIC
            Sprite: 4_F_KAFRA1
            HairStyle: 3
          - Mob: NOT_A_MOB
            Sprite: JOB_KNIGHT
        """;

    private static readonly Lazy<(MobDb Mobs, List<string> Log, int Count)> Avail = new(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "ro_mob_avail_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "db"));
        File.WriteAllText(Path.Combine(dir, "db", "mob_avail.yml"), AvailYaml);
        var paths = new RathenaPaths(TestData.Paths.Root, dir);
        var mobs = MobDb.Load(TestData.Paths, TestData.Items, TestData.Battle);
        var pets = PetDb.Load(TestData.Paths, mobs, TestData.Items);
        var log = new List<string>();
        var n = MobAvailDb.Load(paths, mobs, TestData.Items, pets, TestData.Jobs, TestData.Battle, log.Add);
        Directory.Delete(dir, true);
        return (mobs, log, n);
    });

    private static GameData With(GameData d, MobDb? mobs = null, BattleConfig? battle = null) => new()
    {
        Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = battle ?? d.Battle, Status = d.Status,
        AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = mobs ?? d.Mobs,
        Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
        Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, CreateArrow = d.CreateArrow,
    };

    private static Mob SpawnAvail(SkillEnv env, string aegis, int x, int y, int id)
    {
        env.Map.Data = With(env.Data, Avail.Value.Mobs);
        var data = Avail.Value.Mobs.Get(aegis)!;
        var md = new Mob(id, data, null, data.Name, -1, x, y);
        Assert.Equal(0, env.Run(() => Spawner.Spawn(env.Map, md)));
        return md;
    }

    [Fact]
    public void MobAvailReadsJobSpriteLookAndOptions()
    {
        var (mobs, log, count) = Avail.Value;
        Assert.Equal(3, count); // B_EREMES, PORING, DROPS; LUNATIC fails on HairStyle, NOT_A_MOB is unknown
        var vd = mobs.Get("B_EREMES")!.View;
        Assert.True(vd.PcSprite);
        Assert.Equal(4013, vd.Look[MobView.LookBase]); // JOB_ASSASSIN_CROSS
        Assert.Equal(4013, vd.Look[MobView.LookBody2]);
        Assert.Equal(1, vd.Sex);
        Assert.Equal(5, vd.Look[MobView.LookHair]);
        Assert.Equal(3, vd.Look[MobView.LookHairColor]);
        Assert.Equal(0, vd.Look[MobView.LookClothesColor]); // 99 is out of 0~4: the minimum
        Assert.Equal(TestData.Items.Get("Katar")!.Id, vd.Look[MobView.LookWeapon]); // weapon and shield keep the item id
        Assert.Equal(2101, vd.Look[MobView.LookShield]);
        Assert.Equal(12, vd.Look[MobView.LookHeadTop]); // headgears keep the item's View
        Assert.Equal(0x10, mobs.Get("B_EREMES")!.Option); // OPTION_FALCON; carts skipped (NEW_CARTS), hiding removed
        Assert.Contains(log, l => l.Contains("OPTION_CART", StringComparison.Ordinal));
        Assert.Contains(log, l => l.Contains("out of range", StringComparison.Ordinal));
    }

    [Fact]
    public void MobAvailMobSpriteNpcSpriteAndPetEquip()
    {
        var (mobs, log, _) = Avail.Value;
        var drops = mobs.Get("DROPS")!.View;
        Assert.False(drops.PcSprite);
        Assert.Equal(1113, drops.Look[MobView.LookBase]);
        Assert.Equal(10013, drops.Look[MobView.LookHeadBottom]); // PetEquip: the item id
        // An NPC sprite is taken before the HairStyle error stops the entry (rathena writes as it goes)
        var lunatic = mobs.Get("LUNATIC")!.View;
        Assert.False(lunatic.PcSprite);
        Assert.InRange(lunatic.Look[MobView.LookBase], 45, 399); // JT_4_F_KAFRA1, in NPC_RANGE1
        Assert.Equal(0, lunatic.Look[MobView.LookHair]);
        Assert.Contains(log, l => l.Contains("only applicable to Job sprites", StringComparison.Ordinal));
        Assert.Contains(log, l => l.Contains("Unknown mob NOT_A_MOB", StringComparison.Ordinal));
        // The shared table is untouched
        Assert.Equal(1647, TestData.Mobs.Get("B_EREMES")!.View.Look[MobView.LookBase]);
    }

    /// <summary>clif_set_unit_idle / clif_spawn_unit for a job sprite: PC_TYPE, the job, the look parts and the option.</summary>
    [Fact]
    public void PlayerLookMobSpawnsAsAPlayer()
    {
        var env = new SkillEnv();
        env.AddPlayer(20, 20, out var client);
        var md = SpawnAvail(env, "B_EREMES", 22, 20, 131_000_001);
        var pkt = Assert.Single(client.Of<ZcNotifyNewentry>(), p => p.Aid == (uint)md.Id);
        Assert.Equal(0, pkt.Objecttype);
        Assert.Equal(0u, pkt.Gid);
        Assert.Equal(4013, pkt.Job);
        Assert.Equal(1, pkt.Sex);
        Assert.Equal(5, pkt.Head);
        Assert.Equal(3, pkt.Headpalette);
        Assert.Equal((uint)TestData.Items.Get("Katar")!.Id, pkt.Weapon);
        Assert.Equal(2101u, pkt.Shield);
        Assert.Equal((ushort)12, pkt.Accessory2);
        Assert.Equal(4013, pkt.Body);
        Assert.Equal(0x10, pkt.EffectState); // md->sc.option = db->option (mob.cpp:1209-1211)
        Assert.Equal(2, pkt.IsBoss); // BOSSTYPE_MVP
    }

    [Fact]
    public void NormalMobKeepsNpcMobType()
    {
        var env = new SkillEnv();
        env.AddPlayer(20, 20, out var client);
        var md = env.AddMob("PORING", 22, 20);
        var pkt = Assert.Single(client.Of<ZcNotifyNewentry>(), p => p.Aid == (uint)md.Id);
        Assert.Equal(5, pkt.Objecttype);
        Assert.Equal(1002, pkt.Job);
        Assert.Equal(0, pkt.Body); // look[LOOK_BODY2] is set only by mob_avail (mob.cpp:4997, 5928)
        Assert.Equal(0, pkt.Sex);
    }

    /// <summary>mob.cpp:3627-3630: a player-look monster is shown dead at once and removed 3 seconds later.</summary>
    [Fact]
    public void PlayerLookMobDeathClearsTwice()
    {
        var env = new SkillEnv();
        env.AddPlayer(20, 20, out var client);
        var md = SpawnAvail(env, "PORING", 22, 20, 131_000_002);
        client.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, null, md, md.Hp, 0, 3));
        Assert.Contains(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)md.Id && v.Type == (byte)VanishType.Dead);
        Assert.DoesNotContain(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)md.Id && v.Type == (byte)VanishType.OutOfSight);
        env.Advance(3000);
        Assert.Contains(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)md.Id && v.Type == (byte)VanishType.OutOfSight);
    }

    /// <summary>
    /// mob.cpp:2126-2131: a player-look looter shows the pick-up (ZC_NOTIFY_ACT type 1); on death the looted item is
    /// marked Looted, the drops are not.
    /// </summary>
    [Fact]
    public void PlayerLookLooterPicksUpAndLootIsMarked()
    {
        var env = new SkillEnv();
        env.AddPlayer(18, 20, out var client);
        var md = SpawnAvail(env, "PORING", 20, 20, 131_000_003);
        var item = new InventoryItem { NameId = 607, Amount = 1, Identify = true }; // Yggdrasil Berry
        var fi = env.Run(() => FloorItems.Add(env.Map, env.Map.Data!, item, 1, 22, 20, 0, 0, 0, 4, null, false, Dir.Center, BlType.Item));
        Assert.NotNull(fi);
        for (var i = 0; i < 40 && md.LootItems.Count == 0; i++)
        {
            env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now));
            env.Advance(200);
        }
        Assert.Single(md.LootItems);
        Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == md.Id && a.TargetId == fi!.Id && a.Type == (byte)DamageType.PickupItem);

        env.Run(() => Combat.StatusDamage(env.Map, null, md, md.Hp, 0, 3));
        env.Advance(1000);
        var floor = env.Run(() => env.Map.Units.OfType<FloorItem>().ToList());
        Assert.True(Assert.Single(floor, f => f.Item.NameId == 607).Looted);
        Assert.All(floor.Where(f => f.Item.NameId != 607), f => Assert.False(f.Looted));
    }

    [Fact]
    public void NormalLooterSendsNoPickUp()
    {
        var env = new SkillEnv();
        env.AddPlayer(18, 20, out var client);
        var md = env.AddMob("PORING", 20, 20);
        var item = new InventoryItem { NameId = 607, Amount = 1, Identify = true };
        env.Run(() => FloorItems.Add(env.Map, env.Map.Data!, item, 1, 22, 20, 0, 0, 0, 4, null, false, Dir.Center, BlType.Item));
        for (var i = 0; i < 40 && md.LootItems.Count == 0; i++)
        {
            env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now));
            env.Advance(200);
        }
        Assert.Single(md.LootItems);
        Assert.DoesNotContain(client.Of<ZcNotifyAct>(), a => a.SrcId == md.Id);
    }

    // ---- clones

    /// <summary>mob_clone_spawn: name, level, look and mode from the player; ATK as dex..dex+atk; one clone id.</summary>
    [Fact]
    public void CloneCopiesThePlayer()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4, baseLv: 50, intStat: 50, dex: 30);
        var db = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0, 0))!;
        try
        {
            Assert.True(db.IsClone);
            Assert.InRange(db.Id, MobDb.CloneStart, MobDb.CloneEnd - 1);
            Assert.Same(db, env.Data.Mobs.Get(db.Id));
            Assert.Equal(p.Character.Name, db.Name);
            Assert.Equal(p.Character.Name, db.AegisName);
            Assert.Equal(50, db.Level);
            Assert.Equal(1, db.BaseExp);
            Assert.Equal(1, db.JobExp);
            Assert.Equal(MapInstance.AreaSize, db.ViewRange);
            Assert.Equal((MobMode)0xB7FF, db.Mode); // MD_MASK without MD_ANGRY and MD_TARGETWEAK
            Assert.Equal(p.Status.Dex, db.Status.Rhw.Atk);
            Assert.Equal(p.Status.Dex + p.Status.Rhw.Atk + p.Status.Rhw.Atk2, db.Status.Rhw.Atk2);
            Assert.Equal(p.Status.MaxHp, db.Status.MaxHp);
            Assert.True(db.View.PcSprite);
            Assert.Equal(4, db.View.Look[MobView.LookBase]);
        }
        finally { env.Data.Mobs.RemoveClone(db.Id); }
        Assert.Null(env.Data.Mobs.Get(db.Id));
    }

    [Fact]
    public void FriendlyCloneDropsLooterAndUserModeWins()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4, baseLv: 50);
        var friendly = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0, 1))!;
        var user = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0x81, 0))!;
        env.Data.Mobs.RemoveClone(friendly.Id);
        env.Data.Mobs.RemoveClone(user.Id);
        Assert.Equal((MobMode)(0xB7FF & ~0x2), friendly.Mode);
        Assert.Equal((MobMode)0x81, user.Mode);
        Assert.NotEqual(friendly.Id, user.Id);
    }

    /// <summary>mob_clone_spawn copies sd->base_status: Blessing's STR / INT / DEX do not reach the clone.</summary>
    [Fact]
    public void CloneTakesTheBaseStatusWithoutStatusChanges()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4, baseLv: 50, intStat: 20, dex: 20);
        var baseStr = p.Status.Str;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Blessing, 100, 10, 60000));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.True(p.Status.Str > baseStr); // the battle status has the blessing
        var db = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0, 0))!;
        env.Data.Mobs.RemoveClone(db.Id);
        Assert.Equal(baseStr, db.Status.Str);
        Assert.True(p.Sc.Has(Sc.Blessing)); // the player's status changes are back
    }

    /// <summary>
    /// status_calc_mob flags 8 and 32 read the master through map_id2bl, on any map: a master read elsewhere gives its
    /// speed (slaves_inherit_speed 3) and slaves_inherit_mode 4 gives the slave mode.
    /// </summary>
    [Fact]
    public void SlaveCloneInheritsAMasterOnAnotherMap()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4, baseLv: 50);
        var db = env.Run(() => MobClones.Build(env.Map, p, env.Data, 999_999, 0, 1))!;
        var md = env.Run(() => MobClones.Spawn(env.Map, db, 22, 20, p, "", 999_999, 1, 0, 131_000_030,
            new MobSummons.MasterStatus(300, true, true)))!;
        env.Data.Mobs.RemoveClone(db.Id);
        Assert.Equal(300, md.Speed);
        Assert.Equal(MobMode.CanMove | MobMode.NoRandomWalk | MobMode.CanAttack, md.Mode);
    }

    /// <summary>A dead player cannot become a friendly slave clone (mob.cpp:4593-4594).</summary>
    [Fact]
    public void DeadPlayerGivesNoSlaveClone()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4, baseLv: 50);
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp, 0));
        Assert.True(p.IsDead);
        Assert.Null(env.Run(() => MobClones.Build(env.Map, p, env.Data, 99, 0, 1)));
        var evil = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0, 0)); // an evil clone of a dead player is fine
        Assert.NotNull(evil);
        env.Data.Mobs.RemoveClone(evil!.Id);
    }

    /// <summary>
    /// The clone's skills (mob.cpp:4633-4765): AL_HEAL (INF_SUPPORT) is pushed twice as the self row with permillage 5000;
    /// TF_DOUBLE is a berserk-state passive at lv*500.
    /// </summary>
    [Fact]
    public void CloneSkillsFromTheTree()
    {
        var env = new SkillEnv();
        var aco = env.AddPlayer(20, 20, out _, job: 4, baseLv: 90, intStat: 90);
        env.Learn(aco, SkillIds.AL_HEAL, 1);
        var a = env.Run(() => MobClones.Build(env.Map, aco, env.Data, 0, 0, 0))!;
        env.Data.Mobs.RemoveClone(a.Id);
        var heals = a.Skills!.Where(s => s.SkillId == SkillIds.AL_HEAL).ToList();
        Assert.Equal(2, heals.Count);
        Assert.All(heals, s =>
        {
            Assert.Equal(MobSkillTarget.Self, s.Target);
            Assert.Equal(MobSkillCond.MyHpLtMaxRate, s.Cond1);
            Assert.Equal(90, s.Cond2);
            Assert.Equal(5000, s.Permillage);
            Assert.True(s.Delay >= 2000);
            Assert.Equal(-1, s.Emotion);
        });

        var thief = env.AddPlayer(22, 20, out _, job: 6, baseLv: 50);
        env.Learn(thief, 48, 5); // TF_DOUBLE
        var t = env.Run(() => MobClones.Build(env.Map, thief, env.Data, 0, 0, 0))!;
        env.Data.Mobs.RemoveClone(t.Id);
        var dbl = Assert.Single(t.Skills!, s => s.SkillId == 48);
        Assert.Equal(MobSkillDb.MssBerserk, dbl.State);
        Assert.Equal(MobSkillTarget.Target, dbl.Target);
        Assert.Equal(2500, dbl.Permillage);
        Assert.DoesNotContain(t.Skills!, s => s.SkillId == SkillIds.NV_BASIC); // passive: untreated
    }

    /// <summary>The clone spawns next to the player as a PC_TYPE unit; its database entry goes when it dies.</summary>
    [Fact]
    public void CloneSpawnsAndIsDeletedOnDeath()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out var client, job: 4, baseLv: 50);
        var db = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0, 0))!;
        var md = env.Run(() => MobClones.Spawn(env.Map, db, -1, -1, p, "", 0, 0, 0, 131_000_010))!;
        Assert.NotNull(md);
        Assert.InRange(Math.Abs(md.X - 20), 0, 1);
        Assert.InRange(Math.Abs(md.Y - 20), 0, 1);
        Assert.Equal(MobAiType.None, md.SpecialAi);
        var pkt = Assert.Single(client.Of<ZcNotifyNewentry>(), x => x.Aid == (uint)md.Id);
        Assert.Equal(0, pkt.Objecttype);
        Assert.Equal(4, pkt.Job);
        Assert.Equal(db.Id, md.Data.Id);
        Assert.False(env.Run(() => MobSkills.ClassChange(env.Map, md, 1002))); // clones keep their class

        env.Run(() => Combat.StatusDamage(env.Map, null, md, md.Hp, 0, 3));
        Assert.Null(env.Data.Mobs.Get(db.Id));
    }

    [Fact]
    public void SlaveCloneWithDurationIsRemovedAndKilledOnJobChange()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4, baseLv: 50);
        var db1 = env.Run(() => MobClones.Build(env.Map, p, env.Data, p.Id, 0, 1))!;
        var timed = env.Run(() => MobClones.Spawn(env.Map, db1, 22, 20, p, "", p.Id, 1, 1000, 131_000_011))!;
        Assert.Equal(MobAiType.Attack, timed.SpecialAi);
        Assert.Equal(p.Id, timed.MasterId);
        env.Advance(1000);
        Assert.False(env.Run(() => env.Map.Units.Any(u => u.Id == timed.Id)));
        Assert.Null(env.Data.Mobs.Get(db1.Id));

        var db2 = env.Run(() => MobClones.Build(env.Map, p, env.Data, p.Id, 0, 1))!;
        var slave = env.Run(() => MobClones.Spawn(env.Map, db2, 22, 20, p, "", p.Id, 1, 0, 131_000_012))!;
        env.Run(() => MobClones.KillOnJobChange(env.Map, p));
        Assert.True(slave.IsDead || slave.Hp <= 0);
        Assert.Null(env.Data.Mobs.Get(db2.Id));
    }

    /// <summary>battle.cpp:8101-8114: a friendly clone without a master (@clone) fights normal monsters, not players.</summary>
    [Fact]
    public void FriendlyCloneFightsMonstersNotPlayers()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4, baseLv: 50);
        var poring = env.AddMob("PORING", 25, 20);
        var db1 = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0, 1))!;
        var friendly = env.Run(() => MobClones.Spawn(env.Map, db1, 22, 20, p, "", 0, 1, 0, 131_000_020))!;
        var db2 = env.Run(() => MobClones.Build(env.Map, p, env.Data, 0, 0, 0))!;
        var evil = env.Run(() => MobClones.Spawn(env.Map, db2, 22, 22, p, "", 0, 0, 0, 131_000_021))!;
        Assert.False(Combat.IsEnemy(friendly, p));
        Assert.True(Combat.IsEnemy(friendly, poring));
        Assert.True(Combat.IsEnemy(poring, friendly));
        Assert.True(Combat.IsEnemy(p, friendly)); // a player's natural enemy is any non-player
        Assert.True(Combat.IsEnemy(evil, p));
        Assert.True(Combat.IsEnemy(friendly, evil)); // an evil clone has no special AI: a normal monster
        Assert.True(Combat.IsEnemy(evil, friendly));
        env.Data.Mobs.RemoveClone(db1.Id);
        env.Data.Mobs.RemoveClone(db2.Id);
    }

    // ---- invincible.nodamage

    /// <summary>status.cpp:1556-1557: with invincible.nodamage a hit on SC_INVINCIBLE takes 1 HP; off, the full damage.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 100)]
    public void InvincibleNoDamage(bool on, int lost)
    {
        var env = new SkillEnv();
        var bc = BattleConfig.Load(TestData.Paths);
        Assert.True(bc.Set("invincible.nodamage", on ? "yes" : "no"));
        env.Map.Data = With(env.Data, battle: bc);
        var mob = env.AddMob("B_EREMES", 20, 20);
        var p = env.AddPlayer(21, 20, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, mob, mob, NpcStatusSkills.NPC_INVINCIBLE, 1, env.Map.Now, 0));
        Assert.True(mob.Sc.Has(NpcSc.Invincible));
        var hp = mob.Hp;
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, 100, 0));
        Assert.Equal(hp - lost, mob.Hp);
        env.Run(() => Combat.StatusDamage(env.Map, null, mob, 100, 0)); // no source: the full damage
        Assert.Equal(hp - lost - 100, mob.Hp);
    }
}
