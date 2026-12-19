using RoServer.Core.Skills;
// Fixes from the 2026-12-16 live comparison with rAthena (docs/4-status/43-testing/438-ro-server-acceptance.md batch 18).
using RoServer.Core.Achievements;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveCompare18Tests
{
    private static (GameWorld World, MapInstance Map, GameData Data) NewWorld(PlayerGroupDb? groups = null)
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Achievements = M5Data.Achievements,
            Groups = groups ?? new(),
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        return (world, map, data);
    }

    private static Player NewPlayer(GameWorld world, GameData data, int aid, int x, int y, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow { CharId = aid - 100_000, AccountId = aid, Name = "L" + aid, LastMap = "test", LastX = (short)x, LastY = (short)y, BaseLevel = 1, JobLevel = 1 };
        var p = new Player(client, aid, 99, row);
        p.Status = data.Status.Calc(p);
        AchievementLog.Of(p).Loaded = true;
        Assert.True(world.TryAddOnline(p));
        return p;
    }

    // ACMD_FUNC(baselevelup) (atcommand.cpp:1693-1696) updates AG_GOAL_LEVEL and AG_GOAL_STATUS for every level it passes;
    // ACMD_FUNC(param) (atcommand.cpp:3012) updates AG_GOAL_STATUS. rAthena sent ZC_ACH_UPDATE for 200000 / 240002 /
    // 240003 after "@blvl 99" and for 200018 after "@int 99"; ro_server sent none.
    [Fact]
    public void GmLevelAndStatCommandsCountForAchievements()
    {
        var (world, map, data) = NewWorld();
        world.Achievements.Scripts = new FakeAchievementScripts((_, _, _) => false);
        var p = NewPlayer(world, data, 3_300_001, 10, 10, out var client);
        map.Actor.Post(() => map.Add(p));
        map.Actor.Pump();
        world.Achievements.Scripts = new FakeAchievementScripts((pl, script, _) =>
            script.Contains("BaseLevel >= 99", StringComparison.Ordinal) && pl.Character.BaseLevel >= 99);
        client.Clear();
        map.Actor.Post(() => PlayerCommands.ChangeBaseLevel(p, data, 98));
        map.Actor.Pump();
        Assert.Contains(client.Of<ZcAchUpdate>(), u => u.Ach.AchId == 200000 && u.Ach.Completed == 1);

        client.Clear();
        world.Achievements.Scripts = new FakeAchievementScripts((pl, script, _) =>
            script.Contains("readparam(bInt) >= 90", StringComparison.Ordinal) && pl.Character.Int >= 90);
        map.Actor.Post(() => PlayerCommands.AdjustStat(p, data, Sp.Int, 98, bypassMax: true));
        map.Actor.Pump();
        Assert.Contains(client.Of<ZcAchUpdate>(), u => u.Ach.AchId == 200018 && u.Ach.Completed == 1);
    }

    // Deliberately different (docs/4-status/42-coverage/426-rathena-diff.md section 7.2): achievement_update_objective walks
    // achievement_db, a std::unordered_map<uint32, ...> (database.hpp:86; achievement.cpp:1109-1110), in libstdc++'s
    // hash order. Live batch 46: "@blvl 175" on a Ranger completed 200033, 200032, 200000, 200001, 200002 on rAthena
    // (points 80 -> 130 -> 150 -> 200 -> 270 -> 340). ro_server walks by id: same achievements, same final 350 points,
    // only the order of the ZC_ACH_UPDATE packets in between differs. This test pins the by-id order.
    [Fact]
    public void BlvlCompletesTheLevelAchievementsInIdOrder()
    {
        var (world, map, data) = NewWorld();
        int[] goals = [200000, 200001, 200002, 200032, 200033];
        var conditions = goals.Select(id => data.Achievements.Get(id)!.Condition!).ToHashSet();
        world.Achievements.Scripts = new FakeAchievementScripts((_, _, _) => false);
        var p = NewPlayer(world, data, 3_300_031, 10, 10, out var client);
        p.Character.Class = 4056; // Ranger, as in live batch 46 (max base level 175 under job_basehpsp_db)
        map.Actor.Post(() => map.Add(p));
        map.Actor.Pump();
        world.Achievements.Scripts = new FakeAchievementScripts((pl, script, _) => conditions.Contains(script) && pl.Character.BaseLevel >= 175);
        client.Clear();
        map.Actor.Post(() => PlayerCommands.ChangeBaseLevel(p, data, 174));
        map.Actor.Pump();
        var done = client.Of<ZcAchUpdate>().Where(u => u.Ach.Completed == 1 && goals.Contains((int)u.Ach.AchId)).Select(u => (int)u.Ach.AchId);
        Assert.Equal([200000, 200001, 200002, 200032, 200033], done);
    }

    // clif_parse_LoadEndAck sends clif_changelook(sd, LOOK_WEAPON, 0) to AREA before map_addblock (clif.cpp:10773,
    // 10807): the players around the cell see the loading player's weapon look. rAthena showed SkillTest1 the
    // ZC_SPRITE_CHANGE2 of SkillTest9 each time SkillTest9 loaded a map next to it; ro_server sent it to SkillTest9 only.
    // clif_parse_LoadEndAck counts a view_hpmeter player in mapdata->hpmeter_visible after map_addblock (clif.cpp:10814,
    // 11084-11087); then every HP change nearby reaches them (clif_update_hp, clif.cpp:3538-3541). Live batch 41: the
    // group 99 testers got ZC_NOTIFY_HP_TO_GROUPM for every regen tick on rAthena and none outside a party on ro_server,
    // because LoadEnd ran before MapInstance.Add and read p.Map as null.
    [Fact]
    public void AGmWithViewHpMeterCountsOnTheMapLoaded()
    {
        var (world, map, data) = NewWorld(PlayerGroupDb.Load(TestData.Paths));
        var other = NewPlayer(world, data, 3_300_021, 12, 10, out _);
        map.Actor.Post(() => map.Add(other));
        map.Actor.Pump();
        var gm = NewPlayer(world, data, 3_300_022, 10, 10, out var gmClient);
        gm.PendingMap = map;
        map.Actor.Post(() => { EnterSequence.LoadEnd(gm, data, connectNew: true); map.Add(gm); });
        map.Actor.Pump();
        gmClient.Clear();
        map.Actor.Post(() => { other.Character.Hp -= 1; EnterSequence.Par(other, Sp.Hp, other.Character.Hp); });
        map.Actor.Pump();
        Assert.Contains(gmClient.Of<ZcNotifyHpToGroupm>(), h => h.Aid == (uint)other.AccountId);
    }

    [Fact]
    public void TheWeaponLookOnLoadReachesTheArea()
    {
        var (world, map, data) = NewWorld();
        var near = NewPlayer(world, data, 3_300_011, 10, 10, out var nearClient);
        var far = NewPlayer(world, data, 3_300_012, 35, 35, out var farClient);
        map.Actor.Post(() => { map.Add(near); map.Add(far); });
        map.Actor.Pump();
        var p = NewPlayer(world, data, 3_300_013, 12, 10, out var client);
        p.PendingMap = map;
        nearClient.Clear();
        farClient.Clear();
        map.Actor.Post(() => EnterSequence.LoadEnd(p, data, connectNew: false));
        map.Actor.Pump();
        Assert.Contains(client.Of<ZcSpriteChange2>(), s => s.Aid == (uint)p.AccountId && s.Type == 2);
        Assert.Contains(nearClient.Of<ZcSpriteChange2>(), s => s.Aid == (uint)p.AccountId && s.Type == 2);
        Assert.DoesNotContain(farClient.Of<ZcSpriteChange2>(), s => s.Aid == (uint)p.AccountId);
    }

    // pc_equipitem sends clif_changelook for EQP_HAND_R and for EQP_HAND_L (pc.cpp:12172-12197); a two-handed weapon sends
    // ZC_SPRITE_CHANGE2 type 2 twice. rAthena did so when SkillTest1 wore a Six Shooter; ro_server sent it once.
    [Fact]
    public void ATwoHandedWeaponSendsTheWeaponLookTwice()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 24, baseLv: 99);
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 13100, Identify = true }, 1)));
        client.Clear();
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, p.Inventory.First(i => i.NameId == 13100).Index, (uint)EquipPos.Arms)));
        Assert.Equal(2, client.Of<ZcSpriteChange2>().Count(s => s.Type == 2 && s.Val == 13100));
    }

    // skill_unitsetting starts SC_DANCING and runs skill_check_pc_partner(.., 1, 1) before the cells are made
    // (skill.cpp:6191-6200, 8037-8055): with CG_MOONLIT the partner dances too, the partner "uses" the skill on the caster,
    // there is no Ensemble Fatigue, and the EFST_MOON icons reach the client before the ZC_SKILL_ENTRY packets.
    [Fact]
    public void ShelteringBlissStartsThePartnersDanceBeforeTheCellsAreShown()
    {
        var env = new SkillEnv();
        Player Dancer(int x, short job, string sex, int weapon, out FakeClient c)
        {
            var p = env.AddPlayer(x, 20, out c, job: job, baseLv: 99);
            p.Character.Sex = sex;
            p.Character.PartyId = 7;
            p.Character.Sp = p.Character.MaxSp = 2000;
            env.Run(() => InventoryOps.Add(p, env.Data, new InventoryItem { NameId = weapon, Identify = true }, 1));
            env.Run(() => InventoryOps.Equip(p, env.Data, p.Inventory.First(i => i.NameId == weapon).Index, (uint)EquipPos.HandR));
            env.Run(() => SkillTree.AllSkillUp(p, env.Data));
            return p;
        }
        var clown = Dancer(20, 4020, "M", 1901, out var client);   // JOB_CLOWN, Violin
        var gypsy = Dancer(21, 4021, "F", 1950, out _);            // JOB_GYPSY, Rope
        client.Clear();
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, clown, ClownSkills.CG_MOONLIT, 1, clown.Id)));
        env.Advance(100);
        Assert.Equal(ClownSkills.CG_MOONLIT, gypsy.Sc.Get(ClownSc.Dancing)!.Val1 & 0xFFFF);
        Assert.False(clown.Sc.Has(BardSc.EnsembleFatigue));
        Assert.False(gypsy.Sc.Has(BardSc.EnsembleFatigue));
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == ClownSkills.CG_MOONLIT && u.SrcAid == (uint)gypsy.Id && u.TargetAid == (uint)clown.Id);
        var sent = client.Of<IPacket>().ToList();
        var firstEntry = sent.FindIndex(x => x is ZcSkillEntry);
        Assert.True(firstEntry > 0);
        Assert.True(sent.FindLastIndex(x => x is ZcMsgStateChange3 m && m.Index == (short)Efst.Moon) < firstEntry);
    }
}
