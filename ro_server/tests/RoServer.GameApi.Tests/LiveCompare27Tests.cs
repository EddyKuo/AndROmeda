// Fixes from the 2026-12-16 live comparison against rathena (acceptance batch 27): what pc_jobchange, @allstats,
// @clonestat and @trait_all send, and mobdb_searchname. Expected values come from rathena src/map/pc.cpp, atcommand.cpp,
// status.cpp and mob.cpp (commit 1c33058), GPL-3.0.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class LiveCompare27Tests
{
    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }
    private static void ClearSent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) c.Sent.Clear(); }

    // pc_jobchange (pc.cpp:11061) calls pc_show_questinfo: an icon whose condition held for the old job is taken off
    // (ZC_QUEST_NOTIFY_EFFECT QTYPE_NONE). Live batch 27 (@jobchange 8 in izlude/prontera): rathena sent three of them,
    // ro_server none.
    [Fact]
    public void AJobChangeRefreshesTheQuestIcons()
    {
        using var w = new TestWorld();
        var conditions = new FakeConditions();
        w.World.Achievements.Scripts = conditions;
        var nd = w.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "prontera", X = 150, Y = 180, Name = System.Text.Encoding.Latin1.GetBytes("JobIcon"),
            ExName = "JobIcon#" + Guid.NewGuid().ToString("N")[..6], Class = 100,
        });
        var map = w.World.Map("prontera")!;
        OnMap.Run(map, () => 0); // AddNpc posts the placement to the map
        Assert.Equal(ResultCode.Ok, w.Api.Quest.Info(new CallContext(Caller.Npc(nd.Id)), 0, 1, "Class == Job_Novice").Code);
        const string wrapped = "achievement_condition( Class == Job_Novice );";
        conditions.Answers[wrapped] = true;
        var p = w.AddPlayer("Jc" + Guid.NewGuid().ToString("N")[..6]);
        OnMap.Run(map, () => { QuestInfo.Reinit(p); QuestInfo.Show(p); return 0; }); // clif_parse_LoadEndAck
        Assert.Contains(Sent(p), x => x is ZcQuestNotifyEffect { Effect: 0 } e && e.NpcId == (uint)nd.Id);

        conditions.Answers[wrapped] = false; // the condition fails for the new job
        ClearSent(p);
        Assert.True(w.Api.Skill.JobChange(TestWorld.Npc(p), 8).Ok); // JOB_PRIEST
        Assert.Contains(Sent(p), x => x is ZcQuestNotifyEffect { Effect: QuestInfo.QTypeNone } e && e.NpcId == (uint)nd.Id);
    }

    // pc_unequipitem (pc.cpp:12427-12457): clif_changelook LOOK_WEAPON goes out before clif_unequipitemack. Live batch 27
    // (@jobchange 8 with a Knife): rathena ZC_SPRITE_CHANGE2 type 2, then ZC_REQ_TAKEOFF_EQUIP_ACK; ro_server the other way.
    [Fact]
    public void TakingTheWeaponOffSendsTheLookBeforeTheAck()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Jk" + Guid.NewGuid().ToString("N")[..6]);
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(1201, 1)).Ok); // Knife: Acolytes cannot use it
        var knife = p.Inventory.Last(i => i.NameId == 1201 && i.Equip == 0);
        knife.Equip = (uint)EquipPos.HandR;
        p.Character.Weapon = 1;
        ClearSent(p);
        Assert.True(w.Api.Skill.JobChange(ctx, 8).Ok);
        var order = Sent(p).Select(x => x switch
        {
            ZcSpriteChange2 { Type: 2 } => "look",
            ZcReqTakeoffEquipAck { Flag: 0 } a when a.Index == knife.Index + 2 => "ack",
            _ => null,
        }).Where(x => x is not null).ToList();
        Assert.True(order.Count >= 2, string.Join(",", order));
        Assert.Equal(["look", "ack"], order.Take(2));
        Assert.Equal(0u, knife.Equip);
    }

    // mobdb_searchname (mob.cpp:293-301) walks mob_db, a std::unordered_map (database.hpp:86), in libstdc++'s order; six
    // monsters are named "Poring" (1002, 1725, 1847, 1973, 2401, 3384) and 1973 comes first. Live batch 27: "@showmobs
    // poring" on prt_fild08 printed msg 1252 and no ZC_COMPASS on rathena, 87 marks (mob 1002) on ro_server. @monster
    // still takes the AegisName PORING first (atcommand.cpp:2349).
    [Fact]
    public void SearchNameWalksMobDbInItsHashOrder()
    {
        using var w = new TestWorld();
        var ctx = new CallContext(Caller.System);
        Assert.Equal(1973, w.Api.Monster.SearchName(ctx, "poring").Value);
        Assert.Equal(1002, w.Api.Monster.Find(ctx, "poring").Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Monster.SearchName(ctx, "nosuchmob").Code);
        // the order itself: identity hash, a new bucket goes to the front of the list
        Assert.Equal([3, 2, 1], Core.Data.AtCommandSuggestions.UnorderedMapOrder(new[] { 1, 2, 3 }));
    }

    private static List<(uint Type, int Base, int Plus)> Couples(Player p, uint type) =>
        [.. Sent(p).OfType<ZcCouplestatus>().Where(c => c.StatusType == type).Select(c => (c.StatusType, c.DefaultStatus, c.PlusStatus))];

    // ACMD_FUNC(stat_all) (atcommand.cpp:3061-3069): clif_updatestatus(SP_STR + i) before status_calc_pc, so the first
    // ZC_COUPLESTATUS carries the new base and the old total minus it; the recalculation then sends the new total. Live
    // batch 27 (@allstats): rathena "STR 205 -200" first, ro_server only the line after the recalculation.
    [Fact]
    public void AllStatsSendsTheStatsBeforeTheRecalculation()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("As" + Guid.NewGuid().ToString("N")[..6]);
        var before = p.Status.Str;
        var baseStr = p.Character.Str;
        ClearSent(p);
        Assert.True(w.Api.Player.AdjustAllStats(TestWorld.Npc(p), 3).Ok);
        var str = Couples(p, 13);
        Assert.Equal((13u, baseStr + 3, before - (baseStr + 3)), str[0]);
        Assert.Equal((13u, baseStr + 3, p.Status.Str - (baseStr + 3)), str[^1]);
        // the needed points (SP_USTR) go out with it, before the recalculation's lines
        var sent = Sent(p);
        Assert.True(sent.FindIndex(x => x is ZcStatusChange { StatusId: 32 }) < sent.FindLastIndex(x => x is ZcCouplestatus { StatusType: 13 }));
    }

    // pc_resetstate (pc.cpp:9369-9416) sends STR..CRT, USTR..UCRT and the points before status_calc_pc; @clonestat then
    // sends each copied stat before its own status_calc_pc (atcommand.cpp:10998-11016). Live batch 27 (@clonestat
    // SkillTest9 from a novice with STR 5): rathena "STR 1 +4" and the trait lines 219-224, ro_server "STR 1 +0" only.
    [Fact]
    public void CloneStatsSendsTheResetAndTheCopyBeforeTheRecalculation()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Cs" + Guid.NewGuid().ToString("N")[..6]);
        var src = w.AddPlayer("Cs" + Guid.NewGuid().ToString("N")[..6]);
        p.Character.Str = 5;
        Core.Status.StatusNotify.Recalc(p, w.World.Data);
        var total = p.Status.Str;
        src.Character.Str = 9;
        ClearSent(p);
        Assert.True(w.Api.Player.CloneStats(TestWorld.Npc(p), src.CharId).Ok);
        var str = Couples(p, 13);
        Assert.Equal((13u, 1, total - 1), str[0]); // pc_resetstate, before its status_calc_pc
        Assert.Equal((13u, 1, 0), str[1]); // pc_resetstate's status_calc_pc
        Assert.Equal((13u, 9, 1 - 9), str[2]); // the copy, before @clonestat's status_calc_pc
        Assert.Contains(Sent(p), x => x is ZcCouplestatus { StatusType: 219 }); // pc_resetstate's SP_POW
        Assert.Contains(Sent(p), x => x is ZcStatusChange { StatusId: 247 }); // and SP_UPOW
    }

    // status_calc_bl_ (status.cpp:6663-6674, RENEWAL) sends SP_POW..SP_CRT when the total changed, and clif_updatestatus
    // SP_POW puts the job bonus in plus_status. Live batch 27 (@jobchange 4252, Dragon Knight job level 1): rathena sent
    // "POW 0 +1", ro_server nothing.
    [Fact]
    public void AJobChangeSendsTheTraitBonusOfTheNewJob()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Tj" + Guid.NewGuid().ToString("N")[..6]);
        ClearSent(p);
        Assert.True(w.Api.Skill.JobChange(TestWorld.Npc(p), 4252).Ok); // JOB_DRAGON_KNIGHT
        var pow = p.Status.Pow - p.Character.Pow;
        Assert.True(pow > 0, "no POW job bonus at job level 1");
        Assert.Contains(Couples(p, 219), c => c.Plus == pow);
    }

    // pc_jobchange with upper -1, the jobchange buildin's default, keeps nothing of the old job (pc.cpp:10855-10870): a
    // transcendent third job becomes the fourth job, which has no transcendent form, and can go back to the plain third job.
    [Theory]
    [InlineData(4078, 4259)] // JOB_GENETIC_T -> JOB_BIOLO
    [InlineData(4060, 4252)] // JOB_RUNE_KNIGHT_T -> JOB_DRAGON_KNIGHT
    [InlineData(4078, 4071)] // JOB_GENETIC_T -> JOB_GENETIC
    public void AScriptJobChangeTakesTheJobAsGiven(int from, int to)
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Ju" + Guid.NewGuid().ToString("N")[..6]);
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Skill.JobChange(ctx, from).Ok);
        Assert.True(w.Api.Skill.JobChange(ctx, to).Ok);
        Assert.Equal(to, (int)p.Character.Class);
    }
}
