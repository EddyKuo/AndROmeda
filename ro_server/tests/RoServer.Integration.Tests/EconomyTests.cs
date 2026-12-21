// M3-3, M3-4, M3-6 over real sockets and the test database: a hunting quest counts kills and is
// saved, the Kafra storage moves items and writes them at once, two clients trade, and a database
// failure injected with MCP fault_inject makes NPC sales and trades change nothing (db_diff empty)
// while both traders see the trade cancelled (PRD §3.2 #8, §5.8).
using System.Buffers.Binary;
using System.Text.Json;
using Dapper;
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Mcp;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class EconomyTests(ServerFixture f)
{
    private McpTools Tools(out McpEventLog log)
    {
        log = new McpEventLog(f.Server.Api.Events);
        return new McpTools(f.Server.Api, f.Server.Gm, log, new DbSnapshots(f.Db), faults: f.Store.Players.Faults);
    }

    private async Task<(TestClient Client, int CharId, Player Live)> EnterAsync(string map = "prontera", int x = 156, int y = 191, int group = 0)
    {
        var user = await f.NewAccountWithCharAsync(map, x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        return (c, cid, f.Server.World.OnlineByChar(cid)!);
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private Task<int> PotionIndexAsync(int cid) =>
        Task.FromResult(f.Server.Api.Player.GetDetail(new CallContext(Caller.System), cid).Value!.Items.First(i => i.ItemId == 501).Index);

    private async Task<long> CountAsync(string sql, object args)
    {
        await using var c = await f.Db.OpenAsync();
        return await c.ExecuteScalarAsync<long>(sql, args);
    }

    [Fact]
    public async Task QuestinfoFromOnInitShowsAnIconOnceTheConditionHolds()
    {
        // the NPC scripts' OnInit ran questinfo; find an NPC whose icon shows while a quest is in the log
        // (only NPCs whose scripts run in dev mode registered theirs)
        var world = f.Server.World;
        var rx = new System.Text.RegularExpressions.Regex(@"^achievement_condition\( isbegin_quest\((\d+)\) == 1 \);$");
        var pick = world.Npcs.All
            .Select(nd => (Npc: nd, Info: RoServer.Core.Quests.QuestInfo.Of(nd)))
            .Where(x => x.Info.Count == 1 && x.Info[0].Condition is { } c && rx.IsMatch(c)
                && RoServer.Core.Quests.QuestInfo.NpcsOn(world, x.Npc.MapName).Count == 1) // the only icon NPC on its map
            .Select(x => (x.Npc, Entry: x.Info[0], Quest: int.Parse(rx.Match(x.Info[0].Condition!).Groups[1].Value)))
            .OrderBy(x => x.Npc.Id)
            .FirstOrDefault(x => world.Data.Quests.Get(x.Quest) is not null);
        Assert.NotNull(pick.Npc);
        var cells = world.Data.Maps[pick.Npc.MapName];
        var (x, y) = Enumerable.Range(1, 5).SelectMany(d => new[] { (pick.Npc.X + d, pick.Npc.Y), (pick.Npc.X - d, pick.Npc.Y), (pick.Npc.X, pick.Npc.Y + d), (pick.Npc.X, pick.Npc.Y - d) })
            .First(p => cells.Walkable(p.Item1, p.Item2));
        var (c, cid, _) = await EnterAsync(pick.Npc.MapName, x, y);
        await using var _c = c;
        Assert.True(f.Server.Api.Quest.Set(new CallContext(Caller.System, cid), pick.Quest).Ok);
        // setquest -> pc_show_questinfo: the condition script runs and the icon comes for that NPC
        var e = ZcQuestNotifyEffect.Decode(await c.Map!.ExpectAsync(ZcQuestNotifyEffect.PacketId));
        Assert.Equal(((uint)pick.Npc.Id, pick.Entry.Icon, pick.Entry.Color), (e.NpcId, (int)e.Effect, (int)e.Color));
        // erasequest: the icon goes again (QTYPE_NONE)
        Assert.True(f.Server.Api.Quest.Erase(new CallContext(Caller.System, cid), pick.Quest).Ok);
        e = ZcQuestNotifyEffect.Decode(await c.Map.ExpectAsync(ZcQuestNotifyEffect.PacketId));
        Assert.Equal(((uint)pick.Npc.Id, RoServer.Core.Quests.QuestInfo.QTypeNone), (e.NpcId, (int)e.Effect));
    }

    [Fact]
    public async Task HuntingQuestCountsKillsAndIsSaved()
    {
        const int quest = 4276; // 10 PORING
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var ctx = new CallContext(Caller.System, cid);
        Assert.True(f.Server.Api.Quest.Set(ctx, quest).Ok);
        Assert.Equal((uint)quest, ZcAddQuestEx.Decode(await c.Map!.ExpectAsync(ZcAddQuestEx.PacketId)).QuestId);

        var map = f.Server.World.Map("prontera")!;
        var ids = f.Server.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 185, "PORING", 3)).Value!;
        foreach (var id in ids)
            await map.Actor.Ask(() => { Combat.MobDead(map, map.Units.OfType<Mob>().Single(m => m.Id == id), live); return 0; });
        var counts = new List<int>();
        while (counts.Count < 4) // 0 from setquest, then 1, 2, 3
        {
            var u = ZcUpdateMissionHuntEx.Decode(await c.Map.ExpectAsync(ZcUpdateMissionHuntEx.PacketId));
            Assert.Equal((uint)quest, u.Hunts[0].QuestId);
            counts.Add(u.Hunts[0].Count);
        }
        Assert.Equal([0, 1, 2, 3], counts);
        Assert.Equal(1, f.Server.Api.Quest.State(ctx, quest, QuestCheckType.Hunting).Value); // 3 of 10, no time limit: time 0 counts as expired in rathena

        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        Assert.Equal(3, await CountAsync("SELECT count1 FROM quest WHERE char_id = @cid AND quest_id = @quest AND state = 1", new { cid, quest }));

        // the log comes back on the next login (quest_pc_login: ZC_ALL_QUEST_LIST3)
        var loaded = new Player(new SilentClient(), live.AccountId, 0, (await f.Server.Chars.GetAsync(cid))!);
        await f.Server.Players.LoadAsync(loaded);
        var e = Assert.Single(RoServer.Core.Quests.QuestLog.Of(loaded).Entries);
        Assert.Equal((quest, 3), (e.QuestId, e.Count[0]));
    }

    [Fact]
    public async Task StorageMovesAreWrittenAtOnce()
    {
        var (c, cid, live) = await EnterAsync(group: 99);
        await using var _ = c;
        await c.SayAsync("@storage");
        var start = ZcInventoryStart.Decode(await c.Map!.ExpectAsync(ZcInventoryStart.PacketId));
        Assert.Equal(2, start.InvType);
        // conf/ro_server.json "MaxStorage": 32767 (rathena MAX_STORAGE is 600)
        Assert.Equal((0, 32767), Count(ZcNotifyStoreitemCountinfo.Decode(await c.Map.ExpectAsync(ZcNotifyStoreitemCountinfo.PacketId))));

        var index = await PotionIndexAsync(cid);
        await c.Map.SendAsync(new CzMoveItemFromBodyToStore2 { Index = (ushort)(index + 2), Amount = 3 });
        var added = ZcAddItemToStore.Decode(await c.Map.ExpectAsync(ZcAddItemToStore.PacketId));
        Assert.Equal((1, 3, 501u), ((int)added.Index, added.Amount, added.ItemId));
        // written before the client heard of it: no autosave needed
        Assert.Equal(3, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE account_id = @aid AND container = 2 AND nameid = 501", new { aid = live.AccountId }));
        Assert.Equal(2, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @cid AND container = 0 AND nameid = 501", new { cid }));

        await c.Map.SendAsync(new CzMoveItemFromStoreToBody2 { Index = 1, Amount = 1 });
        var removed = ZcDeleteItemFromStore.Decode(await c.Map.ExpectAsync(ZcDeleteItemFromStore.PacketId));
        Assert.Equal((1, 1u), ((int)removed.Index, removed.Amount));
        Assert.Equal(2, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE account_id = @aid AND container = 2", new { aid = live.AccountId }));

        await c.Map.SendAsync(new CzCloseStore());
        await c.Map.ExpectAsync(ZcCloseStore.PacketId);
    }

    private static (int, int) Count(ZcNotifyStoreitemCountinfo p) => (p.Amount, p.MaxAmount);

    [Fact]
    public async Task NpcSaleWithAFailedWriteChangesNothing()
    {
        var tools = Tools(out var log);
        using var __ = log;
        var (c, cid, _) = await EnterAsync("prontera", 73, 138);
        await using var _ = c;
        var vendor = f.Server.World.Npcs.OnMap("prontera").Single(n => n.ExName == "Vendor from Milk Ranch#p");
        Assert.True(f.Server.Api.Player.AddZeny(new CallContext(Caller.System, cid), 1000).Ok);
        var held = await f.QuietDbAsync(cid); // the database holds the 1000 zeny now
        Assert.Equal(ResultCode.Ok, (await tools.DbSnapshotAsync(McpLevel.Admin, "m33_shop")).Code);
        Assert.Equal(ResultCode.Ok, tools.FaultInject(McpLevel.Admin, "db_fail", 1).Code);
        try
        {
            await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
            await c.Map.ExpectAsync(ZcSelectDealtype.PacketId);
            await c.Map.SendAsync(new CzAckSelectDealtype { NpcId = (uint)vendor.Id, Type = 0 });
            await c.Map.ExpectAsync(ZcPcPurchaseItemlist.PacketId);
            await c.Map.SendAsync(new CzPcPurchaseItemlist { Items = [new CzPcPurchaseItemlistSub { ItemId = 519, Amount = 2 }] });
            Assert.Equal(3, ZcPcPurchaseResult.Decode(await c.Map.ExpectAsync(ZcPcPurchaseResult.PacketId)).Result); // fail
            var info = f.Server.Api.Player.Get(new CallContext(Caller.System), cid).Value!;
            Assert.Equal(1000, info.Zeny);
            Assert.Equal(0, f.Server.Api.Inventory.Count(new CallContext(Caller.System, cid), 519).Value);
            Assert.Empty(held.Own((await tools.DbDiffAsync(McpLevel.Observe, "m33_shop")).Value)); // rows of these characters only (DbDiffScope)
        }
        finally
        {
            held.Dispose(); // the saves held since QuietDbAsync go on
            tools.FaultClear(McpLevel.Admin);
            await new DbSnapshots(f.Db).DropAsync("m33_shop");
        }
    }

    [Fact]
    public async Task TwoClientsTradeAndAFailedWriteCancelsForBoth()
    {
        var tools = Tools(out var log);
        using var __ = log;
        var (a, aCid, aLive) = await EnterAsync("prontera", 156, 191);
        var (b, bCid, bLive) = await EnterAsync("prontera", 157, 191);
        await using var _a = a;
        await using var _b = b;
        Assert.True(f.Server.Api.Player.AddZeny(new CallContext(Caller.System, aCid), 500).Ok);
        // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        Assert.True(f.Server.Api.Skill.SetSkill(new CallContext(Caller.System, aCid), 1, 1).Ok);

        async Task Open()
        {
            await a.Map!.SendAsync(new CzReqExchangeItem { Aid = (uint)bLive.AccountId });
            var req = ZcReqExchangeItem2.Decode(await b.Map!.ExpectAsync(ZcReqExchangeItem2.PacketId));
            Assert.Equal((uint)aLive.AccountId, req.TargetId);
            await b.Map.SendAsync(new CzAckExchangeItem { Result = 3 });
            Assert.Equal(3, ZcAckExchangeItem2.Decode(await a.Map.ExpectAsync(ZcAckExchangeItem2.PacketId)).Result);
            Assert.Equal(3, ZcAckExchangeItem2.Decode(await b.Map.ExpectAsync(ZcAckExchangeItem2.PacketId)).Result);
            await a.Map.SendAsync(new CzAddExchangeItem { Index = (ushort)(await PotionIndexAsync(aCid) + 2), Amount = 2 });
            Assert.Equal(0, ZcAckAddExchangeItem.Decode(await a.Map.ExpectAsync(ZcAckAddExchangeItem.PacketId)).Result);
            var item = ZcAddExchangeItem3.Decode(await b.Map.ExpectAsync(ZcAddExchangeItem3.PacketId));
            Assert.Equal((501u, 2), (item.ItemId, item.Amount));
            await a.Map.SendAsync(new CzAddExchangeItem { Index = 0, Amount = 100 }); // zeny
            Assert.Equal(100, ZcAddExchangeItem3.Decode(await b.Map.ExpectAsync(ZcAddExchangeItem3.PacketId)).Amount);
            await b.Map.SendAsync(new CzAddExchangeItem { Index = (ushort)(await PotionIndexAsync(bCid) + 2), Amount = 1 });
            await a.Map.ExpectAsync(ZcAddExchangeItem3.PacketId);
            await a.Map.SendAsync(new CzConcludeExchangeItem());
            await b.Map.ExpectAsync(ZcConcludeExchangeItem.PacketId);
            await b.Map.SendAsync(new CzConcludeExchangeItem());
            await a.Map.ExpectAsync(ZcConcludeExchangeItem.PacketId);
            await a.Map.SendAsync(new CzExecExchangeItem());
            await b.Map.SendAsync(new CzExecExchangeItem());
        }

        // a trade that works: both get ZC_EXEC_EXCHANGE_ITEM and the database has it at once
        await Open();
        Assert.Equal(0, ZcExecExchangeItem.Decode(await a.Map!.ExpectAsync(ZcExecExchangeItem.PacketId)).Result);
        Assert.Equal(0, ZcExecExchangeItem.Decode(await b.Map!.ExpectAsync(ZcExecExchangeItem.PacketId)).Result);
        Assert.Equal(4, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @aCid AND container = 0 AND nameid = 501", new { aCid }));
        Assert.Equal(6, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @bCid AND container = 0 AND nameid = 501", new { bCid }));
        Assert.Equal(400, await CountAsync("SELECT zeny FROM \"char\" WHERE char_id = @aCid", new { aCid }));
        Assert.Equal(100, await CountAsync("SELECT zeny FROM \"char\" WHERE char_id = @bCid", new { bCid }));

        // the same trade with the database failing: both see the trade cancelled, nothing changed anywhere
        var held = await f.QuietDbAsync(aCid, bCid);
        Assert.Equal(ResultCode.Ok, (await tools.DbSnapshotAsync(McpLevel.Admin, "m33_trade")).Code);
        // an autosave tick between the snapshot and the diff, every time: it used to rewrite the bonus_script time left
        // (and char.last_login) of both, so the diff failed whenever the 60 s timer landed here; held, it waits
        var autosave = f.Server.Map.SaveAllAsync();
        Assert.Equal(ResultCode.Ok, tools.FaultInject(McpLevel.Admin, "db_fail", 1).Code);
        try
        {
            await Open();
            await a.Map.ExpectAsync(ZcCancelExchangeItem.PacketId);
            await b.Map.ExpectAsync(ZcCancelExchangeItem.PacketId);
            Assert.DoesNotContain(await b.Map.DrainAsync(0.3), p => Id(p) == ZcExecExchangeItem.PacketId);
            Assert.Equal(4, f.Server.Api.Inventory.Count(new CallContext(Caller.System, aCid), 501).Value);
            Assert.Equal(6, f.Server.Api.Inventory.Count(new CallContext(Caller.System, bCid), 501).Value);
            Assert.Equal((400, 100), (f.Server.Api.Player.Get(new CallContext(Caller.System), aCid).Value!.Zeny,
                f.Server.Api.Player.Get(new CallContext(Caller.System), bCid).Value!.Zeny));
            Assert.Empty(held.Own((await tools.DbDiffAsync(McpLevel.Observe, "m33_trade")).Value)); // rows of these characters only (DbDiffScope)
        }
        finally
        {
            held.Dispose(); // the saves held since QuietDbAsync go on
            tools.FaultClear(McpLevel.Admin);
            await new DbSnapshots(f.Db).DropAsync("m33_trade");
        }
        Assert.True(await autosave >= 2); // a and b, and anyone another test left online
    }

    private sealed class SilentClient : RoServer.Core.IClient
    {
        public void Send(IPacket packet) { }
        public void Disconnect() { }
    }
}
