// skill_damage_db and the 'skill_damage' mapflag (Data/SkillDamageDb.cs, Battle/SkillDamageAdjust.cs). Expected values follow
// rathena (commit 1c33058): skill.cpp skill_parse_row_skilldamage 16175-16236, battle.cpp battle_skill_damage 2761-2852,
// npc.cpp npc_parse_mapflag 5550-5592 and map.cpp map_setmapflag_sub 4962-4980.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class SkillDamageAdjustTests
{
    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    private static SkillDamageDb Db(params string[] rows)
    {
        var db = new SkillDamageDb();
        foreach (var r in rows) db.ParseRow(r, SkillData_.Skills);
        return db;
    }

    private static GameData Data(SkillDamageDb db)
    {
        var d = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) });
        return new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, SkillDamage = db,
        };
    }

    private sealed record Env(GameWorld World, MapInstance Map, Player P, Mob Mob, Mob Boss, GameData Data);

    private static Env New(SkillDamageDb db)
    {
        var data = Data(db);
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        var row = new CharacterRow
        {
            CharId = 4_300_001, AccountId = 4_400_001, Name = "Adjust", LastMap = "test", LastX = 10, LastY = 10,
            SaveMap = "test", SaveX = 10, SaveY = 10, BaseLevel = 99, Int = 99, Dex = 99, Hp = 1000, MaxHp = 1000,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Status = data.Status.Calc(p);
        Assert.True(world.TryAddOnline(p));
        var mob = new Mob(130_000_001, data.Mobs.Get("PORING")!, null, "Poring", -1, 11, 10);
        var boss = new Mob(130_000_002, data.Mobs.Get("BAPHOMET")!, null, "Baphomet", -1, 12, 10);
        map.Actor.Post(() => { map.Add(p); Spawner.Spawn(map, mob); Spawner.Spawn(map, boss); });
        map.Actor.Pump();
        return new Env(world, map, p, mob, boss, data);
    }

    private static int Rate(Env e, Unit src, Unit target, int skillId)
    {
        var r = 0;
        e.Map.Actor.Post(() => r = SkillDamageAdjust.Rate(src, target, skillId, e.Data));
        e.Map.Actor.Pump();
        return r;
    }

    [Fact]
    public void RowsParseNamesConstantsAndClamp()
    {
        var db = Db(
            "MC_MAMMONITE,BL_PC,1,50 // In normal maps, players deal +50% damage to other players with Mammonite.",
            "AB_ADORAMUS,BL_PC,6,50,0,10,15",
            "13,3,2,-500,200000",
            "NOT_A_SKILL,BL_PC,1,50",
            "MG_COLDBOLT,BL_NOPE,1,50");
        var mammonite = db.Get(SkillIds.MC_MAMMONITE)!;
        Assert.Equal((1, 1), (mammonite.Map, mammonite.Caster));
        Assert.Equal(new[] { 50, 0, 0, 0 }, mammonite.Rate);
        Assert.Equal(new[] { 50, 0, 10, 15 }, db.Get(SkillData_.Skills.IdOf("AB_ADORAMUS"))!.Rate);
        var soulStrike = db.Get(13)!; // MG_SOULSTRIKE by number, caster BL_PC|BL_MOB
        Assert.Equal((2, 3, -100, 100000), (soulStrike.Map, soulStrike.Caster, soulStrike.Rate[0], soulStrike.Rate[1]));
        Assert.Equal(3, db.Count); // the unknown skill and the unknown constant are skipped
        // a later row (import) replaces the earlier one
        db.ParseRow("MC_MAMMONITE,BL_MOB,2,5", SkillData_.Skills);
        Assert.Equal((2, 2, 5), (db.Get(SkillIds.MC_MAMMONITE)!.Map, db.Get(SkillIds.MC_MAMMONITE)!.Caster, db.Get(SkillIds.MC_MAMMONITE)!.Rate[0]));
    }

    [Fact]
    public void TheShippedFileHasNoRows()
    {
        // db/skill_damage_db.txt only has comments and examples in rathena
        Assert.Equal(0, SkillDamageDb.Load(TestData.Paths, SkillData_.Skills).Count);
    }

    [Fact]
    public void RateDependsOnCasterMapAndTargetType()
    {
        var e = New(Db("MG_FIREBOLT,BL_PC,1,50,20,30,40", "MG_COLDBOLT,BL_MOB,1,99,99,99,99", "MG_LIGHTNINGBOLT,BL_PC,2,70,70,70,70"));
        Assert.Equal(20, Rate(e, e.P, e.Mob, SkillIds.MG_FIREBOLT));
        Assert.Equal(30, Rate(e, e.P, e.Boss, SkillIds.MG_FIREBOLT));
        Assert.Equal(0, Rate(e, e.Mob, e.P, SkillIds.MG_FIREBOLT)); // BL_MOB is not in the caster mask
        Assert.Equal(0, Rate(e, e.P, e.Mob, SkillIds.MG_COLDBOLT));
        Assert.Equal(99, Rate(e, e.Mob, e.P, SkillIds.MG_COLDBOLT));
        Assert.Equal(0, Rate(e, e.P, e.Mob, SkillIds.MG_LIGHTNINGBOLT)); // PvP-only row on a normal map
        Assert.Equal(0, Rate(e, e.P, e.Mob, 0)); // normal attacks are never adjusted

        e.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        Assert.Equal(0, Rate(e, e.P, e.Mob, SkillIds.MG_FIREBOLT)); // "normal" means not PvP / GvG / BG / skill_damage / restricted
        Assert.Equal(70, Rate(e, e.P, e.Mob, SkillIds.MG_LIGHTNINGBOLT));
    }

    [Fact]
    public void MapflagAddsTheAllRateAndTheSkillRate()
    {
        var e = New(Db("MG_FIREBOLT,BL_PC,16,5,5,5,5"));
        var f = e.World.MapFlags;
        Assert.Null(SkillDamageAdjust.ParseMapflag(f, e.Data.Skills, "test", "all,BL_PC,10,20,30,40", true));
        Assert.Null(SkillDamageAdjust.ParseMapflag(f, e.Data.Skills, "test", "MG_FIREBOLT,BL_PC,1,2,3,4", true));
        Assert.Null(SkillDamageAdjust.ParseMapflag(f, e.Data.Skills, "test", "MG_COLDBOLT,0,-100,-100", true)); // caster 0 = BL_ALL
        Assert.NotNull(SkillDamageAdjust.ParseMapflag(f, e.Data.Skills, "test", "NOT_A_SKILL,BL_PC,1", true));
        // without the flag itself the stored rates do nothing
        Assert.Equal(0, Rate(e, e.P, e.Mob, SkillIds.MG_FIREBOLT));
        f.Values[("test", MapFlags.SkillDamage)] = 1;
        Assert.Equal(5 + 20 + 2, Rate(e, e.P, e.Mob, SkillIds.MG_FIREBOLT)); // db row (map 16) + all + the skill's line
        Assert.Equal(20, Rate(e, e.P, e.Mob, SkillIds.MG_SOULSTRIKE));
        Assert.Equal(-100, Rate(e, e.Mob, e.P, SkillIds.MG_COLDBOLT)); // "all" is BL_PC only; the Cold Bolt line has every caster
        // "off" clears both tables
        Assert.Null(SkillDamageAdjust.ParseMapflag(f, e.Data.Skills, "test", "off", false));
        Assert.Empty(f.SkillDamageAll);
        Assert.Empty(f.SkillDamageBySkill);
    }

    [Fact]
    public void MagicAndMiscDamageUseTheRate()
    {
        var plain = New(Db());
        var doubled = New(Db("MG_FIREBOLT,BL_PC,1,0,100", "HT_LANDMINE,BL_PC,1,0,-50"));
        long Bolt(Env e) => MagicAttack.Calc(Combat.Side(e.P), Combat.Side(e.Mob), e.Data, new ZeroRandom(), SkillIds.MG_FIREBOLT, 1, 0).Damage1;
        long Mine(Env e) => MiscAttack.Calc(Combat.Side(e.P), Combat.Side(e.Mob), e.Data, new ZeroRandom(), SkillIds.HT_LANDMINE, 5, 0).Damage1;
        var b = Bolt(plain);
        Assert.True(b > 0);
        Assert.Equal(b * 2, Bolt(doubled));
        var m = Mine(plain);
        Assert.True(m > 1);
        Assert.Equal(m - m * 50 / 100, Mine(doubled));
    }

    [Fact]
    public void WeaponSkillDamageUsesTheRate()
    {
        var plain = New(Db());
        var more = New(Db("SM_BASH,BL_PC,1,0,50"));
        long Bash(Env e) => WeaponAttack.Calc(Combat.Side(e.P), Combat.Side(e.Mob), e.Data, new ZeroRandom(), SkillIds.SM_BASH, 10, 0).Total;
        var b = Bash(plain);
        Assert.True(b > 0);
        Assert.Equal(b + b * 50 / 100, Bash(more));
    }
}
