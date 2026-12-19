// Differences found in live batch 47 (docs/4-status/43-testing/438-ro-server-acceptance.md batch 47).
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveBatch47Tests
{
    // status_change_timer SC_BURNING (status.cpp:14265-14272): every interval (3 s, status_get_sc_interval) with time
    // left the target takes 1000 + 3% of its MaxHP from itself: clif_damage (ZC_NOTIFY_ACT type 0, the self-hit turns
    // it to face its own direction) and status_fix_damage. Live batch 47 (op, sc_start SC_BURNING,4000): rAthena hit
    // for 1552 after 3 s, ro_server only counted the time down.
    [Fact]
    public void BurningTakesHpEveryInterval()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 1, baseLv: 99);
        var hp = p.Character.Hp;
        var maxHp = Combat.MaxHp(p);
        Assert.True(env.Run(() => StatusChange.Start(env.Map, p, p, Sc.Burning, 10000, 1, 0, 0, 0, 4000, ScStart.NoAvoid | ScStart.NoTickDef)));
        env.Advance(2900);
        Assert.DoesNotContain(client.Sent, x => x is ZcNotifyAct);
        env.Advance(200);
        var damage = 1000 + 3 * maxHp / 100;
        var hit = Assert.Single(client.Sent.OfType<ZcNotifyAct>());
        Assert.Equal((p.Id, p.Id, damage, 0), (hit.SrcId, hit.TargetId, hit.Damage, (int)hit.Type));
        Assert.Equal(Math.Max(0, hp - damage), p.Character.Hp);
        env.Advance(1000);
        Assert.False(p.Sc.Has(Sc.Burning));
        Assert.Single(client.Sent.OfType<ZcNotifyAct>());
    }
    private static Npc Shop(SkillEnv env, int x, int y)
    {
        var nd = new Npc(new NpcSpawn { Subtype = NpcSubtype.Shop, Map = env.Map.Name, X = x, Y = y, Name = "S47"u8.ToArray(), ExName = "S47", Class = 100 }, 110_000_470);
        env.Run(() => typeof(World.MapInstance).GetMethod("PlaceNpc", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(env.Map, [nd])); // internal
        return nd;
    }

    // clif_skill_warppoint (clif.cpp:6275-6279): the Warp Portal menu sets WIP_DISABLE_ALL, so an NPC click answers
    // MSI_BUSY (pc_hasprogress, clif.cpp:12211-12215) until CZ_SELECT_WARPPOINT clears it (13159). Live batch 47 (tp):
    // rAthena answered 1923, ro_server opened the NPC.
    [Fact]
    public void TheWarpPortalMenuKeepsNpcClicksBusyUntilAnAnswer()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 8, baseLv: 99);
        var nd = Shop(env, 12, 10);
        env.Run(() => WarpMenu.Send(p, SkillIds.AL_WARP, ["izlude"], (13 << 16) | 10));
        env.Run(() => NpcClick.Contact(env.Map, p, nd.Id));
        Assert.Contains(client.Sent, x => x is ZcMsg { MsgId: NpcClick.MsiBusy });
        Assert.DoesNotContain(client.Sent, x => x is ZcSelectDealtype);
        client.Clear();
        env.Run(() => WarpMenu.Select(env.Map, p, SkillIds.AL_WARP, "cancel"));
        env.Run(() => NpcClick.Contact(env.Map, p, nd.Id));
        Assert.Contains(client.Sent, x => x is ZcSelectDealtype);
        Assert.DoesNotContain(client.Sent, x => x is ZcMsg);
    }

    // npc_click (npc.cpp:2231-2234): PCBLOCK_NPCCLICK answers MSI_BUSY. ro_server dropped the click in the packet route
    // without an answer.
    [Fact]
    public void AnNpcClickUnderPcBlockAnswersBusy()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var nd = Shop(env, 12, 10);
        ScriptUnits.SetBlock(p, ScriptUnits.PcBlockNpcClick, true);
        env.Run(() => NpcClick.Contact(env.Map, p, nd.Id));
        Assert.Contains(client.Sent, x => x is ZcMsg { MsgId: NpcClick.MsiBusy });
        Assert.DoesNotContain(client.Sent, x => x is ZcSelectDealtype);
    }
    // pc_calc_skillpoint counts only skills the current tree shows (status.skill[i].id, pc.cpp:2518-2540), and
    // status_calc_pc runs pc_calc_skilltree again, dropping what is gone with ZC_SKILLINFO_DELETE before a new list
    // (status.cpp:3767-3769, 4974-4982). Live batch 47 (cu): after @jobchange from a Royal Guard to a Mechanic rAthena sent
    // the 13-skill list, then deleted BS_IRON and the other Blacksmith skills and sent the Merchant list; ro_server kept them.
    [Fact]
    public void AJobChangeDropsTheSkillsThePointsSpentNoLongerReach()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 14, baseLv: 99); // Crusader
        p.Character.JobLevel = 50;
        foreach (var id in new[] { 2, 3, 4, 5, 6, 7, 8 }) p.Skills[id] = 10; // Swordman skills: 70 points
        env.Run(() => SkillTree.Calc(p, env.Data));
        client.Clear();
        env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 10, -1)); // Blacksmith
        Assert.DoesNotContain(SkillIds.BS_IRON, p.SkillState.Tree); // the 9 Novice points reach only the Merchant tree
        Assert.Contains(client.Sent, x => x is ZcSkillinfoDelete { SkillId: SkillIds.BS_IRON });
        var lists = client.Sent.Select((x, i) => (x, i)).Where(t => t.x is ZcSkillinfoList).Select(t => t.i).ToList();
        var del = client.Sent.FindIndex(x => x is ZcSkillinfoDelete);
        Assert.True(lists.Count >= 2 && lists[0] < del && lists[^1] > del); // list, deletes, list

        // pc_allskillup sets the ids of the whole tree before status_calc_pc (pc.cpp:9203-9227), so @allskill right after
        // brings the Blacksmith tree back (live batch 47 cl: Ranger traps after @jobchange and @allskill)
        env.Run(() => SkillTree.AllSkillUp(p, env.Data));
        Assert.Contains(SkillIds.BS_IRON, p.SkillState.Tree);
        Assert.Equal(1, SkillTree.Check(p, SkillIds.BS_IRON) > 0 ? 1 : 0);
    }
    // chat_createpcchat / chat_joinchat call unit_stop_walking(sd, USW_FIXPOS) (chat.cpp:99, 165), which does nothing
    // for a unit that is not walking (unit.cpp:1711-1712), so no ZC_STOPMOVE then. Live batch 47 (rt): ro_server sent
    // ZC_STOPMOVE before ZC_ACK_CREATE_CHATROOM for a player standing still.
    [Fact]
    public void OpeningAChatRoomStandingStillSendsNoStop()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        p.Skills[SkillIds.NV_BASIC] = 9;
        var bc = Social.BattleConfigView.From(env.Data.Battle);
        client.Clear();
        env.Run(() => Social.ChatRooms.Create(env.Map, p, 5, true, [], "C47"u8, 4701, bc));
        Assert.Contains(client.Sent, x => x is ZcAckCreateChatroom);
        Assert.DoesNotContain(client.Sent, x => x is ZcStopmove);

        var q = env.AddPlayer(10, 12, out var cq);
        q.Skills[SkillIds.NV_BASIC] = 9;
        env.Run(() => env.Map.WalkTo(q, 20, 12));
        Assert.True(q.IsWalking);
        cq.Clear();
        env.Run(() => Social.ChatRooms.Create(env.Map, q, 5, true, [], "C47b"u8, 4702, bc));
        Assert.Contains(cq.Sent, x => x is ZcStopmove); // walking: clif_fixpos
    }
}
