// What was left of the guild requests after local batch 29 (local batch 30), rathena commit 1c33058:
//  - guild_trade_bound_cancel (src/map/guild.cpp:775-780) from guild_leave (1181) and guild_expulsion (1233-1235), with
//    sd->state.isBoundTrading set by trade_tradeadditem (src/map/trade.cpp:410-411) and cleared by trade_tradecancel (528)
//    and trade_tradecommit (671, 676);
//  - instance_block_invite / _leave / _expulsion / _leaderchange in guild_invite (937-939), guild_reply_invite
//    (1039-1043), guild_leave (1163-1165), guild_expulsion (1204-1206), guild_gm_change (2200-2202), and
//    guild_member_withdraw's pc_setpos_savepoint off the guild's instance map (1292-1299);
//  - @noask (clif_noask_sub, src/map/clif.cpp:12479-12488) in guild_invite (947-951), party_invite (party.cpp:421-425),
//    clif_parse_TradeRequest (clif.cpp:12502-12506), GuildRequestAlliance (14617-14621), GuildOpposition (14676-14680),
//    FriendsListAdd (15459-15463);
//  - clans in guild_invite (953-957) and clif_parse_CreateGuild (14268-14271), the target's GvG map and the pending
//    requests of guild_invite (965-981);
//  - ACMD_FUNC(changegm) (src/map/atcommand.cpp:6870-6917) and the WoE refusal of clif_parse_GuildChangeMemberPosition
//    (clif.cpp:14364-14367).
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Instances;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class GuildRemainingTests
{
    private const int BoundAccount = 1, BoundGuild = 2;

    // ---- worlds -------------------------------------------------------------------------------------

    /// <summary>Maps prt and 1@tst, instance "Test Dungeon"; battle settings from conf, or only the given ones.</summary>
    private static GameWorld InstanceWorld(Dictionary<string, int>? battle = null)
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
            foreach (var name in new[] { "prt", "1@tst", "0001#000001", "0001#000002" })
                if (world.Map(name) is { } m) ran += m.Actor.Pump();
            if (ran == 0) return;
        }
    }

    private static Player Online(GameWorld world, int charId, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"G{charId}", LastMap = "prt", LastX = 5, LastY = 5,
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

    private static async Task<int> Create(GameWorld world, Player p, string name)
    {
        Assert.True(world.Guilds.Create(p, name, emperiumCheck: false));
        await TestWait.Until(() => (p.Character.GuildId ?? 0) != 0, between: () => PumpAll(world));
        PumpAll(world);
        var id = p.Character.GuildId ?? 0;
        Assert.True(id > 0);
        return id;
    }

    private static void Join(GameWorld world, Player master, Player member, int guildId)
    {
        Assert.True(world.Guilds.Invite(master, member));
        Assert.True(world.Guilds.ReplyInvite(member, guildId, 1));
        PumpAll(world);
        Assert.Equal(guildId, member.Character.GuildId);
    }

    private static string Msg(GameWorld world, int id) => Encoding.Latin1.GetString(Encoding.Latin1.GetBytes(world.Data.Msg(id)));

    private static string Format(GameWorld world, int id, string name) =>
        Encoding.Latin1.GetString(Encoding.Latin1.GetBytes(world.Data.Messages.Format(id, name)));

    private static List<string> Lines(FakeClient c) =>
        c.Of<ZcNotifyPlayerchat>().Select(m => Encoding.Latin1.GetString(m.Message).TrimEnd('\0')).ToList();

    private static List<string> ColorLines(FakeClient c) =>
        c.Of<ZcNpcChat>().Select(m => Encoding.Latin1.GetString(m.Message).TrimEnd('\0')).ToList();

    /// <summary>a asks b to trade, b accepts, each puts in the given item (index 0 of its inventory).</summary>
    private static void OpenTrade(MapInstance map, Player a, Player b)
    {
        a.Status.MaxWeight = b.Status.MaxWeight = 20000;
        On(map, () => Trade.Request(map, a, b.AccountId));
        On(map, () => Trade.Ack(map, b, 3));
        Assert.True(Trade.IsTrading(a) && Trade.IsTrading(b));
    }

    /// <summary>Runs a job on the map's actor (trade state is the map's) and returns its answer.</summary>
    private static T On<T>(MapInstance map, Func<T> job)
    {
        var result = default(T)!;
        map.Actor.Post(() => result = job());
        map.Actor.Pump();
        return result;
    }

    private static void On(MapInstance map, Action job) => On(map, () => { job(); return 0; });

    // ---- isBoundTrading and guild_trade_bound_cancel ------------------------------------------------

    [Fact]
    public async Task EachBoundItemPutInTheTradeSetsItsBitAndOnlyTheCancellerLosesHis()
    {
        var world = InstanceWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 163001, out _);
        var b = Online(world, 163002, out _);
        var id = await Create(world, a, "BoundBits");
        Join(world, a, b, id);
        a.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = BoundGuild });
        a.Inventory.Add(new InventoryItem { Index = 1, NameId = 501, Amount = 3, Bound = BoundAccount });
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 502, Amount = 3, Bound = BoundGuild });
        OpenTrade(map, a, b);
        On(map, () => Trade.AddItem(map, a, 0, 1));
        On(map, () => Trade.AddItem(map, a, 1, 1));
        On(map, () => Trade.AddItem(map, b, 0, 1));
        Assert.Equal((1 << BoundGuild) | (1 << BoundAccount), TradeState.Of(a).BoundTrading);
        Assert.Equal(1 << BoundGuild, TradeState.Of(b).BoundTrading);
        // trade_tradecancel clears sd->state.isBoundTrading only (trade.cpp:528)
        On(map, () => Trade.Cancel(map, a));
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Equal(0, TradeState.Of(a).BoundTrading);
        Assert.Equal(1 << BoundGuild, TradeState.Of(b).BoundTrading);

        // trade_tradecommit clears both (trade.cpp:671, 676)
        OpenTrade(map, a, b);
        On(map, () => Trade.AddItem(map, a, 0, 1));
        On(map, () => Trade.Ok(map, a));
        On(map, () => Trade.Ok(map, b));
        On(map, () => Trade.Commit(map, a));
        On(map, () => Trade.Commit(map, b));
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Equal(0, TradeState.Of(a).BoundTrading);
        Assert.Equal(0, TradeState.Of(b).BoundTrading);
        Assert.Equal(1, b.Inventory.Where(i => i.NameId == 501).Sum(i => i.Amount)); // the bound potion went over
    }

    [Fact]
    public async Task LeavingCancelsATradeHoldingAGuildBoundItemButNotOtherBoundItems()
    {
        var world = InstanceWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 163011, out var ca);
        var b = Online(world, 163012, out var cb);
        var c = Online(world, 163013, out _);
        var id = await Create(world, a, "BoundLeave");
        Join(world, a, b, id);
        Join(world, a, c, id);
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = BoundAccount });
        c.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = BoundGuild });

        // an account-bound item only: the trade stays
        OpenTrade(map, b, a);
        On(map, () => Trade.AddItem(map, b, 0, 1));
        ca.Clear();
        Assert.True(On(map, () => world.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye")));
        Assert.True(Trade.IsTrading(a) && Trade.IsTrading(b));
        Assert.Empty(ca.Of<ZcCancelExchangeItem>());
        On(map, () => Trade.Cancel(map, a));
        On(map, () => Trade.Cancel(map, b));

        // a guild-bound item: trade_tradecancel for the leaver (both windows close) before the withdraw
        OpenTrade(map, c, a);
        On(map, () => Trade.AddItem(map, c, 0, 1));
        ca.Clear();
        var cc = (FakeClient)c.Client;
        cc.Clear();
        Assert.True(On(map, () => world.Guilds.Leave(c, id, c.AccountId, c.CharId, "bye")));
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(c));
        Assert.Single(ca.Of<ZcCancelExchangeItem>());
        Assert.Single(cc.Of<ZcCancelExchangeItem>());
        Assert.Equal(0, TradeState.Of(c).BoundTrading);
        PumpAll(world);
        Assert.Null(c.Character.GuildId);
        Assert.DoesNotContain(c.Inventory, i => i.Bound == BoundGuild); // guild_retrieveitembound ran after the cancel
    }

    [Fact]
    public async Task ExpellingCancelsTheTargetsTradeOnItsMapQueue()
    {
        var world = InstanceWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 163021, out var ca);
        var b = Online(world, 163022, out var cb);
        var c = Online(world, 163023, out var cc);
        var id = await Create(world, a, "BoundExp");
        Join(world, a, b, id);
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = BoundGuild });
        OpenTrade(map, b, c);
        On(map, () => Trade.AddItem(map, b, 0, 1));
        cc.Clear();
        Assert.True(world.Guilds.Expel(a, id, b.AccountId, b.CharId, "out"));
        Assert.True(Trade.IsTrading(b)); // posted to b's map queue
        PumpAll(world);
        Assert.False(Trade.IsTrading(b) || Trade.IsTrading(c));
        Assert.Single(cc.Of<ZcCancelExchangeItem>());
        Assert.Null(b.Character.GuildId);
        Assert.DoesNotContain(b.Inventory, i => i.Bound == BoundGuild);
    }

    // ---- guild instances ------------------------------------------------------------------------------

    [Fact]
    public async Task AGuildInstanceBlocksInvitesRepliesLeavingExpellingAndMasterChanges()
    {
        var world = InstanceWorld(); // conf/battle/instance.conf: all four yes
        var a = Online(world, 163031, out var ca);
        var b = Online(world, 163032, out var cb);
        var c = Online(world, 163033, out var cc);
        var id = await Create(world, a, "InstAll");
        Join(world, a, b, id);
        Assert.True(world.Guilds.Invite(a, c)); // pending before the instance
        Assert.True(world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild) > 0);
        PumpAll(world);

        // guild_reply_invite: the invite is dropped, nobody is told
        ca.Clear();
        Assert.False(world.Guilds.ReplyInvite(c, id, 1));
        Assert.Equal(0, c.GuildState.InviteGuild);
        Assert.Null(c.Character.GuildId);
        Assert.Empty(ca.Sent);
        // guild_invite: no message (the instance comes before guildlock)
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 1;
        cc.Clear();
        Assert.False(world.Guilds.Invite(a, c));
        Assert.Empty(ca.Sent);
        Assert.Empty(cc.Of<ZcReqJoinGuild>());
        // guild_leave: before guildlock too
        cb.Clear();
        Assert.False(world.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        Assert.Empty(cb.Sent);
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 0;
        // guild_expulsion
        Assert.False(world.Guilds.Expel(a, id, b.AccountId, b.CharId, "out"));
        Assert.Equal(id, b.Character.GuildId);
        // guild_gm_change, from the member window and directly
        world.Guilds.RequestMemberPositions(a, [(b.AccountId, b.CharId, 0)]);
        Assert.False(world.Guilds.GmChange(id, b.CharId));
        Assert.Equal(a.Character.Name, world.Guilds.Find(id)!.Master);
        Assert.Empty(ca.Of<ZcMsg>());
    }

    [Fact]
    public async Task WithTheBlocksOffAMemberLeavingOnTheGuildInstanceMapGoesToTheSavePoint()
    {
        var world = InstanceWorld(new()
        {
            ["instance_block_invite"] = 0, ["instance_block_leave"] = 0, ["instance_block_expulsion"] = 0,
            ["instance_block_leaderchange"] = 0, ["guild_emperium_check"] = 1, ["invite_request_check"] = 1,
        });
        var a = Online(world, 163041, out _);
        var b = Online(world, 163042, out _);
        var c = Online(world, 163043, out _);
        var d = Online(world, 163044, out _);
        var id = await Create(world, a, "InstWarp");
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild);
        Assert.True(instance > 0);
        PumpAll(world);
        Join(world, a, b, id); // the invite and the reply go through
        Join(world, a, c, id);
        Join(world, a, d, id);
        var im = world.Map("0001#000001")!;
        foreach (var p in new[] { b, c })
        {
            Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(p, instance, "Test Dungeon", -1, -1));
            PumpAll(world);
            Assert.Equal(im, p.PendingMap);
            im.Actor.Post(() => im.Add(p));
            PumpAll(world);
            Assert.Equal(im, p.Map);
        }

        Assert.True(world.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        PumpAll(world);
        Assert.Equal(world.Map("prt"), b.PendingMap); // pc_setpos_savepoint
        Assert.Equal((3, 3), (b.X, b.Y));

        Assert.True(world.Guilds.Expel(a, id, c.AccountId, c.CharId, "out"));
        PumpAll(world);
        Assert.Equal(world.Map("prt"), c.PendingMap);

        // not on the instance map: stays where it is
        Assert.True(world.Guilds.Leave(d, id, d.AccountId, d.CharId, "bye"));
        PumpAll(world);
        Assert.Equal(world.Map("prt"), d.Map);
        Assert.Equal((5, 5), (d.X, d.Y));

        // instance_block_leaderchange off: the master changes
        var e = Online(world, 163045, out _);
        Join(world, a, e, id);
        Assert.True(world.Guilds.GmChange(id, e.CharId));
        Assert.Equal(e.Character.Name, world.Guilds.Find(id)!.Master);
    }

    private static GameWorld BlocksOffWorld() => InstanceWorld(new()
    {
        ["instance_block_invite"] = 0, ["instance_block_leave"] = 0, ["instance_block_expulsion"] = 0,
        ["instance_block_leaderchange"] = 0, ["guild_emperium_check"] = 1, ["invite_request_check"] = 1,
    });

    private static void EnterInstance(GameWorld world, Player p, int instance)
    {
        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(p, instance, "Test Dungeon", -1, -1));
        PumpAll(world);
        var im = p.PendingMap!;
        im.Actor.Post(() => im.Add(p));
        PumpAll(world);
        Assert.Equal(im, p.Map);
    }

    private static int IndexOf<T>(FakeClient c, int from = 0)
    {
        lock (c.Sent) return c.Sent.FindIndex(from, x => x is T);
    }

    [Fact]
    public async Task WithTheBlocksOffTheEmblemOfAMemberLeavingTheGuildInstanceComesAfterTheWarp()
    {
        // guild_member_withdraw: pc_setpos_savepoint, then clif_name_area and clif_guild_emblem_area (guild.cpp:1292-1310);
        // off the map, AREA reaches the player alone (clif.cpp:516-519). Live batch 42 goff1.
        var world = BlocksOffWorld();
        var a = Online(world, 163061, out _);
        var b = Online(world, 163062, out var cb);
        var c = Online(world, 163063, out var cc);
        var d = Online(world, 163064, out var cd); // not in the guild, standing near the save point
        var id = await Create(world, a, "InstEmb");
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild);
        PumpAll(world);
        Join(world, a, b, id);
        Join(world, a, c, id);
        EnterInstance(world, b, instance);
        EnterInstance(world, c, instance);
        cb.Clear();
        cc.Clear();
        cd.Clear();

        Assert.True(world.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        PumpAll(world);
        // AREA around the new position too (clif.cpp:523-524)
        Assert.Contains(cd.Of<ZcChangeGuild>(), x => x.Aid == (uint)b.AccountId);
        Assert.Equal(world.Map("prt"), b.PendingMap);
        var move = IndexOf<ZcNpcackMapmove>(cb);
        Assert.True(move >= 0);
        Assert.True(IndexOf<ZcAckLeaveGuild>(cb) < move);
        Assert.True(IndexOf<ZcChangeGuild>(cb) > move); // the emblem (guild 0) only after the warp

        Assert.True(world.Guilds.Expel(a, id, c.AccountId, c.CharId, "out"));
        PumpAll(world);
        Assert.Equal(world.Map("prt"), c.PendingMap);
        move = IndexOf<ZcNpcackMapmove>(cc);
        Assert.True(move >= 0);
        Assert.True(IndexOf<ZcAckBanGuild>(cc) < move);
        Assert.True(IndexOf<ZcChangeGuild>(cc) > move);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithTheBlocksOffBreakingTheGuildDestroysTheInstanceBeforeTheResult(bool inside)
    {
        // guild_break: instance_destroy(g->instance_id) (its warp and ZC_MEMORIALDUNGEON_NOTIFY 3, instance.cpp:993-1024)
        // before intif_guild_break, whose answer is ZC_ACK_DISORGANIZE_GUILD_RESULT 0 (guild.cpp:2327-2363, 2149-2164).
        // Live batch 42 goff1 (outside) and goff2 (inside).
        var world = BlocksOffWorld();
        var a = Online(world, 163071 + (inside ? 1 : 0), out var ca);
        var id = await Create(world, a, inside ? "InstBrkIn" : "InstBrkOut");
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild);
        PumpAll(world);
        EnterInstance(world, a, instance); // the instance is busy from now on
        if (!inside)
        {
            _ = world.WarpAsync(a, "prt", 5, 5);
            PumpAll(world);
            var prt = world.Map("prt")!;
            prt.Actor.Post(() => prt.Add(a));
            PumpAll(world);
            Assert.Equal(prt, a.Map);
        }
        ca.Clear();

        Assert.True(world.Guilds.Break(a, a.GuildState.Guild!.Name));
        PumpAll(world);
        Assert.Null(world.Guilds.Find(id));
        var notify = IndexOf<ZcMemorialdungeonNotify>(ca);
        var result = IndexOf<ZcAckDisorganizeGuildResult>(ca);
        Assert.True(notify >= 0 && result > notify);
        Assert.Equal(3u, ca.Of<ZcMemorialdungeonNotify>().First().Type); // IN_DESTROY_USER_REQUEST
        if (inside)
        {
            var move = IndexOf<ZcNpcackMapmove>(ca);
            Assert.True(move >= 0 && move < notify);
            Assert.Equal(world.Map("prt"), a.PendingMap);
            // the warp's instance_delusers empties the instance: instance_startidletimer's clif_instance_status first
            // (instance.cpp:1201-1219, 466-482)
            var info = IndexOf<ZcMemorialdungeonInfo>(ca);
            Assert.True(info >= 0 && info < move);
            Assert.True(ca.Of<ZcMemorialdungeonInfo>().First().EnterLimitDate > 0);
        }
        else Assert.Empty(ca.Of<ZcMemorialdungeonInfo>()); // the idle timer already ran: nobody left inside
    }

    [Fact]
    public async Task AJoiningMemberAndEachMemberOfTheNewGuildInfoAskForTheInstanceStatus()
    {
        // guild_member_added and guild_recv_info call instance_reqinfo (guild.cpp:1147-1148, 904-905), and each
        // clif_instance_status goes to the whole guild. Live batch 42 goff1: rathena sends ZC_MEMORIALDUNGEON_INFO
        // that often when a member joins a guild with a running instance.
        var world = BlocksOffWorld();
        var a = Online(world, 163081, out var ca);
        var b = Online(world, 163082, out var cb);
        var id = await Create(world, a, "InstInfo");
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild);
        PumpAll(world);
        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(a, instance, "Test Dungeon", -1, -1)); // busy now
        PumpAll(world);
        var im = a.PendingMap!;
        im.Actor.Post(() => im.Add(a));
        PumpAll(world);
        ca.Clear();
        cb.Clear();

        Join(world, a, b, id);
        PumpAll(world);
        // member_added for b: 1; guild_recv_info for a and b: 2 (a is on the instance map, b on a plain map)
        Assert.Equal(3, ca.Of<ZcMemorialdungeonInfo>().Count());
        // b is not in the map copy's member list during guild_member_added: only the two of guild_recv_info
        Assert.Equal(2, cb.Of<ZcMemorialdungeonInfo>().Count());
    }

    [Fact]
    public async Task TheInstanceStatusOfAJoiningMemberGoesOutBetweenTheGuildPacketsOfEachMember()
    {
        // Live batch 43 (batch 42 goff1): guild_member_added's instance_reqinfo comes before guild_recv_info, which sends
        // each member its guild packets and then asks clif_instance_status for that member, to the whole guild
        // (guild.cpp:870-906, 1147-1148). So the old member a gets one ZC_MEMORIALDUNGEON_INFO before its ZC_GUILD_INFO
        // and the new member b (the second slot) gets a's one before its own ZC_GUILD_INFO.
        var world = BlocksOffWorld();
        var a = Online(world, 163091, out var ca);
        var b = Online(world, 163092, out var cb);
        var id = await Create(world, a, "InstOrder");
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild);
        PumpAll(world);
        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(a, instance, "Test Dungeon", -1, -1)); // busy now
        PumpAll(world);
        var im = a.PendingMap!;
        im.Actor.Post(() => im.Add(a));
        PumpAll(world);
        ca.Clear();
        cb.Clear();

        Join(world, a, b, id);
        PumpAll(world);
        static string Seq(FakeClient c) => string.Join(" ", c.Sent
            .Where(x => x is ZcMemorialdungeonInfo or ZcGuildInfo or ZcMembermgrInfo)
            .Select(x => x switch { ZcMemorialdungeonInfo => "I", ZcGuildInfo => "G", _ => "M" }));
        Assert.Equal("I G M I I", Seq(ca));
        Assert.Equal("I G M I", Seq(cb));
    }

    // ---- @noask --------------------------------------------------------------------------------------

    [Fact]
    public async Task NoAskTurnsDownGuildTradePartyAllianceOppositionAndFriendRequests()
    {
        var world = InstanceWorld();
        var map = world.Map("prt")!;
        var a = Online(world, 163051, out var ca);
        var b = Online(world, 163052, out var cb);
        var c = Online(world, 163053, out var cc);
        var id = await Create(world, a, "NoAskA");
        await Create(world, c, "NoAskC");
        b.NoAsk = true;
        c.NoAsk = true;
        string Rejected(int type, Player asker) => Format(world, type, asker.Character.Name);

        // guild_invite: after guildlock, before the permission check
        ca.Clear();
        cb.Clear();
        Assert.False(world.Guilds.Invite(a, b));
        Assert.Equal([Msg(world, 392)], ColorLines(ca));
        Assert.Equal([Rejected(NoAsk.Guild, a)], ColorLines(cb));
        Assert.All(ca.Of<ZcNpcChat>(), m => Assert.Equal((0xB5FFB5u, (uint)a.Id), (m.Color, m.Gid)));
        Assert.Empty(cb.Of<ZcReqJoinGuild>());
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 1;
        ca.Clear();
        Assert.False(world.Guilds.Invite(a, b));
        Assert.Equal([Msg(world, 228)], Lines(ca));
        Assert.Empty(ca.Of<ZcNpcChat>());
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 0;

        // clif_parse_TradeRequest
        ca.Clear();
        cb.Clear();
        On(map, () => Trade.Request(map, a, b.AccountId));
        Assert.Equal([Msg(world, 392)], ColorLines(ca));
        Assert.Equal([Rejected(NoAsk.Trade, a)], ColorLines(cb));
        Assert.Empty(cb.Of<ZcReqExchangeItem2>());
        Assert.Equal(0, TradeState.Of(b).PartnerId);

        // party_invite
        var pid = await world.Social.Parties.CreateAsync(a, "NoAskParty", 0, 0);
        Assert.True(pid > 0);
        PumpAll(world);
        ca.Clear();
        cb.Clear();
        Assert.False(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.Equal([Msg(world, 392)], ColorLines(ca));
        Assert.Equal([Rejected(NoAsk.Party, a)], ColorLines(cb));
        Assert.Empty(cb.Of<ZcPartyJoinReq>());

        // clif_parse_FriendsListAdd
        ca.Clear();
        cb.Clear();
        Assert.False(world.Social.Friends.Add(a, b.Character.Name));
        Assert.Equal([Msg(world, 392)], ColorLines(ca));
        Assert.Equal([Rejected(NoAsk.Friend, a)], ColorLines(cb));
        Assert.Empty(cb.Of<ZcReqAddFriends>());

        // GuildRequestAlliance / GuildOpposition: after the master and guildlock checks
        ca.Clear();
        cc.Clear();
        Assert.True(world.Guilds.HandlePacket(a, CzReqAllyGuild.PacketId,
            new CzReqAllyGuild { Aid = (uint)c.AccountId, InviterAid = (uint)a.AccountId, InviterCid = (uint)a.CharId }.Encode()));
        Assert.True(world.Guilds.HandlePacket(a, CzReqHostileGuild.PacketId, new CzReqHostileGuild { Aid = (uint)c.AccountId }.Encode()));
        Assert.Equal([Msg(world, 392), Msg(world, 392)], ColorLines(ca));
        Assert.Equal([Rejected(NoAsk.Alliance, a), Rejected(NoAsk.Opposition, a)], ColorLines(cc));
        Assert.Empty(cc.Of<ZcReqAllyGuild>());
        Assert.False(world.Guilds.CheckAlliance(id, c.Character.GuildId ?? 0, 1));
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 1;
        ca.Clear();
        cc.Clear();
        Assert.True(world.Guilds.HandlePacket(a, CzReqHostileGuild.PacketId, new CzReqHostileGuild { Aid = (uint)c.AccountId }.Encode()));
        Assert.Equal([Msg(world, 228)], Lines(ca));
        Assert.Empty(cc.Sent);
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 0;

        // off again: everything goes through
        b.NoAsk = false;
        c.NoAsk = false;
        Assert.True(world.Guilds.Invite(a, b));
        Assert.True(world.Guilds.HandlePacket(a, CzReqHostileGuild.PacketId, new CzReqHostileGuild { Aid = (uint)c.AccountId }.Encode()));
        Assert.True(world.Guilds.CheckAlliance(id, c.Character.GuildId ?? 0, 1));
    }

    // ---- clans, GvG maps, pending requests --------------------------------------------------------

    [Fact]
    public async Task AClanMemberCannotBeInvitedNorCreateAGuildByPacket()
    {
        var world = InstanceWorld();
        var a = Online(world, 163061, out var ca);
        var b = Online(world, 163062, out var cb);
        await Create(world, a, "ClanInv");
        b.Character.ClanId = 1;
        ca.Clear();
        Assert.False(world.Guilds.Invite(a, b)); // no message (TODO in rathena)
        Assert.Empty(ca.Sent);
        Assert.Empty(cb.Of<ZcReqJoinGuild>());
        Assert.Equal(0, b.GuildState.InviteGuild);
        // clif_parse_CreateGuild: after guildlock, silently
        var bytes = new CzReqMakeGuild { Gid = (uint)b.CharId, GuildName = Encoding.Latin1.GetBytes("ClanMake") }.Encode();
        cb.Clear();
        Assert.True(world.Guilds.HandlePacket(b, CzReqMakeGuild.PacketId, bytes));
        Assert.Empty(cb.Sent);
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 1;
        Assert.True(world.Guilds.HandlePacket(b, CzReqMakeGuild.PacketId, bytes));
        Assert.Equal([Msg(world, 228)], Lines(cb));
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 0;
        b.Character.ClanId = 0;
        Assert.True(world.Guilds.Invite(a, b));
    }

    [Fact]
    public async Task TheInviteRefusesATargetOnAGvgMapAndPendingRequestsWhenInviteRequestCheckIsOff()
    {
        var world = InstanceWorld(new() { ["invite_request_check"] = 0, ["guild_emperium_check"] = 1 });
        var map = world.Map("prt")!;
        var a = Online(world, 163071, out var ca);
        var b = Online(world, 163072, out _);
        var c = Online(world, 163073, out _);
        await Create(world, a, "GvgInv");

        world.MapFlags.Values[("prt", MapFlags.GvgCastle)] = 1; // map_flag_gvg2(tsd->m)
        ca.Clear();
        Assert.False(world.Guilds.Invite(a, b));
        Assert.Equal(0, Assert.Single(ca.Of<ZcAckReqJoinGuild>()).Result);
        world.MapFlags.Values[("prt", MapFlags.GvgCastle)] = 0;

        // trading (state.trading, not a pending request) and a pending party invite
        OpenTrade(map, b, c);
        ca.Clear();
        Assert.False(world.Guilds.Invite(a, b));
        Assert.Equal(0, Assert.Single(ca.Of<ZcAckReqJoinGuild>()).Result);
        On(map, () => Trade.Cancel(map, b));
        var pid = await world.Social.Parties.CreateAsync(c, "GvgInvParty", 0, 0);
        Assert.True(pid > 0);
        PumpAll(world);
        Assert.True(world.Social.Parties.Invite(c, b.Character.Name));
        ca.Clear();
        Assert.False(world.Guilds.Invite(a, b));
        Assert.Equal(0, Assert.Single(ca.Of<ZcAckReqJoinGuild>()).Result);
        world.Social.Parties.ReplyInvite(b, pid, 0); // turned down: the party invite is no longer pending
        FamilyState.Of(b).AdoptInvite = c.AccountId;
        Assert.False(world.Guilds.Invite(a, b));
        FamilyState.Of(b).AdoptInvite = 0;
        Assert.True(world.Guilds.Invite(a, b));
    }

    // ---- @changegm and the master change --------------------------------------------------------------

    [Fact]
    public async Task ChangeGmCommandAnswersEachRefusalLikeAcmdChangegm()
    {
        var world = InstanceWorld();
        var a = Online(world, 163081, out var ca);
        var b = Online(world, 163082, out var cb);
        var c = Online(world, 163083, out _);
        var id = await Create(world, a, "ChangeGm");
        Join(world, a, b, id);
        await Create(world, c, "ChangeGmC");
        var g = world.Guilds;

        Assert.Equal(1181, g.ChangeGmCommand(b, b.Character.Name)); // not the master
        var loner = Online(world, 163084, out _);
        Assert.Equal(1181, g.ChangeGmCommand(loner, b.Character.Name)); // no guild
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 1;
        Assert.Equal(1182, g.ChangeGmCommand(a, b.Character.Name));
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 0;
        world.MapFlags.Values[("prt", MapFlags.GvgCastle)] = 1;
        Assert.Equal(1182, g.ChangeGmCommand(a, null)); // the map check comes before the argument
        world.MapFlags.Values[("prt", MapFlags.GvgCastle)] = 0;
        Assert.Equal(1183, g.ChangeGmCommand(a, null));
        Assert.Equal(1184, g.ChangeGmCommand(a, "Nobody"));
        Assert.Equal(1184, g.ChangeGmCommand(a, b.Character.Name.ToLowerInvariant())); // map_nick2sd(name, false): exact
        Assert.Equal(1184, g.ChangeGmCommand(a, c.Character.Name)); // another guild

        // during WoE without guild_leaderchange_woe: MSI 2963, nothing else
        Assert.True(g.AgitStart(WoeType.SecondEdition));
        ca.Clear();
        Assert.Equal(0, g.ChangeGmCommand(a, b.Character.Name));
        Assert.Equal([2963], ca.Of<ZcMsg>().Select(m => (int)m.MsgId).ToArray());
        ca.Clear();
        g.RequestMemberPositions(a, [(b.AccountId, b.CharId, 0)]); // the member window refuses the same way
        Assert.Equal([2963], ca.Of<ZcMsg>().Select(m => (int)m.MsgId).ToArray());
        Assert.True(g.AgitEnd(WoeType.SecondEdition));

        // the change: guild_gm_changed's messages
        ca.Clear();
        cb.Clear();
        Assert.Null(g.ChangeGmCommand(a, b.Character.Name));
        Assert.Equal(b.Character.Name, g.Find(id)!.Master);
        Assert.Contains(Msg(world, 678), Lines(ca)); // You no longer are the Guild Master.
        Assert.Contains(Msg(world, 679), Lines(cb)); // You have become the Guild Master!
        Assert.True(b.GuildState.MasterFlag);
        Assert.False(a.GuildState.MasterFlag);

        // within guild_leaderchange_delay: MSI 2964
        cb.Clear();
        Assert.Equal(0, g.ChangeGmCommand(b, a.Character.Name));
        Assert.Equal([2964], cb.Of<ZcMsg>().Select(m => (int)m.MsgId).ToArray());
        Assert.Equal(b.Character.Name, g.Find(id)!.Master);
    }

    [Fact]
    public async Task ChangeGmCommandIgnoresWhatGuildGmChangeAnswers()
    {
        var world = InstanceWorld(); // instance_block_leaderchange yes
        var a = Online(world, 163091, out var ca);
        var b = Online(world, 163092, out _);
        var id = await Create(world, a, "ChangeGmInst");
        Join(world, a, b, id);
        // the master names himself: guild_gm_change has nothing to change, the command still succeeds
        Assert.Null(world.Guilds.ChangeGmCommand(a, a.Character.Name));
        Assert.Equal(a.Character.Name, world.Guilds.Find(id)!.Master);
        // a guild instance: guild_gm_change refuses, the command still succeeds
        Assert.True(world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild) > 0);
        PumpAll(world);
        ca.Clear();
        Assert.Null(world.Guilds.ChangeGmCommand(a, b.Character.Name));
        Assert.Equal(a.Character.Name, world.Guilds.Find(id)!.Master);
        Assert.Empty(ca.Sent);
    }
}
