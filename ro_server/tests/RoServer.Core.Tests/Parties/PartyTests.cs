// Parties, party exp share and loot, friends and chat rooms on one map (Core/Social).
// The expected numbers are worked out by hand from rathena (commit 1c33058):
// mob.cpp mob_dead 3130-3229, party.cpp party_exp_share 1238-1296, party_share_loot
// 1298-1363, pc.cpp pc_takeitem 6203-6244, chat.cpp.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Parties;

/// <summary>Returns the queued values for Between, clamped to the range (rnd_value).</summary>
public sealed class QueueRandom(params int[] values) : IRandom
{
    private readonly Queue<int> _values = new(values);
    public int Next(int maxExclusive) => _values.Count > 0 ? Math.Min(_values.Dequeue(), maxExclusive - 1) : 0;
    public int Between(int min, int max) => _values.Count > 0 ? Math.Clamp(_values.Dequeue(), min, max) : min;
}

public sealed class SocialEnv
{
    public SocialEnv()
    {
        Env = new RewardEnv(TestData.Battle);
        World = new GameWorld(Env.Data, Env.Clock) { RunActors = false };
        Hub = new SocialHub(World);
        Env.Map.Social = Hub;
    }

    public RewardEnv Env { get; }
    public GameWorld World { get; }
    public SocialHub Hub { get; }
    public PartyService Parties => Hub.Parties;

    public Player Add(int x, int y, out FakeClient client, short baseLevel = 1)
    {
        var p = Env.AddPlayer(x, y, out client, baseLevel: baseLevel);
        p.Skills[1] = 9; // NV_BASIC 9: may create parties and chat rooms
        Assert.True(World.TryAddOnline(p));
        return p;
    }

    /// <summary>A creates a party, B (and C) accept the invite. Runs the map queue in between.</summary>
    public async Task<int> Party(Player leader, params Player[] members)
    {
        var id = await Parties.CreateAsync(leader, "Team" + leader.AccountId, 0, 0);
        Assert.True(id > 0);
        foreach (var m in members)
        {
            Assert.True(Parties.Invite(leader, m.Character.Name));
            Assert.True(Parties.ReplyInvite(m, id, 1));
        }
        Env.Map.Actor.Pump();
        return id;
    }
}

public sealed class PartyTests
{
    private static MobData Poring => TestData.Mobs.Get(1002)!;
    private static readonly int[] NoDrops = Enumerable.Repeat(9999, 8).ToArray();

    [Fact]
    public async Task APartyMadeOnTheSpotSeesWhereItsMembersWalk()
    {
        // party_send_xy_timer runs from the start of the server (party.cpp do_init_party), not from the first map load
        // of somebody who is in a party already.
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out var cb);
        await s.Party(a, b);
        cb.Clear();
        s.Env.Map.Actor.Post(() => s.Env.Map.Relocate(a, 40, 30));
        s.Env.Clock.Advance(1000);
        s.Env.Map.Actor.Pump();
        var dot = Assert.Single(cb.Of<ZcNotifyPositionToGroupm>());
        Assert.Equal(((uint)a.AccountId, (short)40, (short)30), (dot.Aid, dot.X, dot.Y));
    }

    [Fact]
    public async Task CreateInviteAcceptSendsTheMemberListToEveryone()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out var ca);
        var b = s.Add(31, 30, out var cb);
        var id = await s.Parties.CreateAsync(a, "Team", 1, 0);
        Assert.True(id > 0);
        Assert.Equal(id, a.Character.PartyId);
        Assert.Single(ca.Of<ZcAckMakeGroup>(), r => r.Result == 0);

        Assert.True(s.Parties.Invite(a, b.Character.Name));
        var req = Assert.Single(cb.Of<ZcPartyJoinReq>());
        Assert.Equal(id, req.Grid);
        Assert.True(s.Parties.ReplyInvite(b, id, 1));
        s.Env.Map.Actor.Pump();

        Assert.Equal(id, b.Character.PartyId);
        // party_member_added: the inviter hears "accepted" (2)
        Assert.Contains(ca.Of<ZcPartyJoinReqAck>(), r => r.Result == (int)PartyReply.Accepted);
        // clif_party_info to the whole party: two members, A the leader
        var list = cb.Of<ZcGroupList>().Last();
        Assert.Equal(2, list.Members.Count);
        Assert.Equal((uint)a.AccountId, list.Members.Single(m => m.Leader == 0).Aid);
        Assert.Contains(ca.Of<ZcGroupList>(), l => l.Members.Count == 2);
        var view = s.Parties.Get(id)!;
        Assert.Equal("Team", view.Name);
        Assert.Equal(1, view.Item);
    }

    [Fact]
    public async Task ANewMemberGetsTheHpOfTheOthers()
    {
        // party.cpp:681-686: clif_hpmeter_single of every other member to the one who joined
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out var cb);
        a.Character.Hp = 17;
        await s.Party(a, b);
        var hp = Assert.Single(cb.Of<ZcNotifyHpToGroupm>(), h => h.Aid == (uint)a.AccountId);
        Assert.Equal((17, a.Character.MaxHp), (hp.Hp, hp.Maxhp));
    }

    [Fact]
    public async Task ASecondInviteToSomeoneInAPartyIsRefused()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out var ca);
        var b = s.Add(31, 30, out _);
        var c = s.Add(32, 30, out _);
        await s.Party(a, b);
        await s.Party(c);
        Assert.False(s.Parties.Invite(c, b.Character.Name));
        Assert.False(s.Parties.Invite(b, c.Character.Name)); // B is not the leader
        Assert.False(s.Parties.Invite(a, "nobody"));
        Assert.Contains(ca.Of<ZcPartyJoinReqAck>(), r => r.Result == (int)PartyReply.Offline);
    }

    [Fact]
    public async Task PartyChatGoesToEveryMemberWithTheWholeText()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out var ca);
        var b = s.Add(50, 50, out var cb);
        var c = s.Add(31, 30, out var cc);
        await s.Party(a, b);
        var text = System.Text.Encoding.Latin1.GetBytes(a.Character.Name + " : hello");
        Assert.True(s.Parties.Message(a, text));
        Assert.Equal(text, Assert.Single(ca.Of<ZcNotifyChatParty>()).Message);
        Assert.Equal((uint)a.AccountId, Assert.Single(cb.Of<ZcNotifyChatParty>()).Aid);
        Assert.Empty(cc.Of<ZcNotifyChatParty>()); // not in the party
        Assert.NotNull(c);
    }

    [Fact]
    public async Task LeaderLeavingBreaksTheParty()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out var cb);
        var id = await s.Party(a, b);
        Assert.True(s.Parties.Leave(a));
        Assert.Null(s.Parties.Get(id));
        Assert.Equal(0, a.Character.PartyId ?? 0);
        Assert.Equal(0, b.Character.PartyId ?? 0);
        Assert.Contains(cb.Of<ZcDeleteMemberFromGroup>(), d => d.Aid == (uint)b.AccountId);
    }

    [Fact]
    public async Task EvenShareSplitsThePooledExpBetweenTheMembersOnTheMap()
    {
        // Only A hits: per = 1, Poring gives 150 / 40 to A, which goes to the party pool instead.
        // party_exp_share: two members alive on the map -> 150 / 2 = 75 base, 40 / 2 = 20 job each,
        // party_even_share_bonus 0. A (level 1) has no level penalty; B (level 10) is 9 levels above
        // the Poring: Renewal exp penalty 95 % -> apply_rate(75, 95) = 75 * 95 / 100 = 71.
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out _, baseLevel: 10);
        var id = await s.Party(a, b);
        Assert.True(s.Parties.ChangeOption(a, 1, null));
        Assert.Equal(1, s.Parties.Get(id)!.Exp);
        s.Env.Run(() => MobRewards.Distribute(s.Env.Map, Poring, Poring.Level, 25, 25, [(a, 55)], s.Env.Data, a, new ScriptedRandom(NoDrops)));
        Assert.Equal(75, a.Character.BaseExp);
        Assert.Equal(71, b.Character.BaseExp);
        Assert.Equal(2, a.Character.JobLevel); // 20 job exp >= 10
    }

    [Fact]
    public async Task EvenShareLeavesOutDeadMembersAndMembersOnOtherMaps()
    {
        // B is dead: c = 1, so A gets the whole 150.
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out _);
        await s.Party(a, b);
        Assert.True(s.Parties.ChangeOption(a, 1, null));
        b.Character.Hp = 0;
        s.Env.Run(() => MobRewards.Distribute(s.Env.Map, Poring, Poring.Level, 25, 25, [(a, 55)], s.Env.Data, a, new ScriptedRandom(NoDrops)));
        Assert.Equal(150, a.Character.BaseExp);
        Assert.Equal(0, b.Character.BaseExp);
    }

    [Fact]
    public async Task TwoAttackersInOneSharePartyPoolTheirExp()
    {
        // A 150 of 250 damage, B 100: per A = 0.6 * 1.25 = 0.75 -> 112 base / 30 job; per B = 0.4 * 1.25 = 0.5
        // -> 75 / 20 (MobRewardTests). Pool 187 / 50, split by 2 -> 93 / 25 each.
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out _);
        await s.Party(a, b);
        Assert.True(s.Parties.ChangeOption(a, 1, null));
        s.Env.Run(() => MobRewards.Distribute(s.Env.Map, Poring, Poring.Level, 25, 25, [(b, 100), (a, 150)], s.Env.Data, a, new ScriptedRandom(NoDrops)));
        Assert.Equal(93, a.Character.BaseExp);
        Assert.Equal(93, b.Character.BaseExp);
    }

    [Fact]
    public async Task WithoutExpShareEachMemberKeepsTheirOwn()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out _);
        await s.Party(a, b);
        s.Env.Run(() => MobRewards.Distribute(s.Env.Map, Poring, Poring.Level, 25, 25, [(a, 55)], s.Env.Data, a, new ScriptedRandom(NoDrops)));
        Assert.Equal(150, a.Character.BaseExp);
        Assert.Equal(0, b.Character.BaseExp);
    }

    [Fact]
    public async Task ExpShareIsRefusedWhenLevelsAreMoreThanFifteenApart()
    {
        // party_check_exp_share: max - min <= party_share_level (15); otherwise flag 1 and exp stays 0.
        var s = new SocialEnv();
        var a = s.Add(30, 30, out var ca);
        var b = s.Add(31, 30, out _, baseLevel: 17);
        var id = await s.Party(a, b);
        s.Parties.ChangeOption(a, 1, null);
        Assert.Equal(0, s.Parties.Get(id)!.Exp);
        var opt = ca.Of<ZcReqGroupinfoChangeV2>().Last();
        Assert.Equal(2u, opt.ExpOption); // the leader sees the refusal (exp field 2)
    }

    [Fact]
    public async Task ThePartyShareRangeAndTheFriendLimitAreSettings()
    {
        var s = new SocialEnv();
        s.Env.Data.Char = new CharConf { PartyShareLevel = 16 };
        s.Env.Data.Limits = new ServerLimits { MaxFriends = 1 };
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out _, baseLevel: 17);
        var c = s.Add(31, 31, out _);
        var id = await s.Party(a, b);
        s.Parties.ChangeOption(a, 1, null);
        Assert.Equal(1, s.Parties.Get(id)!.Exp); // 16 levels apart
        Assert.True(s.Hub.Friends.Add(a, b.Character.Name));
        Assert.True(s.Hub.Friends.Reply(b, a.AccountId, 1));
        Assert.False(s.Hub.Friends.Add(a, c.Character.Name));
        Assert.Equal([b.CharId], s.Hub.Friends.List(a).Select(f => f.CharId));
    }

    private static FloorItem Drop(RewardEnv env, int x, int y, int first) =>
        env.Run(() => FloorItems.Add(env.Map, env.Data, new InventoryItem { NameId = 909, Amount = 1 }, 1, x, y,
            first, 0, 0, 0, null, true, Dir.Center, BlType.Pc, new ScriptedRandom()))!;

    [Fact]
    public async Task SharedPickupLetsPartyMembersOfTheTopAttackerTakeTheLootAtOnce()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out _);
        var c = s.Add(31, 31, out _);
        await s.Party(a, b);
        var item = Drop(s.Env, 31, 30, first: a.CharId);
        // No shared pickup (item & 1 == 0): only A until the first tick.
        Assert.False(s.Env.Run(() => FloorItems.TakeItem(b, s.Env.Data, item)));
        Assert.True(s.Parties.ChangeOption(a, 0, 1));
        Assert.False(s.Env.Run(() => FloorItems.TakeItem(c, s.Env.Data, item))); // not in the party
        Assert.True(s.Env.Run(() => FloorItems.TakeItem(b, s.Env.Data, item)));
        Assert.Contains(b.Inventory, i => i.NameId == 909);
    }

    [Fact]
    public async Task RandomShareGivesTheItemToAMemberOnTheMap()
    {
        // party_share_loot with item & 2: rnd_value(0, count - 1) among the members alive on the map.
        // The members are A then B in slot order; the scripted roll 1 picks B although A picked it up.
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out _);
        await s.Party(a, b);
        Assert.True(s.Parties.ChangeOption(a, 0, 2));
        s.Env.Map.Random = new QueueRandom(1);
        var item = Drop(s.Env, 30, 30, first: a.CharId);
        Assert.True(s.Env.Run(() => FloorItems.TakeItem(a, s.Env.Data, item)));
        Assert.DoesNotContain(a.Inventory, i => i.NameId == 909);
        Assert.Contains(b.Inventory, i => i.NameId == 909);
    }

    [Fact]
    public async Task HpChangesReachPartyMembersAround()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out var cb);
        await s.Party(a, b);
        cb.Clear();
        s.Env.Run(() => EnterSequence.Par(a, Sp.Hp, a.Character.Hp - 1));
        var hp = Assert.Single(cb.Of<ZcNotifyHpToGroupm>());
        Assert.Equal((uint)a.AccountId, hp.Aid);
    }

    [Fact]
    public void FriendRequestAcceptedAddsBothWays()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out var ca);
        var b = s.Add(31, 30, out var cb);
        Assert.True(s.Hub.Friends.Add(a, b.Character.Name));
        var req = Assert.Single(cb.Of<ZcReqAddFriends>());
        Assert.Equal((uint)a.AccountId, req.ReqAid);
        Assert.True(s.Hub.Friends.Reply(b, a.AccountId, 1));
        Assert.Contains(ca.Of<ZcAddFriendsList>(), f => f.Result == 0 && f.FriendGid == (uint)b.CharId);
        Assert.Contains(cb.Of<ZcAddFriendsList>(), f => f.Result == 0 && f.FriendGid == (uint)a.CharId);
        Assert.Equal([b.CharId], s.Hub.Friends.List(a).Select(f => f.CharId));
        Assert.Equal([a.CharId], s.Hub.Friends.List(b).Select(f => f.CharId));

        Assert.True(s.Hub.Friends.Remove(a, b.AccountId, b.CharId));
        Assert.Empty(s.Hub.Friends.List(a));
        Assert.Single(ca.Of<ZcDeleteFriends>());
    }

    [Fact]
    public void ChatRoomCreateJoinLeaveAndTheBoardAround()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out var ca);
        var b = s.Add(31, 30, out var cb);
        var c = s.Add(32, 30, out var cc);
        var title = System.Text.Encoding.Latin1.GetBytes("Hi");
        var bc = BattleConfigView.From(s.Env.Data.Battle);
        var room = s.Env.Run(() => ChatRooms.Create(s.Env.Map, a, 5, true, [], title, 77, bc))!;
        Assert.NotNull(room);
        Assert.Single(ca.Of<ZcAckCreateChatroom>(), r => r.Flag == 0);
        var board = Assert.Single(cb.Of<ZcRoomNewentry>());
        Assert.Equal((a.Id, 77, (ushort)1), (board.Owner, board.Id, board.Users));
        Assert.Empty(ca.Of<ZcRoomNewentry>()); // AREA_WOSC: not to the people in the room

        Assert.True(s.Env.Run(() => ChatRooms.Join(s.Env.Map, b, 77, [])));
        var enter = Assert.Single(cb.Of<ZcEnterRoom>());
        Assert.Equal([0u, 1u], enter.Members.Select(m => m.Flag)); // the owner first
        Assert.Single(ca.Of<ZcMemberNewentry>(), m => m.Count == 2);
        Assert.Equal((ushort)2, cc.Of<ZcRoomNewentry>().Last().Users);

        // global chat inside the room stays in the room
        s.Env.Run(() => ChatRooms.GlobalMessage(s.Env.Map, b, new ZcNotifyChat { Gid = (uint)b.Id, Message = [1] }));
        Assert.Single(ca.Of<ZcNotifyChat>());
        Assert.Empty(cc.Of<ZcNotifyChat>());

        // the owner leaves: B owns the room now
        Assert.True(s.Env.Run(() => ChatRooms.Leave(a)));
        Assert.Contains(cb.Of<ZcMemberExit>(), m => m.Count == 1);
        Assert.Contains(cb.Of<ZcRoleChange>(), r => r.Flag == 0);
        Assert.Same(b, room.Owner);
        Assert.True(s.Env.Run(() => ChatRooms.Leave(b)));
        Assert.Contains(cc.Of<ZcDestroyRoom>(), d => d.ChatId == 77u);
        Assert.Null(ChatRooms.Of(b));
    }

    [Fact]
    public void ChatRoomPasswordAndKick()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out _);
        var b = s.Add(31, 30, out var cb);
        var bc = BattleConfigView.From(s.Env.Data.Battle);
        var pass = System.Text.Encoding.Latin1.GetBytes("pw");
        s.Env.Run(() => ChatRooms.Create(s.Env.Map, a, 5, false, pass, [65], 78, bc));
        Assert.False(s.Env.Run(() => ChatRooms.Join(s.Env.Map, b, 78, [])));
        Assert.Single(cb.Of<ZcRefuseEnterRoom>(), r => r.Result == (byte)EnterRoomResult.WrongPassword);
        Assert.True(s.Env.Run(() => ChatRooms.Join(s.Env.Map, b, 78, pass)));
        Assert.True(s.Env.Run(() => ChatRooms.Kick(a, System.Text.Encoding.Latin1.GetBytes(b.Character.Name))));
        Assert.Contains(cb.Of<ZcMemberExit>(), m => m.Kicked == 1);
        Assert.False(s.Env.Run(() => ChatRooms.Join(s.Env.Map, b, 78, pass)));
        Assert.Contains(cb.Of<ZcRefuseEnterRoom>(), r => r.Result == (byte)EnterRoomResult.Kicked);
    }
}
