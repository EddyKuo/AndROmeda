// Party-bound items, MF_PARTYLOCK, party_invite's order and the mail_writing trade reply (local batch 31), rathena
// commit 1c33058:
//  - party_trade_bound_cancel (src/map/party.cpp:205-210) from party_removemember (728, the leader's trade),
//    party_removemember2 (740), party_leave (793) and party_member_withdraw (827), and the BOUND_PARTY removal of
//    party_member_withdraw (828-831, pc_bound_chk pc.cpp:6772-6782);
//  - the party bound item check at login (src/map/intif.cpp:3489-3496);
//  - MF_PARTYLOCK in party_invite (401-404), party_removemember (701-704), party_leave (761-769), party_changeleader
//    (953-956) and clif_parse_CreateParty2 (src/map/clif.cpp:13826-13829);
//  - party_invite's order (383-472): leader, partylock, instance, ..., invite_request_check (448-451), the session (453-457);
//  - the target's mail_writing in clif_parse_TradeRequest (clif.cpp:12508-12513);
//  - trade_traderequest with invite_request_check off (src/map/trade.cpp:50-55) and the basic_skill_check of
//    clif_parse_TradeRequest (clif.cpp:12516-12519), live batch 38.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Instances;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Parties;

public sealed class PartyBoundAndLockTests
{
    private const int BoundAccount = 1, BoundParty = 3;

    private static GameWorld NewWorld(Dictionary<string, int>? battle = null)
    {
        static MapCells Open(string name) => new(name, 30, 30, new byte[30 * 30]);
        var db = new InstanceDb();
        db.Add(new InstanceData { Id = 7, Name = "Test Dungeon", Limit = 60, Timeout = 30, EnterMap = "1@tst", EnterX = 10, EnterY = 10 });
        var data = TestData.Data();
        var bc = battle is null ? data.Battle : BattleConfig.FromValues(new Dictionary<string, int>(battle));
        var world = new GameWorld(new GameData
        {
            Items = data.Items, Maps = new Dictionary<string, MapCells> { ["prt"] = Open("prt"), ["1@tst"] = Open("1@tst") },
            Jobs = data.Jobs, Refine = data.Refine, Battle = bc, Status = data.Status, Mobs = data.Mobs, InstanceDb = db,
            Messages = data.Messages,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        world.Instances.MapIdOf = name => name switch { "prt" => 0, "1@tst" => 1, _ => -1 };
        world.Guilds.Store = new MemoryGuildStore();
        world.Guilds.StorageStore = new MemoryGuildStorageStore();
        return world;
    }

    private static void PumpAll(GameWorld world)
    {
        for (var i = 0; i < 20; i++)
        {
            var ran = world.Instances.Actor.Pump();
            foreach (var name in new[] { "prt", "1@tst", "0001#000001" })
                if (world.Map(name) is { } m) ran += m.Actor.Pump();
            if (ran == 0) return;
        }
    }

    private static Player Online(GameWorld world, int charId, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"B{charId}", LastMap = "prt", LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100, InventorySlots = 100,
        };
        var p = new Player(client, row.AccountId, 0, row);
        p.Skills[1] = 1; // NV_BASIC 1: may ask for a trade (basic_skill_check, clif.cpp:12516-12519)
        Assert.True(world.TryAddOnline(p));
        var m = world.Map("prt")!;
        m.Actor.Post(() => m.Add(p));
        m.Actor.Pump();
        client.Clear();
        return p;
    }

    private static async Task<int> Party(GameWorld world, Player leader, params Player[] members)
    {
        var id = await world.Social.Parties.CreateAsync(leader, "Bound" + leader.CharId, 0, 0);
        Assert.True(id > 0);
        foreach (var m in members)
        {
            Assert.True(world.Social.Parties.Invite(leader, m.Character.Name));
            Assert.True(world.Social.Parties.ReplyInvite(m, id, 1));
        }
        PumpAll(world);
        return id;
    }

    private static T On<T>(MapInstance map, Func<T> job)
    {
        var result = default(T)!;
        map.Actor.Post(() => result = job());
        map.Actor.Pump();
        return result;
    }

    private static void On(MapInstance map, Action job) => On(map, () => { job(); return 0; });

    /// <summary>a asks b to trade and b accepts.</summary>
    private static void OpenTrade(MapInstance map, Player a, Player b)
    {
        a.Status.MaxWeight = b.Status.MaxWeight = 20000;
        On(map, () => Trade.Request(map, a, b.AccountId));
        On(map, () => Trade.Ack(map, b, 3));
        Assert.True(Trade.IsTrading(a) && Trade.IsTrading(b));
    }

    private static List<string> Lines(FakeClient c) =>
        c.Of<ZcNotifyPlayerchat>().Select(m => Encoding.Latin1.GetString(m.Message).TrimEnd('\0')).ToList();

    private static string Msg(GameWorld world, int id) => world.Data.Msg(id);

    // ---- party_trade_bound_cancel and the BOUND_PARTY removal -------------------------------------------

    [Fact]
    public async Task LeavingCancelsAPartyBoundTradeThenTheWithdrawDeletesThePartyBoundItems()
    {
        var world = NewWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 165001, out _);
        var b = Online(world, 165002, out var cb);
        var c = Online(world, 165003, out var cc);
        await Party(world, a, b);
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = BoundParty });
        b.Inventory.Add(new InventoryItem { Index = 1, NameId = 501, Amount = 2, Bound = BoundAccount });
        b.Inventory.Add(new InventoryItem { Index = 2, NameId = 502, Amount = 4, Bound = BoundParty });
        OpenTrade(map, b, c);
        On(map, () => Trade.AddItem(map, b, 0, 1));
        Assert.Equal(1 << BoundParty, TradeState.Of(b).BoundTrading);
        cb.Clear();
        cc.Clear();

        Assert.True(On(map, () => world.Social.Parties.Leave(b, showMessage: true)));
        // party.cpp:793 trade_tradecancel, then party_member_withdraw: the withdraw, then pc_delitem for each stack
        Assert.False(Trade.IsTrading(b) || Trade.IsTrading(c));
        Assert.Single(cc.Of<ZcCancelExchangeItem>());
        var order = cb.Sent.Select(p => p.GetType()).Where(t => t == typeof(ZcCancelExchangeItem) || t == typeof(ZcDeleteMemberFromGroup)
            || t == typeof(ZcDeleteItemFromBody)).ToList();
        Assert.Equal([typeof(ZcCancelExchangeItem), typeof(ZcDeleteMemberFromGroup), typeof(ZcDeleteItemFromBody), typeof(ZcDeleteItemFromBody)], order);
        var deleted = cb.Of<ZcDeleteItemFromBody>();
        Assert.Equal([(2, 3), (4, 4)], deleted.Select(d => ((int)d.Index, (int)d.Count)).ToList());
        Assert.All(deleted, d => Assert.Equal(1, d.DeleteType)); // reason 1
        Assert.Equal([1], b.Inventory.Select(i => i.Index).ToList()); // the account-bound potion stays
        Assert.Equal(0, b.Character.PartyId);
    }

    [Fact]
    public async Task ATradeWithoutPartyBoundItemsStaysOpenAndItsOtherItemsStayToo()
    {
        var world = NewWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 165011, out _);
        var b = Online(world, 165012, out var cb);
        var c = Online(world, 165013, out var cc);
        await Party(world, a, b);
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = BoundAccount });
        OpenTrade(map, b, c);
        On(map, () => Trade.AddItem(map, b, 0, 1));
        cc.Clear();
        Assert.True(On(map, () => world.Social.Parties.Leave(b)));
        Assert.True(Trade.IsTrading(b) && Trade.IsTrading(c));
        Assert.Empty(cc.Of<ZcCancelExchangeItem>());
        Assert.Single(b.Inventory);
    }

    [Fact]
    public async Task ExpellingCancelsTheLeadersPartyBoundTradeAndTheTargetsOnItsMapQueue()
    {
        var world = NewWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 165021, out var ca);
        var b = Online(world, 165022, out var cb);
        var c = Online(world, 165023, out var cc);
        var d = Online(world, 165024, out var cd);
        await Party(world, a, b);
        a.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 1, Bound = BoundParty });
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 502, Amount = 2, Bound = BoundParty });
        OpenTrade(map, a, c);
        On(map, () => Trade.AddItem(map, a, 0, 1));
        OpenTrade(map, b, d);
        On(map, () => Trade.AddItem(map, b, 0, 1));
        cc.Clear();
        cd.Clear();

        // called off the map actor (the API / a test): both jobs are posted to the players' map queue
        Assert.True(world.Social.Parties.Expel(a, b.AccountId, b.Character.Name));
        Assert.True(Trade.IsTrading(a) && Trade.IsTrading(b));
        PumpAll(world);
        // party.cpp:728 cancels the requesting leader's trade, party_member_withdraw (827) the expelled member's
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b) || Trade.IsTrading(c) || Trade.IsTrading(d));
        Assert.Single(cc.Of<ZcCancelExchangeItem>());
        Assert.Single(cd.Of<ZcCancelExchangeItem>());
        Assert.Empty(b.Inventory); // the expelled member loses its party-bound items
        Assert.Single(a.Inventory); // the leader stays in the party and keeps them
        Assert.Equal(0, b.Character.PartyId);
        Assert.Empty(ca.Of<ZcDeleteItemFromBody>());
    }

    [Fact]
    public async Task ScriptRemovalAndAPartyBrokenByScriptAlsoDropPartyBoundItems()
    {
        var world = NewWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 165031, out _);
        var b = Online(world, 165032, out _);
        var c = Online(world, 165033, out var cc);
        var e = Online(world, 165034, out _);
        var id = await Party(world, a, b, e);
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 1, Bound = BoundParty });
        OpenTrade(map, b, c);
        On(map, () => Trade.AddItem(map, b, 0, 1));
        cc.Clear();
        // party_delmember with an attached player: party_removemember2(sd) (party.cpp:740)
        Assert.Equal(1, On(map, () => world.Social.Parties.ScriptRemove(b, 0, 0)));
        Assert.False(Trade.IsTrading(b) || Trade.IsTrading(c));
        Assert.Single(cc.Of<ZcCancelExchangeItem>());
        Assert.Empty(b.Inventory);

        // party_destroy with the leader offline: party_member_withdraw for every online member
        e.Inventory.Add(new InventoryItem { Index = 3, NameId = 501, Amount = 5, Bound = BoundParty });
        world.RemoveOnline(a);
        world.Social.Logout(a);
        Assert.Equal(1, world.Social.Parties.Destroy(id));
        PumpAll(world);
        Assert.Empty(e.Inventory);
        Assert.Equal(0, e.Character.PartyId);
    }

    [Fact]
    public void LoggingInWithoutAPartyDeletesPartyBoundItemsBeforeTheFirstStatusCalculation()
    {
        var world = NewWorld();
        var row = new CharacterRow
        {
            CharId = 165041, AccountId = 2_165_041, Name = "Login", LastMap = "prt", LastX = 5, LastY = 5, BaseLevel = 10,
            Hp = 100, MaxHp = 100, InventorySlots = 100,
        };
        var client = new FakeClient();
        var p = new Player(client, row.AccountId, 0, row);
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 2, Bound = BoundAccount });
        p.Inventory.Add(new InventoryItem { Index = 1, NameId = 501, Amount = 3, Bound = BoundParty });
        p.Inventory.Add(new InventoryItem { Index = 2, NameId = 2301, Amount = 1, Bound = BoundParty, Equip = 0x10 }); // worn
        EnterSequence.InventoryReceived(p, world.Data);
        Assert.Equal([0], p.Inventory.Select(i => i.Index).ToList());
        var deleted = client.Of<ZcDeleteItemFromBody>();
        Assert.Equal([(3, 3), (4, 1)], deleted.Select(d => ((int)d.Index, (int)d.Count)).ToList()); // inventory order
        Assert.All(deleted, d => Assert.Equal(1, d.DeleteType));
        // the first status_calc_weight still sends the real weight afterwards
        Assert.Equal(world.Data.Items.Get(501)!.Weight * 2, p.Status.Weight);

        // with a party the items stay (intif.cpp:3492: status.party_id == 0 only)
        var row2 = new CharacterRow
        {
            CharId = 165042, AccountId = 2_165_042, Name = "Login2", LastMap = "prt", LastX = 5, LastY = 5, BaseLevel = 10,
            Hp = 100, MaxHp = 100, InventorySlots = 100, PartyId = 77,
        };
        var client2 = new FakeClient();
        var q = new Player(client2, row2.AccountId, 0, row2);
        q.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = BoundParty });
        EnterSequence.InventoryReceived(q, world.Data);
        Assert.Single(q.Inventory);
        Assert.Empty(client2.Of<ZcDeleteItemFromBody>());
    }

    // ---- MF_PARTYLOCK -----------------------------------------------------------------------------------

    [Fact]
    public async Task PartylockRefusesCreatingInvitingLeavingExpellingAndLeaderChanges()
    {
        var world = NewWorld();
        var a = Online(world, 165051, out var ca);
        var b = Online(world, 165052, out var cb);
        var c = Online(world, 165053, out var cc);
        var d = Online(world, 165054, out var cd);
        var id = await Party(world, a, b);
        world.MapFlags.Values[("prt", MapFlags.PartyLock)] = 1;
        ca.Clear();
        cb.Clear();

        // clif_parse_CreateParty2: before the basic skill check (d has no NV_BASIC)
        await world.Social.Parties.CreateFromClientAsync(d, "Locked", 0, 0);
        Assert.Equal([Msg(world, 227)], Lines(cd));
        Assert.Empty(cd.Of<ZcAckTouseskill>());
        Assert.Equal(0, d.Character.PartyId ?? 0);

        // party_invite: a member who is not the leader hears msg 282 first; the leader msg 227
        Assert.False(world.Social.Parties.Invite(b, c.Character.Name));
        Assert.Equal(["You need to be a party leader to use this command."], Lines(cb));
        Assert.False(world.Social.Parties.Invite(a, c.Character.Name));
        Assert.Equal([Msg(world, 227)], Lines(ca));
        Assert.Empty(cc.Of<ZcPartyJoinReq>());
        Assert.Empty(ca.Of<ZcPartyJoinReqAck>());

        // party_leave: the message only when the player asked
        cb.Clear();
        Assert.False(world.Social.Parties.Leave(b, showMessage: false));
        Assert.Empty(cb.Sent);
        Assert.False(world.Social.Parties.Leave(b, showMessage: true));
        Assert.Equal([Msg(world, 227)], Lines(cb));
        Assert.Equal(id, b.Character.PartyId);

        // party_removemember: msg 227 before anything else
        ca.Clear();
        Assert.False(world.Social.Parties.Expel(a, b.AccountId, b.Character.Name));
        Assert.Equal([Msg(world, 227)], Lines(ca));
        Assert.Equal(id, b.Character.PartyId);

        // party_changeleader: msg 283 for a target outside the party comes first, then 287
        ca.Clear();
        Assert.Equal(-3, world.Social.Parties.ChangeLeader(a, c));
        Assert.Equal(0, world.Social.Parties.ChangeLeader(a, b));
        Assert.Equal(["Target character must be online and in your current party.", Msg(world, 287)], Lines(ca));
        Assert.True(world.Social.Parties.IsLeader(a, id));

        // off again: everything goes through
        world.MapFlags.Values[("prt", MapFlags.PartyLock)] = 0;
        Assert.Equal(1, world.Social.Parties.ChangeLeader(a, b));
        Assert.True(world.Social.Parties.Invite(b, c.Character.Name));
        Assert.True(world.Social.Parties.Expel(b, a.AccountId, a.Character.Name));
        Assert.True(world.Social.Parties.Leave(b, showMessage: true));
    }

    [Fact]
    public async Task InviteChecksTheLeaderAndPartylockBeforeTheInstance()
    {
        var world = NewWorld(); // instance_block_invite yes
        var a = Online(world, 165061, out var ca);
        var b = Online(world, 165062, out var cb);
        var c = Online(world, 165063, out _);
        var id = await Party(world, a, b);
        Assert.True(world.Instances.Create(id, "Test Dungeon", InstanceMode.Party) > 0);
        PumpAll(world);
        ca.Clear();
        cb.Clear();

        Assert.False(world.Social.Parties.Invite(b, c.Character.Name)); // not the leader: msg 282, no MEMORIALDUNGEON
        Assert.Equal(["You need to be a party leader to use this command."], Lines(cb));
        Assert.Empty(cb.Of<ZcPartyJoinReqAck>());
        world.MapFlags.Values[("prt", MapFlags.PartyLock)] = 1;
        Assert.False(world.Social.Parties.Invite(a, c.Character.Name)); // partylock before the instance
        Assert.Equal([Msg(world, 227)], Lines(ca));
        Assert.Empty(ca.Of<ZcPartyJoinReqAck>());
        world.MapFlags.Values[("prt", MapFlags.PartyLock)] = 0;
        Assert.False(world.Social.Parties.Invite(a, c.Character.Name));
        Assert.Equal((int)PartyReply.MemorialDungeon, Assert.Single(ca.Of<ZcPartyJoinReqAck>()).Result);
    }

    [Fact]
    public async Task WithInviteRequestCheckOffPendingRequestsAndTradesRefuseTheInvite()
    {
        var world = NewWorld(new() { ["invite_request_check"] = 0, ["guild_emperium_check"] = 0, ["block_account_in_same_party"] = 1 });
        var map = world.Map("prt")!;
        var a = Online(world, 165071, out var ca);
        var b = Online(world, 165072, out _);
        var c = Online(world, 165073, out _);
        await Party(world, a);

        OpenTrade(map, b, c); // state.trading
        Assert.False(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.Equal((int)PartyReply.JoinOtherParty, Assert.Single(ca.Of<ZcPartyJoinReqAck>()).Result);
        On(map, () => Trade.Cancel(map, b));

        FamilyState.Of(b).AdoptInvite = c.AccountId; // adopt_invite
        ca.Clear();
        Assert.False(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.Equal((int)PartyReply.JoinOtherParty, Assert.Single(ca.Of<ZcPartyJoinReqAck>()).Result);
        FamilyState.Of(b).AdoptInvite = 0;

        Assert.True(world.Guilds.Create(c, "InvGuild", emperiumCheck: false)); // guild_invite > 0
        await TestWait.Until(() => (c.Character.GuildId ?? 0) != 0, between: () => PumpAll(world));
        Assert.True(world.Guilds.Invite(c, b));
        ca.Clear();
        Assert.False(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.Equal((int)PartyReply.JoinOtherParty, Assert.Single(ca.Of<ZcPartyJoinReqAck>()).Result);
        world.Guilds.ReplyInvite(b, c.Character.GuildId!.Value, 0);

        Assert.True(world.Social.Parties.Invite(a, b.Character.Name));
    }

    [Fact]
    public async Task WithInviteRequestCheckOnTheyDoNotAndADisconnectedTargetIsRejected()
    {
        var world = NewWorld(); // invite_request_check yes
        var map = world.Map("prt")!;
        var a = Online(world, 165081, out var ca);
        var b = Online(world, 165082, out _);
        var c = Online(world, 165083, out _);
        await Party(world, a);
        OpenTrade(map, b, c);
        Assert.True(world.Social.Parties.Invite(a, b.Character.Name)); // the trade does not matter
        Assert.Empty(ca.Of<ZcPartyJoinReqAck>());

        // session_isActive: map_nick2sd found a session that is no longer the account's (party.cpp:453-457)
        var d = Online(world, 165084, out _);
        var stale = new Player(new FakeClient(), d.AccountId, 0, new CharacterRow { CharId = 9, AccountId = d.AccountId, Name = "Other" });
        var byAccount = (System.Collections.Concurrent.ConcurrentDictionary<int, Player>)typeof(GameWorld)
            .GetField("_byAccount", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(world)!;
        byAccount[d.AccountId] = stale;
        ca.Clear();
        Assert.False(world.Social.Parties.Invite(a, d.Character.Name));
        var ack = Assert.Single(ca.Of<ZcPartyJoinReqAck>());
        Assert.Equal((int)PartyReply.Rejected, ack.Result);
        Assert.Equal(d.Character.Name, Encoding.Latin1.GetString(ack.CharacterName).TrimEnd('\0'));
    }

    // ---- the mail_writing busy reply ---------------------------------------------------------------------

    [Fact]
    public void ATradeRequestToAPlayerWritingMailAnswersBusyAfterNoAsk()
    {
        var world = NewWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 165091, out var ca);
        var b = Online(world, 165092, out var cb);
        MailState.Of(b).Writing = true;
        On(map, () => Trade.Request(map, a, b.AccountId));
        Assert.Equal((byte)TradeAck.Busy, Assert.Single(ca.Of<ZcAckExchangeItem2>()).Result); // TRADE_ACK_BUSY
        Assert.Empty(cb.Of<ZcReqExchangeItem2>());
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));

        // @noask is checked first (clif.cpp:12502-12506)
        b.NoAsk = true;
        ca.Clear();
        On(map, () => Trade.Request(map, a, b.AccountId));
        Assert.Empty(ca.Of<ZcAckExchangeItem2>());
        Assert.Single(ca.Of<ZcNpcChat>());
        b.NoAsk = false;

        // done writing: the request goes through
        MailState.Of(b).Writing = false;
        ca.Clear();
        On(map, () => Trade.Request(map, a, b.AccountId));
        Assert.Empty(ca.Of<ZcAckExchangeItem2>());
        Assert.Single(cb.Of<ZcReqExchangeItem2>());
    }
    // ---- trade_traderequest with invite_request_check off (live batch 38) ------------------------------------

    [Fact]
    public async Task WithInviteRequestCheckOffATradeRequestToAPlayerWithAPendingInviteFails()
    {
        var world = NewWorld(new() { ["invite_request_check"] = 0, ["guild_emperium_check"] = 0 });
        var map = world.Map("prt")!;
        var a = Online(world, 165101, out _);
        var b = Online(world, 165102, out var cb);
        var c = Online(world, 165103, out var cc);
        await Party(world, a);

        Assert.True(world.Social.Parties.Invite(a, c.Character.Name)); // party_invite > 0
        On(map, () => Trade.Request(map, b, c.AccountId));
        Assert.Equal((byte)TradeAck.Failed, Assert.Single(cb.Of<ZcAckExchangeItem2>()).Result); // TRADE_ACK_FAILED
        Assert.Empty(cc.Of<ZcReqExchangeItem2>());
        Assert.Equal(0, TradeState.Of(b).PartnerId);
        Assert.Equal(0, TradeState.Of(c).PartnerId);
        world.Social.Parties.ReplyInvite(c, a.Character.PartyId ?? 0, 0); // turned down
        cb.Clear();

        FamilyState.Of(c).AdoptInvite = a.AccountId; // adopt_invite
        cb.Clear();
        On(map, () => Trade.Request(map, b, c.AccountId));
        Assert.Equal((byte)TradeAck.Failed, Assert.Single(cb.Of<ZcAckExchangeItem2>()).Result);
        FamilyState.Of(c).AdoptInvite = 0;

        Assert.True(world.Guilds.Create(a, "TradeGuild", emperiumCheck: false)); // guild_invite > 0
        await TestWait.Until(() => (a.Character.GuildId ?? 0) != 0, between: () => PumpAll(world));
        Assert.True(world.Guilds.Invite(a, c));
        cb.Clear();
        On(map, () => Trade.Request(map, b, c.AccountId));
        Assert.Equal((byte)TradeAck.Failed, Assert.Single(cb.Of<ZcAckExchangeItem2>()).Result);
        Assert.Empty(cc.Of<ZcReqExchangeItem2>());
        world.Guilds.ReplyInvite(c, a.Character.GuildId!.Value, 0);

        cb.Clear();
        On(map, () => Trade.Request(map, b, c.AccountId)); // nothing pending: the request goes through
        Assert.Empty(cb.Of<ZcAckExchangeItem2>());
        Assert.Single(cc.Of<ZcReqExchangeItem2>());
    }

    [Fact]
    public async Task WithInviteRequestCheckOnAPendingInviteDoesNotStopATradeRequest()
    {
        var world = NewWorld(); // invite_request_check yes
        var map = world.Map("prt")!;
        var a = Online(world, 165111, out _);
        var b = Online(world, 165112, out var cb);
        var c = Online(world, 165113, out var cc);
        await Party(world, a);
        Assert.True(world.Social.Parties.Invite(a, c.Character.Name));
        On(map, () => Trade.Request(map, b, c.AccountId));
        Assert.Empty(cb.Of<ZcAckExchangeItem2>());
        Assert.Single(cc.Of<ZcReqExchangeItem2>());
    }
    [Fact]
    public void ATradeRequestWithoutTheBasicSkillFailsAfterNoAskAndMail()
    {
        var world = NewWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 165121, out var ca);
        var b = Online(world, 165122, out var cb);
        a.Skills[1] = 0;

        b.NoAsk = true; // @noask comes first (clif.cpp:12502-12506)
        On(map, () => Trade.Request(map, a, b.AccountId));
        Assert.Empty(ca.Of<ZcAckTouseskill>());
        b.NoAsk = false;

        ca.Clear();
        On(map, () => Trade.Request(map, a, b.AccountId)); // clif_skill_fail(sd, 1): USESKILL_FAIL_LEVEL, btype 0
        var fail = Assert.Single(ca.Of<ZcAckTouseskill>());
        Assert.Equal((1, 0, 0, 0), ((int)fail.SkillId, (int)fail.Btype, (int)fail.Flag, (int)fail.Cause));
        Assert.Empty(ca.Of<ZcAckExchangeItem2>());
        Assert.Empty(cb.Of<ZcReqExchangeItem2>());

        a.Skills[5018] = 1; // SU_BASIC_SKILL is enough too
        ca.Clear();
        On(map, () => Trade.Request(map, a, b.AccountId));
        Assert.Empty(ca.Of<ZcAckTouseskill>());
        Assert.Single(cb.Of<ZcReqExchangeItem2>());
    }
}
