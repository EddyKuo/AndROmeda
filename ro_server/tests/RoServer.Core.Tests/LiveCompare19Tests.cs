using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

/// <summary>Fixes from the 2026-12-16 live comparison against rathena (acceptance batch 19).</summary>
public sealed class LiveCompare19Tests
{
    private static (SkillEnv Env, Player Wizard, Mob Pupa) StormGustOnAPupa()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 9, baseLv: 99, intStat: 40, dex: 99);
        env.Learn(p, SkillIds.WZ_STORMGUST, 10);
        var pupa = env.AddMob("PUPA", 15, 10); // never moves
        return (env, p, pupa);
    }

    private static void PlaceStormGust(SkillEnv env, Player p) =>
        env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.WZ_STORMGUST, 10, 15, 10, env.Clock.NowMs));

    // skill_attack (skill.cpp:2722-2725) runs status_check_skilluse(src, bl, skill_id, 2) for a hit from a ground unit;
    // status.cpp:2221-2223: Storm Gust passes over a frozen target. Live (batch 19): rathena's Storm Gust stopped
    // hitting the player it had frozen, ro_server kept hitting.
    [Fact]
    public void StormGustDoesNotHitAFrozenTarget()
    {
        var (env, p, pupa) = StormGustOnAPupa();
        Assert.True(env.Run(() => StatusChange.Start(env.Map, null, pupa, Sc.Freeze, 10000, 10, 0, 0, 0, 60_000, ScStart.NoAvoid | ScStart.NoTickDef)));
        var hp = pupa.Hp;
        PlaceStormGust(env, p);
        env.Advance(2000);
        Assert.Equal(hp, pupa.Hp);
        Assert.True(pupa.Sc.Has(Sc.Freeze));
    }

    [Fact]
    public void StormGustHitsATargetThatIsNotFrozen()
    {
        var (env, p, pupa) = StormGustOnAPupa();
        var hp = pupa.Hp;
        PlaceStormGust(env, p);
        env.Advance(2000);
        Assert.True(pupa.IsDead || pupa.Hp < hp);
    }

    // status.cpp:2106-2108 with skill_caster_check (conf/battle/skill.conf: yes): a stunned caster's units do no damage
    // ("casted stuff can't damage"), and a hiding player's units neither (status.cpp:2207-2209).
    [Fact]
    public void AStunnedOrHidingCastersUnitDoesNoDamage()
    {
        var (env, p, pupa) = StormGustOnAPupa();
        var sg = env.Data.Skills.Get(SkillIds.WZ_STORMGUST);
        Assert.True(SkillAttack.AreaUseAllowed(p, pupa, sg));
        Assert.True(env.Run(() => StatusChange.Start(env.Map, null, p, Sc.Stun, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid | ScStart.NoTickDef)));
        Assert.False(SkillAttack.AreaUseAllowed(p, pupa, sg));
        Assert.True(SkillAttack.AreaUseAllowed(p, pupa, sg, casterCheck: false)); // skill_caster_check: no
        var hp = pupa.Hp;
        PlaceStormGust(env, p);
        env.Advance(1500);
        Assert.Equal(hp, pupa.Hp);
    }

    // catnipmeteor.cpp:30-32: SU_CN_METEOR has no ItemCost, so pc_search_inventory(sd, 0) finds an empty slot and the
    // meteors are SU_CN_METEOR2 (with its Curse chance). Live (batch 19): rathena's hits said skill 5042, ro_server's 5028.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CatnipMeteorFallsAsMeteorTwoUnlessTheBagIsFull(bool full)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4218, baseLv: 99, intStat: 99, dex: 99);
        env.Learn(p, SummonerSkills.SU_CN_METEOR, 5);
        if (full)
            for (var i = 0; i < Items.InventoryOps.MaxInventory; i++)
                p.Inventory.Add(new Items.InventoryItem { Index = i, NameId = 512, Amount = 1 });
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, SummonerSkills.SU_CN_METEOR, 5, env.Clock.NowMs, 0));
        var ids = SkillUnits.Groups(env.Map).Select(g => g.SkillId).Distinct().ToList();
        Assert.Equal([full ? SummonerSkills.SU_CN_METEOR : SummonerSkills.SU_CN_METEOR2], ids);
    }

    // pc.cpp:10956-10965: changing to a trait job (here Elemental Master 4261) gives trait_points_job_change (7) trait
    // points, and status.cpp:3527, 3578 give a primary 4th job the +25% max HP / SP of a transcendent class. Live
    // (batch 19): after @jobchange 4261 at level 200 rathena showed 10 trait points and 27860 / 3650, ro_server 3 and
    // 22288 / 2920.
    [Fact]
    public void AFourthJobGetsItsTraitPointsAndTheTranscendentHpSp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4067, baseLv: 200); // Sorcerer
        var traits = p.Character.TraitPoint;
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 4261, -1)));
        Assert.Equal(traits + 7, p.Character.TraitPoint);
        var em = env.Data.Jobs.Get(4261)!;
        var vit = p.Status.Vit;
        var @int = p.Status.Int;
        Assert.Equal((int)(em.BaseHp[199] * (1.0 + vit * 0.01) * 1.25), p.Status.MaxHp);
        Assert.Equal((int)(em.BaseSp[199] * (1.0 + @int * 0.01) * 1.25), p.Status.MaxSp);
        // status.cpp:2571: the job level 1 bonus SPL 1 (job_stats.yml) adds 5 MATK (rathena's MATK2 was 5 higher)
        var st = p.Status;
        Assert.Equal(1, st.Spl);
        Assert.Equal(st.Int + st.Int / 2 + st.Dex / 5 + st.Luk / 3 + 200 / 4 + 5, st.BaseMatkMin);
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 4067, -1)));
        Assert.Equal(0, p.Character.TraitPoint);
    }

    // clif_initialstatus sends SP_UPOW..SP_UCRT too (clif.cpp:4191-4196). Live (2026-12-26): ro_server said 0 at login, so
    // the client showed no "+" for the traits of a fourth job, and ro-agent never spent a point.
    [Theory]
    [InlineData(4261, 0, 1)]
    [InlineData(4261, 110, 0)] // the maximum
    [InlineData(4067, 0, 0)] // no trait job
    public void TheLoginTellsWhatTheNextTraitPointCosts(short job, int pow, int cost)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: job, baseLv: 200);
        p.Character.Pow = (short)pow;
        client.Sent.Clear();
        env.Run(() => EnterSequence.SendStatus(p, p.Status, env.Data));
        Assert.Contains(client.Sent, x => x is RoServer.Protocol.ZcStatusChange { StatusId: ScriptStats.UPow } s && s.Value == cost);
    }

    // skill.cpp:3067-3080: a Claymore / Blast Mine / Flasher / Freezing Trap hit from the trap is shown from the caster as
    // a splash at the shown level; Land Mine from the trap at level -1. Live (batch 19): rathena's Claymore hit came from
    // the Hunter, ro_server's from the trap; Land Mine showed level -1 against 5.
    [Fact]
    public void TrapHitsAreShownFromTheCasterExceptLandMine()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 11, baseLv: 99, dex: 99);
        var pupa = env.AddMob("PUPA", 12, 10);
        const int trapId = 1_342_177_999;
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Misc, p, p, pupa, SkillIds.HT_CLAYMORETRAP, 5, env.Clock.NowMs, 0, trapId));
        var cm = Assert.Single(client.Of<RoServer.Protocol.ZcNotifySkill>(), n => n.SkillId == SkillIds.HT_CLAYMORETRAP);
        Assert.Equal((uint)p.Id, cm.Aid);
        Assert.Equal(5, cm.Level);
        Assert.Equal((sbyte)RoServer.Core.Battle.DamageType.Splash, cm.Action);
        var pupa2 = env.AddMob("PUPA", 12, 11); // the first one died
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Misc, p, p, pupa2, SkillIds.HT_LANDMINE, 5, env.Clock.NowMs, 0, trapId));
        var lm = Assert.Single(client.Of<RoServer.Protocol.ZcNotifySkill>(), n => n.SkillId == SkillIds.HT_LANDMINE);
        Assert.Equal((uint)trapId, lm.Aid);
        Assert.Equal(-1, lm.Level);
    }

    // skill_unit_onplace UNT_WARP_WAITING (skill.cpp:6500-6504): with mob_warp&2 a monster stepping on an open Warp
    // Portal is warped (unit_warp, CLR_TELEPORT) and the portal is not used up; without it (the default) nothing happens.
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void AWarpPortalTakesMonstersOnlyWithMobWarpTwo(int mobWarp)
    {
        var grid = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray());
        var src = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = grid });
        var battle = BattleConfig.Load(TestData.Paths); // its own copy: the shared one stays at mob_warp 0
        Assert.True(battle.Set("mob_warp", mobWarp.ToString()));
        var data = new GameData
        {
            Items = src.Items, Maps = src.Maps, Jobs = src.Jobs, Refine = src.Refine, Battle = battle, Status = src.Status,
            AttrFix = src.AttrFix, SizeFix = src.SizeFix, StatPoints = src.StatPoints, LevelPenalty = src.LevelPenalty, Mobs = src.Mobs,
            Skills = src.Skills, SkillTree = src.SkillTree, StatusChanges = src.StatusChanges,
        };
        var clock = new ManualClock(10_000);
        var map = new MapInstance(grid, clock) { Data = data, Random = new SeededRandom(3) };
        var row = new CharacterRow
        {
            CharId = 779_001 + mobWarp, AccountId = 2_779_001 + mobWarp, Name = "W" + mobWarp, Class = 4, BaseLevel = 99, JobLevel = 50,
            LastMap = "test", LastX = 10, LastY = 10, SaveMap = "test", SaveX = 30, SaveY = 30,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Skills[SkillIds.AL_WARP] = 4;
        p.Status = data.Status.Calc(p);
        p.Status.Bonus.NoGemstone = true;
        row.Sp = row.MaxSp = 1000;
        row.Hp = row.MaxHp = 1000;
        void Pump(int ms) { for (var i = 0; i < ms / 100; i++) { clock.Advance(100); map.Actor.Pump(); } }
        map.Actor.Post(() =>
        {
            map.Add(p);
            p.SkillState.MenuSkillId = SkillIds.AL_WARP;
            p.SkillState.MenuSkillVal = (15 << 16) | 10;
            WarpMenu.CastEndMap(map, p, SkillIds.AL_WARP, "test"); // the save point, test 30,30
        });
        map.Actor.Pump();
        var g = Assert.Single(SkillUnits.Groups(map), x => x.SkillId == SkillIds.AL_WARP);
        Pump(3000); // the portal opens (UNT_WARP_ACTIVE -> UNT_WARP_WAITING)
        var pupa = data.Mobs.Get("PUPA")!;
        var mob = new Mob(130_100_000 + mobWarp, pupa, null, pupa.Name, -1, 15, 10);
        map.Actor.Post(() => Spawner.Spawn(map, mob));
        Pump(500);
        if (mobWarp == 0) Assert.Equal((15, 10), (mob.X, mob.Y));
        else Assert.Equal((30, 30), (mob.X, mob.Y));
        Assert.Contains(SkillUnits.Groups(map), x => x == g);
    }

    // battle_data (battle.cpp:8274-8278): traps_setting is not in conf/battle/skill.conf (commented out), yet rathena's
    // @setbattleflag knows it, with the RENEWAL default 2.
    [Fact]
    public void BattleFlagsTheConfLeavesOutStillExist()
    {
        var battle = BattleConfig.Load(TestData.Paths);
        Assert.Equal(2, battle.Get("traps_setting", -1));
        Assert.Equal(12, battle.Get("alchemist_summon_setting", -1));
        Assert.Equal(5, battle.Get("pet_hungry_friendly_decrease", -1));
        Assert.True(battle.Set("traps_setting", "0"));
        Assert.Equal(0, battle["traps_setting"]);
        Assert.False(battle.Set("no_such_flag", "1"));
    }
}
