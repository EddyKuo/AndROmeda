// M5 systems over real sockets and the test database: a kill completes an achievement (ZC_ACH_UPDATE, saved in
// `achievement`), a cash shop purchase takes the points and gives the item in one write (account_var #cashpoints),
// bank deposit and withdraw move zeny and #bankvault together, and two clan members chat (ZC_NOTIFY_CLAN_CHAT).
using System.Buffers.Binary;
using System.Text;
using Dapper;
using RoServer.Core.Battle;
using RoServer.Core.Economy;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class M5Tests(ServerFixture f)
{
    private async Task<(TestClient Client, int CharId, Player Live)> EnterAsync(string map = "prontera", int x = 156, int y = 191)
    {
        var user = await f.NewAccountWithCharAsync(map, x, y);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = f.Server.World.OnlineByChar(cid)!;
        // ZC_MAPPROPERTY_R2 is sent inside LoadEnd, just before the player is added to the map; packets sent before
        // that are dropped (clif.cpp:25792), so wait until the player is on the map.
        await TestWait.Until(() => live.OnMap);
        Assert.True(live.OnMap);
        return (c, cid, live);
    }

    /// <summary>Event subscribers that threw (M5Setup's hooks run there); each test asserts there were none.</summary>
    private List<string> WatchSubscribers()
    {
        var failures = new List<string>();
        f.Server.Api.Bus.SubscriberFailed += (e, ex) => { lock (failures) failures.Add($"{e.GetType().Name}: {ex}"); };
        return failures;
    }

    private async Task<T> ScalarAsync<T>(string sql, object args)
    {
        await using var c = await f.Db.OpenAsync();
        return (await c.ExecuteScalarAsync<T>(sql, args))!;
    }

    [Fact]
    public async Task KillCompletesAnAchievementAndItIsSaved()
    {
        var failures = WatchSubscribers();
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var ctx = new CallContext(Caller.System, cid);
        // The login check (OnLoaded) completes a few achievements of a new character (240000 " true ") and ends with
        // ZC_ALL_ACH_LIST. Like rathena's intif_parse_achievements it runs before CZ_NOTIFY_ACTORINIT, so EnterMapAsync
        // has already read the packet (it waits for ZC_NPCACK_MAPMOVE, which comes first, then later packets).
        var list = c.Map!.Received.Single(r => BinaryPrimitives.ReadUInt16LittleEndian(r) == ZcAllAchList.PacketId);
        var before = (int)ZcAllAchList.Decode(list).TotalPoints;
        Assert.Equal(before, f.Server.Api.Achievement.Get(ctx, cid).Value!.TotalScore);
        var map = f.Server.World.Map("prontera")!;
        var id = f.Server.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 185, "XM_CELINE_KIMI")).Value!.Single();
        await map.Actor.Ask(() => { Combat.MobDead(map, map.Units.OfType<Mob>().Single(m => m.Id == id), live); return 0; });

        Assert.Empty(failures);
        // 128000 completes; with 240000 (" true ", at login) that makes 20 points = achievement level 1 (18 points), so
        // AG_GOAL_ACHIEVE completes 240001 in the same call (achievement_level) before 128000's update goes out.
        var done = new Dictionary<uint, AchListInfo>();
        uint total = 0;
        while (!done.ContainsKey(128000) || !done.ContainsKey(240001))
        {
            var update = ZcAchUpdate.Decode(await c.Map!.ExpectAsync(ZcAchUpdate.PacketId));
            if (update.Ach.Completed == 1) done[update.Ach.AchId] = update.Ach; // achievement_add sends one first
            total = Math.Max(total, update.TotalPoints);
        }
        Assert.Equal(1u, done[128000].Objective[0].Value);
        Assert.Equal((uint)(before + 20), total);

        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        Assert.True(await ScalarAsync<bool>("SELECT completed IS NOT NULL FROM achievement WHERE char_id = @cid AND id = 128000", new { cid }));
        Assert.Equal(1, await ScalarAsync<int>("SELECT count1 FROM achievement WHERE char_id = @cid AND id = 128001", new { cid }));
    }

    // data/import/db/item_cash.yml: rathena's own list is empty
    [Fact]
    public void TheShippedCashShopFillsEveryTabWithItemsThatExist()
    {
        var data = f.Server.World.Data;
        var warnings = new List<string>();
        var shop = CashShopDb.Load(data.Paths!, data.Items, warnings.Add);
        Assert.Empty(warnings);
        Assert.Equal(Enumerable.Range(0, (int)CashShopTab.Sale).Select(t => (CashShopTab)t), shop.Tabs.Select(t => t.Tab));
        Assert.True(shop.Tabs.Sum(t => t.Items.Count) > 2300);
    }

    [Fact]
    public async Task EveryRentalBoxOfTheCashShopOpens()
    {
        var (c, cid, _) = await EnterAsync();
        await using var close = c;
        var ctx = new CallContext(Caller.System, cid);
        var data = f.Server.World.Data;
        await f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, "@blvl 200");
        var closed = new List<string>();
        foreach (var (box, _) in CashShopDb.Load(data.Paths!, data.Items).Tabs.Single(t => t.Tab == CashShopTab.Rental).Items)
        {
            await f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, "@clearitem");
            await f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, $"@item {box}");
            var index = f.Server.Api.Player.GetDetail(ctx, cid).Value!.Items.Single(i => i.ItemId == box).Index;
            var got = false;
            for (var i = 0; i < 60 && !got; i++)
            {
                if (i % 5 == 0) await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid }); // again: item_use_interval refuses quick uses
                await Task.Delay(50);
                var items = f.Server.Api.Player.GetDetail(ctx, cid).Value!.Items;
                got = items.Count > 0 && items.All(x => x.ItemId != box);
            }
            if (!got) closed.Add(data.Items.Get(box)!.AegisName);
        }
        Assert.Empty(closed);
    }

    [Fact]
    public async Task TheReinsOfMountStayAndMountAndDismount()
    {
        const int reins = 12622; // Boarding_Halter: Flags.NoConsume, "setmounting();"
        var (c, cid, live) = await EnterAsync();
        await using var close = c;
        var ctx = new CallContext(Caller.System, cid);
        Task Gm(string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, command);
        bool Mounted() => f.Server.Api.Unit.Options(ctx).Value!.Mounting;
        int Index(int id) => f.Server.Api.Player.GetDetail(ctx, cid).Value!.Items.Single(i => i.ItemId == id).Index;
        async Task<bool> Use(int id, Func<bool> done)
        {
            await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(Index(id) + 2), Aid = c.Aid });
            for (var i = 0; i < 20 && !done(); i++) await Task.Delay(50);
            await Task.Delay(150); // item_use_interval
            return done();
        }
        // Delay: 3 seconds, kept as SC_ALL_RIDING_REUSE_LIMIT (pc_itemcd_check, pc.cpp:14773-14783)
        var reuse = f.Server.World.Data.StatusChanges.IdOf("SC_ALL_RIDING_REUSE_LIMIT");
        async Task ReinsReady()
        {
            for (var i = 0; i < 100 && live.Sc.Has(reuse); i++) await Task.Delay(50);
            Assert.False(live.Sc.Has(reuse));
        }
        await Gm($"@item {reins}");
        Assert.Equal(Core.Status.Sc.AllRiding, f.Server.World.Data.StatusChanges.IdOf("SC_ALL_RIDING"));
        var onFoot = live.Status.Speed;
        Assert.True(await Use(reins, Mounted));
        Assert.Equal(onFoot * 75 / 100, live.Status.Speed); // rental_mount_speed_boost 25
        Assert.Equal(1, f.Server.Api.Player.GetDetail(ctx, cid).Value!.Items.Single(i => i.ItemId == reins).Amount);
        Assert.True(live.Sc.Has(reuse));
        await ReinsReady();
        Assert.True(await Use(reins, () => !Mounted()));
        Assert.Equal(onFoot, live.Status.Speed);
        Index(reins); // still there

        await ReinsReady();
        live.SkillState.Sitting = true; // pc_useitem: not while sitting
        Assert.False(await Use(reins, Mounted));
        live.SkillState.Sitting = false;

        // an item whose skill takes it (12887 Infinite Flywing, itemskill AL_TELEPORT): never taken either
        await Gm("@item 12887");
        var from = (live.X, live.Y);
        await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(Index(12887) + 2), Aid = c.Aid });
        var run = ZcAutorunSkill.Decode(await c.Map.ExpectAsync(ZcAutorunSkill.PacketId)); // the client casts it at once
        await c.Map.SendAsync(new CzUseSkill2 { SkillId = run.SkillId, SkillLv = run.SkillLv, TargetId = c.Aid });
        for (var i = 0; i < 60 && (live.X, live.Y) == from; i++) await Task.Delay(50);
        Assert.NotEqual(from, (live.X, live.Y));
        Index(12887);

        live.Character.Option |= 0x00200000; // OPTION_WUGRIDER: 15 + 5 * RA_WUGRIDER
        Assert.Equal(onFoot * 85 / 100, f.Server.World.Data.Status.Calc(live).Speed);
        live.Character.Option &= ~0x00200000;

        live.Character.Option |= 0x20; // OPTION_RIDING: no second mount
        Assert.False(f.Server.Api.Skill.SetMounting(ctx).Value);
        Assert.False(Mounted());
    }

    // R7 mount fix: pc_useitem refuses a delayed-consume item (a scroll, an itemskill item) on the rental mount, the Reins
    // of Mount excepted (rathena pc.cpp:6492-6504), so its skill never reaches skill_isNotOk's SC_ALL_RIDING check.
    [Fact]
    public async Task AnItemSkillIsNotUsedOnTheRentalMount()
    {
        const int reins = 12622, flywing = 12887; // Infinite Flywing: itemskill AL_TELEPORT, DelayConsume
        var (c, cid, live) = await EnterAsync();
        await using var close = c;
        var ctx = new CallContext(Caller.System, cid);
        Task Gm(string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, command);
        int Index(int id) => f.Server.Api.Player.GetDetail(ctx, cid).Value!.Items.Single(i => i.ItemId == id).Index;
        await Gm($"@item {reins}");
        await Gm($"@item {flywing}");
        Assert.True(f.Server.Api.Skill.SetMounting(ctx).Value);
        await TestWait.Until(() => live.Sc.Has(Core.Status.Sc.AllRiding));
        await Task.Delay(150); // item_use_interval
        await c.Map!.DrainAsync(0.1);
        await c.Map.SendAsync(new CzUseItem2 { Index = (ushort)(Index(flywing) + 2), Aid = c.Aid });
        var got = await c.Map.DrainAsync(0.5);
        Assert.DoesNotContain(got, b => BitConverter.ToUInt16(b, 0) == ZcAutorunSkill.PacketId);
        Assert.Equal(0, live.SkillState.ItemId);
    }

    [Fact]
    public async Task CashShopPurchaseIsOneWrite()
    {
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var ctx = new CallContext(Caller.System, cid);
        var potion = f.Server.World.Data.Items.Get("Red_Potion")!.Id;
        f.Server.World.Data.CashShop.Put(CashShopTab.Scrolls, potion, 15);
        Assert.Equal(new CashPoints(100, 0), f.Server.Api.Economy.AddPoints(ctx, 100, 0).Value);

        await c.Map!.SendAsync(new CzSeCashshopOpen2 { Tab = 0 });
        var open = ZcSeCashshopOpen.Decode(await c.Map.ExpectAsync(ZcSeCashshopOpen.PacketId));
        Assert.Equal(100u, open.CashPoints);
        await c.Map.SendAsync(new CzReqSchedulerCashitem());
        ZcAckSchedulerCashitem list; // one packet a tab
        do list = ZcAckSchedulerCashitem.Decode(await c.Map.ExpectAsync(ZcAckSchedulerCashitem.PacketId));
        while (list.TabNum != (short)CashShopTab.Scrolls);
        Assert.Contains(list.Items, i => i.ItemId == (uint)potion);

        await c.Map.SendAsync(new CzSePcBuyCashitemList
        {
            Count = 1, KafraPoints = 0, Items = [new CashshopBuyItem { ItemId = (uint)potion, Amount = 4, Tab = (ushort)CashShopTab.Scrolls }],
        });
        var result = ZcSePcBuyCashitemResult.Decode(await c.Map.ExpectAsync(ZcSePcBuyCashitemResult.PacketId));
        Assert.Equal((0, (uint)potion, 40u), ((int)result.Result, result.ItemId, result.CashPoints));

        // written at once, before any save: points and the potions
        Assert.Equal(40L, await ScalarAsync<long>("SELECT num_value FROM account_var WHERE account_id = @aid AND key = '#cashpoints'", new { aid = live.AccountId }));
        Assert.True(await ScalarAsync<long>("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @cid AND nameid = @potion", new { cid, potion }) >= 4);

        // not enough points: nothing changes
        await c.Map.SendAsync(new CzSePcBuyCashitemList
        {
            Count = 1, KafraPoints = 0, Items = [new CashshopBuyItem { ItemId = (uint)potion, Amount = 3, Tab = (ushort)CashShopTab.Scrolls }],
        });
        var refused = ZcSePcBuyCashitemResult.Decode(await c.Map.ExpectAsync(ZcSePcBuyCashitemResult.PacketId));
        Assert.Equal((ushort)CashShopResult.ShortageCash, refused.Result);
        Assert.Equal(40u, refused.CashPoints);
    }

    [Fact]
    public async Task BankDepositAndWithdraw()
    {
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var ctx = new CallContext(Caller.System, cid);
        var start = f.Server.Api.Player.AddZeny(ctx, 10_000).Value;
        var aid = (uint)live.AccountId;

        await c.Map!.SendAsync(new CzReqOpenBanking { Aid = aid });
        await c.Map.ExpectAsync(ZcAckOpenBanking.PacketId);
        await c.Map.SendAsync(new CzReqBankingDeposit { Aid = aid, Zeny = 4_000 });
        var dep = ZcAckBankingDeposit.Decode(await c.Map.ExpectAsync(ZcAckBankingDeposit.PacketId));
        Assert.Equal((0, 4_000L, start - 4_000), ((int)dep.Reason, dep.Money, dep.Zeny));
        Assert.Equal(4_000L, await ScalarAsync<long>("SELECT num_value FROM account_var WHERE account_id = @a AND key = '#bankvault'", new { a = live.AccountId }));
        Assert.Equal(start - 4_000, await ScalarAsync<int>("SELECT zeny FROM \"char\" WHERE char_id = @cid", new { cid }));

        await c.Map.SendAsync(new CzReqBankingWithdraw { Aid = aid, Zeny = 5_000 });
        var tooMuch = ZcAckBankingWithdraw.Decode(await c.Map.ExpectAsync(ZcAckBankingWithdraw.PacketId));
        Assert.Equal((short)BankWithdrawAck.NoMoney, tooMuch.Reason);
        await c.Map.SendAsync(new CzReqBankingWithdraw { Aid = aid, Zeny = 1_500 });
        var wd = ZcAckBankingWithdraw.Decode(await c.Map.ExpectAsync(ZcAckBankingWithdraw.PacketId));
        Assert.Equal((0, 2_500L, start - 2_500), ((int)wd.Reason, wd.Money, wd.Zeny));
        Assert.Equal(2_500L, await ScalarAsync<long>("SELECT num_value FROM account_var WHERE account_id = @a AND key = '#bankvault'", new { a = live.AccountId }));

        await c.Map.SendAsync(new CzReqBankingCheck { Aid = aid });
        Assert.Equal(2_500L, ZcBankingCheck.Decode(await c.Map.ExpectAsync(ZcBankingCheck.PacketId)).Money);
        await c.Map.SendAsync(new CzReqCloseBanking { Aid = aid });
        await c.Map.ExpectAsync(ZcAckCloseBanking.PacketId);
    }

    [Fact]
    public async Task AClanMemberLoggingOutOfTheInstanceSendsTheOnlineCountBeforeTheInstanceStatus()
    {
        // map_quit: clan_member_left (map.cpp:2259-2260) before instance_delusers (2313-2314). The last member leaving
        // the instance starts the idle timer and the clan gets the status after the online count (live batch 43, coff)
        var (a, aCid, _) = await EnterAsync(x: 155);
        await using var _a = a;
        var (b, bCid, _) = await EnterAsync(x: 158);
        Assert.True(f.Server.Api.Clan.Join(new CallContext(Caller.System, aCid), 1).Ok);
        Assert.True(f.Server.Api.Clan.Join(new CallContext(Caller.System, bCid), 1).Ok);
        await a.Map!.ExpectAsync(ZcNotifyClanConnectinfo.PacketId);
        var ctx = new CallContext(Caller.System, bCid);
        var created = f.Server.Api.Instance.Create(ctx, "Endless Tower", InstanceMode.Clan, 0);
        Assert.True(created.Ok, created.Code.ToString());
        Assert.Equal(InstanceEnterResult.Ok, f.Server.Api.Instance.Enter(ctx, "Endless Tower", -1, -1, created.Value).Value);
        await b.Map!.ExpectAsync(ZcNpcackMapmove.PacketId);
        await b.Map.SendAsync(new CzNotifyActorinit());
        await b.Map.DrainAsync(0.5);
        await a.Map.DrainAsync(0.5);

        await b.DisposeAsync();
        var got = (await a.Map.DrainAsync(1.5)).Select(x => BitConverter.ToUInt16(x, 0))
            .Where(id => id is ZcNotifyClanConnectinfo.PacketId or ZcMemorialdungeonInfo.PacketId).ToList();
        Assert.Equal([ZcNotifyClanConnectinfo.PacketId, ZcMemorialdungeonInfo.PacketId], got);
        f.Server.Api.Instance.Destroy(new CallContext(Caller.System, aCid), created.Value);
        Assert.True(f.Server.Api.Clan.Leave(new CallContext(Caller.System, aCid)).Ok);
    }

    [Fact]
    public async Task ClanJoinAndChat()
    {
        var (a, aCid, _) = await EnterAsync();
        await using var _a = a;
        var (b, bCid, _) = await EnterAsync(x: 157);
        await using var _b = b;
        Assert.NotNull(f.Server.World.Clans.Search(1)); // seeded by migration 0008
        Assert.True(f.Server.Api.Clan.Join(new CallContext(Caller.System, aCid), 1).Ok);
        Assert.True(f.Server.Api.Clan.Join(new CallContext(Caller.System, bCid), 1).Ok);
        var info = ZcClaninfo.Decode(await a.Map!.ExpectAsync(ZcClaninfo.PacketId));
        Assert.Equal("Swordman Clan", Encoding.Latin1.GetString(info.ClanName).TrimEnd('\0'));
        Assert.Equal("prontera.gat", Encoding.Latin1.GetString(info.Map).TrimEnd('\0'));
        await b.Map!.ExpectAsync(ZcNotifyClanConnectinfo.PacketId);

        await a.Map.SendAsync(new CzClanChat { Message = TestClient.Str($"{a.Name} : hello clan\0") });
        var chat = ZcNotifyClanChat.Decode(await b.Map.ExpectAsync(ZcNotifyClanChat.PacketId));
        Assert.Equal($"{a.Name} : hello clan", Encoding.Latin1.GetString(chat.Message).TrimEnd('\0'));

        Assert.True(await f.Server.Map.SaveAllAsync() >= 2);
        Assert.Equal(1, await ScalarAsync<int>("SELECT clan_id FROM \"char\" WHERE char_id = @cid", new { cid = aCid }));
        Assert.True(f.Server.Api.Clan.Leave(new CallContext(Caller.System, bCid)).Ok);
        await b.Map.ExpectAsync(ZcAckClanLeave.PacketId);
    }
}
