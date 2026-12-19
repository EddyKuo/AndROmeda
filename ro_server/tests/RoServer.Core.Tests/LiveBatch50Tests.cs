// Live batch 50 (docs/4-status/43-testing/438-ro-server-acceptance.md 第 50 批), rathena commit 1c33058.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveBatch50Tests
{
    private static (GameWorld World, MapInstance A, MapInstance B, Player P) TwoMaps()
    {
        var d = TestData.Data();
        var grid = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray());
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = grid, ["other"] = new("other", grid.Width, grid.Height, grid.Gat) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, StatusChanges = SkillData_.StatusChanges,
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var a = world.Map("test")!;
        var b = world.Map("other")!;
        a.Actor.Pump();
        b.Actor.Pump();
        var row = new CharacterRow
        {
            CharId = 5_500_101, AccountId = 5_600_101, Name = "Warper50", LastMap = "test", LastX = 10, LastY = 10,
            SaveMap = "test", SaveX = 20, SaveY = 20, BaseLevel = 80, Hp = 100, MaxHp = 100,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Status = data.Status.Calc(p);
        Assert.True(world.TryAddOnline(p));
        a.Actor.Post(() => a.Add(p));
        a.Actor.Pump();
        return (world, a, b, p);
    }

    // pc_setpos with state.changemap ends the statuses flagged RemoveOnMapWarp in db/re/status.yml (Cloaking, Warm, the
    // three Comforts, Miracle, Bossmapinfo, Cloakingexceed, Propertywalk, Suhide) before the map change goes out
    // (pc.cpp:6984-6993). Live batch 50 cm: after "@warp gl_cas01_" rAthena sent the Convex Mirror's
    // ZC_MSG_STATE_CHANGE 253 off before ZC_NPCACK_MAPMOVE; ro_server ended it a second later at the status timer
    // ("not on same map anymore"), and kept the others.
    [Fact]
    public async Task AMapChangingWarpEndsTheRemoveOnMapWarpStatusesBeforeTheMapChange()
    {
        var (world, a, _, p) = TwoMaps();
        var client = (FakeClient)p.Client;
        a.Actor.Post(() =>
        {
            StatusChange.ScStart1(a, p, p, TaekwonSc.Miracle, 100, 1, 600_000); // RemoveOnMapWarp
            StatusChange.ScStart1(a, p, p, Sc.Blessing, 100, 10, 600_000); // no flag
        });
        a.Actor.Pump();
        Assert.True(p.Sc.Has(TaekwonSc.Miracle) && p.Sc.Has(Sc.Blessing));

        // the same map: state.changemap is false, nothing ends
        var same = world.WarpAsync(p, "test", 12, 12);
        a.Actor.Pump();
        Assert.True(await same);
        Assert.True(p.Sc.Has(TaekwonSc.Miracle));
        a.Actor.Post(() => a.Add(p));
        a.Actor.Pump();

        client.Clear();
        var warp = world.WarpAsync(p, "other", 5, 5);
        a.Actor.Pump();
        Assert.True(await warp);
        Assert.False(p.Sc.Has(TaekwonSc.Miracle));
        Assert.True(p.Sc.Has(Sc.Blessing));
        var sent = client.Sent.ToList();
        var off = sent.FindIndex(x => x is ZcMsgStateChange { State: 0 });
        var move = sent.FindIndex(x => x is ZcNpcackMapmove);
        Assert.InRange(off, 0, move - 1);
    }

    // pc_allskillup sets the tree's ids and levels, then status_calc_pc copies them to b_skill and runs
    // pc_calc_skilltree; when that changes the array (推論: a Star Gladiator's SG_DEVIL, which pc_allskillup skips, gets its id there)
    // status_calc_pc sends the list (status.cpp:4974-4982) and pc_allskillup sends it once more (pc.cpp:9228-9231).
    // Live batch 50 wm: rAthena sent ZC_SKILLINFO_LIST twice on a Star Gladiator's "@allskill", ro_server once (it built
    // the tree before status_calc_pc, so the compare saw no change). A job whose tree does not change gets one list.
    [Theory]
    [InlineData(4047, 2)] // Star Gladiator
    [InlineData(4012, 1)] // Clown
    public void AllSkillUpSendsTheListTwiceWhenTheTreeBuildChangesIt(short job, int lists)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: job, baseLv: 99);
        p.Character.JobLevel = 50;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        client.Clear();
        env.Run(() => SkillTree.AllSkillUp(p, env.Data));
        Assert.Equal(lists, client.Sent.Count(x => x is ZcSkillinfoList));
    }

    // skill_unit_timer_sub: an expired unit goes through skill_delunit (ZC_SKILL_DISAPPEAR), and only the last one's
    // skill_delunitgroup runs the group's end cases, here SG_*_WARM ending SC_WARM (skill.cpp:12361-12371, delunit
    // 66-73 of skill_delunit, 12018-12027). Live batch 50 wm: rAthena sent ZC_SKILL_DISAPPEAR before the SC_WARM icon
    // went off, ro_server the other way round (its expiry ran skill_delunitgroup first).
    [Fact]
    public void AnExpiredWarmCellDisappearsBeforeItsStatusEnds()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out var client, job: 4047, baseLv: 99);
        env.Run(() =>
        {
            var g = SkillUnits.Place(env.Map, p, TaekwonSkills.SG_SUN_WARM, 1, p.X, p.Y, env.Clock.NowMs)!;
            StatusChange.ScStart4(env.Map, p, p, TaekwonSc.Warm, 100, 1, 0, 0, g.GroupId, 20_000); // the group (10 s) goes first
        });
        client.Clear();
        env.Advance(10_200);
        Assert.False(p.Sc.Has(TaekwonSc.Warm));
        var sent = client.Sent.ToList();
        var gone = sent.FindIndex(x => x is ZcSkillDisappear);
        var off = sent.FindIndex(x => x is ZcMsgStateChange { State: 0 });
        Assert.True(gone >= 0 && off > gone, $"disappear {gone}, off {off}");
    }
}
