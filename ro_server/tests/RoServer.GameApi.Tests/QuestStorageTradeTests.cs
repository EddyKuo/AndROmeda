// M3-3, M3-4, M3-6: the Quest and Storage groups, trading on one map and the economy commit
// (a failed database write changes nothing and tells both traders the trade was cancelled).
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

/// <summary>An economy store that records what it was asked to write, or throws.</summary>
public sealed class FakeEconomy : IEconomyStore
{
    public bool Fail { get; set; }
    public List<int[]> Commits { get; } = [];

    public void Commit(IReadOnlyList<Player> players)
    {
        if (Fail) throw new InvalidOperationException("injected database failure");
        Commits.Add(players.Select(p => p.CharId).ToArray());
    }
}

public sealed class QuestApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private const int PoringQuest = 4276; // "Ninja training-Exercise2": 10 PORING
    private const int TimedQuest = 2069;  // TimeLimit +5mn, no targets

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }

    [Fact]
    public void QuestDbIsLoaded()
    {
        var q = _w.World.Data.Quests.Get(PoringQuest)!;
        Assert.Equal("Ninja training-Exercise2", q.Title);
        var o = Assert.Single(q.Objectives);
        Assert.Equal((1002, 10), (o.MobId, o.Count));
        Assert.Equal(300, _w.World.Data.Quests.Get(TimedQuest)!.Time);
        Assert.True(_w.World.Data.Quests.Count > 4000);
    }

    [Fact]
    public void SetCheckCompleteEraseAndChange()
    {
        var p = _w.AddPlayer("Quest1");
        var ctx = TestWorld.Npc(p);
        var quest = _w.Api.Quest;
        Assert.Equal(-1, quest.State(ctx, PoringQuest, QuestCheckType.HaveQuest).Value);
        Assert.Equal(ResultCode.Ok, quest.Set(ctx, PoringQuest).Code);
        Assert.Equal(ResultCode.Unavailable, quest.Set(ctx, PoringQuest).Code);
        Assert.Equal(ResultCode.NotFound, quest.Set(ctx, 99_999_999).Code);
        Assert.Equal(1, quest.State(ctx, PoringQuest, QuestCheckType.HaveQuest).Value);
        // rathena quest_check: a quest without a time limit has time 0, which is "< now", so HUNTING answers 1 (and PLAYTIME 2)
        Assert.Equal(1, quest.State(ctx, PoringQuest, QuestCheckType.Hunting).Value);
        Assert.Equal(2, quest.State(ctx, PoringQuest, QuestCheckType.PlayTime).Value);
        Assert.Contains(Sent(p), x => x is ZcAddQuestEx { QuestId: PoringQuest, HuntCount: 1 });
        Assert.Contains(Sent(p), x => x is ZcUpdateMissionHuntEx { HuntCount: 1 });

        Assert.Equal(ResultCode.Ok, quest.Change(ctx, PoringQuest, TimedQuest).Code);
        Assert.Equal(-1, quest.State(ctx, PoringQuest, QuestCheckType.HaveQuest).Value);
        Assert.Contains(Sent(p), x => x is ZcDelQuest { QuestId: PoringQuest });
        var entry = Assert.Single(quest.Get(ctx, p.CharId).Value!);
        Assert.Equal((TimedQuest, QuestStateValue.Active), (entry.QuestId, entry.State));
        Assert.InRange(entry.Time - DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 290, 310);
        Assert.Equal(0, quest.State(ctx, TimedQuest, QuestCheckType.PlayTime).Value);

        Assert.Equal(ResultCode.Ok, quest.Complete(ctx, TimedQuest).Code);
        Assert.Equal(ResultCode.NotFound, quest.Complete(ctx, TimedQuest).Code); // only quests not yet complete
        Assert.Equal(2, quest.State(ctx, TimedQuest, QuestCheckType.HaveQuest).Value);
        Assert.Equal(1, quest.State(ctx, TimedQuest, QuestCheckType.PlayTime).Value);
        Assert.Equal(ResultCode.Ok, quest.Erase(ctx, TimedQuest).Code);
        Assert.Equal(ResultCode.NotFound, quest.Erase(ctx, TimedQuest).Code);
        Assert.Empty(quest.Get(ctx, p.CharId).Value!);
    }

    [Fact]
    public void PermissionsAndSubject()
    {
        var p = _w.AddPlayer("Quest2");
        var observer = new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Quest.Set(observer, PoringQuest).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Storage.Open(observer).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.Hide(observer).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Quest.State(observer, PoringQuest, QuestCheckType.HaveQuest).Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Quest.Set(TestWorld.Npc(p) with { Subject = 0 }, PoringQuest).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Quest.State(observer, PoringQuest, (QuestCheckType)7).Code);
    }

    [Fact]
    public void KillingTargetsCountsAndCompletesTheHunt()
    {
        var p = _w.AddPlayer("Quest3", "prontera", 156, 191);
        var ctx = TestWorld.Npc(p);
        var map = _w.World.Map("prontera")!;
        Assert.True(_w.Api.Quest.Set(ctx, PoringQuest).Ok);
        var ids = _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 180, "PORING", 10)).Value!;
        var other = _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 180, "LUNATIC")).Value!;
        foreach (var id in ids.Concat(other))
            OnMap.Run(map, () =>
            {
                Core.Battle.Combat.MobDead(map, map.Units.OfType<Mob>().Single(m => m.Id == id), p);
                return 0;
            });
        var e = Assert.Single(_w.Api.Quest.Get(ctx, p.CharId).Value!);
        Assert.Equal(10, e.Counts[0]);
        Assert.Equal(2, _w.Api.Quest.State(ctx, PoringQuest, QuestCheckType.Hunting).Value);
        var updates = Sent(p).OfType<ZcUpdateMissionHuntEx>().Select(u => (int)u.Hunts[0].Count).ToList();
        Assert.Equal(Enumerable.Range(0, 11), updates); // 0 from quest_add, then one per kill; the Lunatic does not count
    }

    [Fact]
    public void AQuestDropGoesToTheHunterWithTheKill()
    {
        // quest.cpp quest_update_objective: the quest's Drops (db/re/quest_db.yml 7578 Rampaging Box: E_ANGRY_MIMIC ->
        // Bradium_Box, Rate 10000) go straight to the inventory; the hunt target counts too
        var p = _w.AddPlayer("Quest4", "prontera", 156, 191);
        var ctx = TestWorld.Npc(p);
        var map = _w.World.Map("prontera")!;
        Assert.True(_w.Api.Quest.Set(ctx, 7578).Ok);
        var id = Assert.Single(_w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 180, "E_ANGRY_MIMIC")).Value!);
        OnMap.Run(map, () =>
        {
            Core.Battle.Combat.MobDead(map, map.Units.OfType<Mob>().Single(m => m.Id == id), p);
            return 0;
        });
        Assert.Equal(1, p.Inventory.Where(i => i.NameId == 6392).Sum(i => i.Amount)); // Bradium_Box
        Assert.Equal(2, _w.Api.Quest.State(ctx, 7578, QuestCheckType.Hunting).Value);
    }

    [Fact]
    public void QuestListPacketLayout()
    {
        var p = _w.AddPlayer("Quest4");
        Assert.True(_w.Api.Quest.Set(TestWorld.Npc(p), PoringQuest).Ok);
        var list = QuestPort.SendList(p, _w.World.Data);
        Assert.Equal(1, list.Num);
        var hunt = Assert.Single(Assert.Single(list.Quests).Hunts);
        Assert.Equal((uint)PoringQuest * 1000, hunt.HuntIdent);
        // The typed list (gen_packets.py `list STRUCT FIELD`, M0-1) writes what the byte-by-byte writer did,
        // clif_quest_send_list (clif.cpp:17880-17960): 8-byte header, then the quest at offset 8.
        var bytes = list.Encode();
        Assert.Equal(8 + 15 + 44, bytes.Length); // header + quest + one 44-byte objective
        Assert.Equal(bytes.Length, BitConverter.ToUInt16(bytes, 2));
        Assert.Equal(1, BitConverter.ToInt32(bytes, 4)); // num
        var b = bytes[8..];
        Assert.Equal(PoringQuest, BitConverter.ToInt32(b, 0));
        Assert.Equal(1, b[4]); // active
        Assert.Equal(1, BitConverter.ToInt16(b, 13)); // objectives
        Assert.Equal(PoringQuest * 1000, BitConverter.ToInt32(b, 15)); // hunt id
        Assert.Equal(1002, BitConverter.ToInt32(b, 23)); // mob id
        Assert.Equal(10, BitConverter.ToInt16(b, 33)); // total
        Assert.Equal(0, b[15 + 44 - 1]); // the 24-byte name keeps its NUL
        var back = ZcAllQuestList3.Decode(bytes);
        Assert.Equal(bytes, back.Encode());
    }
}

/// <summary>
/// Adds a quest to the QuestDb every TestWorld shares (Shared.Data): a Dictionary written while another test class reads
/// it at the same time can throw or read garbage, so this runs in the collection that runs alone (SharedDataWriters).
/// </summary>
[Collection(SharedDataWriters.Name)]
public sealed class SharedQuestDbWriterTests
{
    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }

    [Fact]
    public void ALongObjectiveNameIsCutToNameLengthAndEncodes()
    {
        using var w = new TestWorld();
        // an objective without a monster shows clif_quest_string ("map, race, size, element"), longer than NAME_LENGTH
        const int LongQuest = 99_000_001;
        var q = new QuestData { Id = LongQuest, Title = "long objective name" };
        q.Objectives.Add(new QuestObjective { Index = 0, Count = 5, Race = 1, Size = 1, Element = 1, Map = "prontera", MapName = "prontera" });
        Shared.Data.Quests.Add(q);
        var p = w.AddPlayer("Quest" + Guid.NewGuid().ToString("N")[..6]);
        var name = QuestPort.QuestString(q.Objectives[0], Shared.Data);
        Assert.True(System.Text.Encoding.Latin1.GetByteCount(name) > 23, name);
        Assert.Equal(ResultCode.Ok, w.Api.Quest.Set(TestWorld.Npc(p), LongQuest).Code);
        var add = Sent(p).OfType<ZcAddQuestEx>().Single(x => x.QuestId == LongQuest);
        var hunt = ZcAddQuestEx.Decode(add.Encode()).Hunts[0]; // safestrncpy(mob_name, NAME_LENGTH): 23 bytes and the NUL
        Assert.Equal(name[..23], System.Text.Encoding.Latin1.GetString(hunt.MobName).TrimEnd('\0'));
    }
}

public sealed class StorageApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int RedPotion = 501, Knife = 1201;

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }

    private static string Inv(Player p) => string.Join(",", p.Inventory.OrderBy(i => i.Index).Select(i => $"{i.NameId}x{i.Amount}"));
    private static string Store(Player p) => string.Join(",", StorageState.Of(p).Items.OrderBy(i => i.Index).Select(i => $"{i.NameId}x{i.Amount}"));

    [Fact]
    public void OpenMoveAndClose()
    {
        var p = _w.AddPlayer("Store1");
        var ctx = TestWorld.Npc(p);
        var map = _w.World.Map("prontera")!;
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(RedPotion, 10)).Ok);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(Knife, 1)).Ok);
        Assert.Equal(ResultCode.Ok, _w.Api.Storage.Open(ctx).Code);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Storage.Open(ctx).Code);
        Assert.Contains(Sent(p), x => x is ZcInventoryStart { InvType: 2 });
        Assert.Contains(Sent(p), x => x is ZcNotifyStoreitemCountinfo { Amount: 0, MaxAmount: 600 });

        var potion = p.Inventory.Single(i => i.NameId == RedPotion);
        OnMap.Run(map, () => { Storage.Add(map, p, potion.Index + 2, 4); return 0; });
        OnMap.Run(map, () => { Storage.Add(map, p, potion.Index + 2, 1); return 0; }); // stacks
        Assert.Equal("501x5", Store(p));
        Assert.Equal("501x5,1201x1", Inv(p));
        Assert.Contains(Sent(p), x => x is ZcAddItemToStore { Index: 1, Amount: 4, ItemId: RedPotion });

        OnMap.Run(map, () => { Storage.Get(map, p, 1, 2); return 0; });
        Assert.Equal("501x3", Store(p));
        Assert.Contains(Sent(p), x => x is ZcDeleteItemFromStore { Index: 1, Amount: 2 });
        OnMap.Run(map, () => { Storage.Get(map, p, 1, 99); return 0; }); // more than stored: ignored
        Assert.Equal("501x3", Store(p));

        OnMap.Run(map, () => { Storage.Close(p); return 0; });
        Assert.Contains(Sent(p), x => x is ZcCloseStore);
        OnMap.Run(map, () => { Storage.Get(map, p, 1, 1); return 0; }); // closed: nothing happens
        Assert.Equal("501x3", Store(p));
        Assert.Equal("501x3", string.Join(",", _w.Api.Storage.Items(ctx, p.CharId).Value!.Select(i => $"{i.ItemId}x{i.Amount}")));
    }

    [Fact]
    public void FailedWriteLeavesInventoryAndStorageAsTheyWere()
    {
        var p = _w.AddPlayer("Store2");
        var ctx = TestWorld.Npc(p);
        var map = _w.World.Map("prontera")!;
        var economy = new FakeEconomy();
        _w.World.Economy = economy;
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(RedPotion, 10)).Ok);
        Assert.True(_w.Api.Storage.Open(ctx).Ok);
        var index = p.Inventory.Single().Index + 2;
        OnMap.Run(map, () => { Storage.Add(map, p, index, 3); return 0; });
        Assert.Single(economy.Commits);
        var weight = p.Status.Weight;
        economy.Fail = true;
        var before = Sent(p).Count;
        OnMap.Run(map, () => { Storage.Add(map, p, index, 3); return 0; });
        Assert.Equal("501x3", Store(p));
        Assert.Equal("501x7", Inv(p));
        Assert.Equal(weight, p.Status.Weight);
        var after = Sent(p).Skip(before).ToList();
        Assert.DoesNotContain(after, x => x is ZcAddItemToStore or ZcDeleteItemFromBody);
        Assert.Contains(after, x => x is ZcDeleteItemFromStore { Amount: 0 });
    }

    [Fact]
    public void HideTogglesTheInvisibleOption()
    {
        var gm = _w.AddPlayer("Hider", group: 99);
        var ctx = new CallContext(Caller.Gm(gm.AccountId, 99), gm.CharId);
        Assert.True(_w.Api.Admin.Hide(ctx).Value);
        Assert.Equal(0x40, gm.Character.Option & 0x40);
        Assert.Contains(Sent(gm), x => x is ZcStateChange { EffectState: 0x40 });
        Assert.False(_w.Api.Admin.Hide(ctx).Value);
        Assert.Equal(0, gm.Character.Option & 0x40);
    }
}

public sealed class TradeTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int RedPotion = 501, Knife = 1201;

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }
    private static string Inv(Player p) => string.Join(",", p.Inventory.OrderBy(i => i.NameId).Select(i => $"{i.NameId}x{i.Amount}"));

    private (Player A, Player B, Core.World.MapInstance Map) Pair()
    {
        var a = _w.AddPlayer("TradeA" + Guid.NewGuid().ToString("N")[..6], "prontera", 156, 191);
        var b = _w.AddPlayer("TradeB" + Guid.NewGuid().ToString("N")[..6], "prontera", 157, 191);
        a.Skills[1] = 1; // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(a), new ItemAmount(RedPotion, 10)).Ok);
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(b), new ItemAmount(Knife, 1)).Ok);
        a.Character.Zeny = 1000;
        b.Character.Zeny = 50;
        return (a, b, _w.World.Map("prontera")!);
    }

    private static void Do(Core.World.MapInstance map, Action job) => OnMap.Run(map, () => { job(); return 0; });

    private static void Deal(Core.World.MapInstance map, Player a, Player b)
    {
        Do(map, () => Trade.Request(map, a, b.AccountId));
        Do(map, () => Trade.Ack(map, b, 3));
        Do(map, () => Trade.AddItemPacket(map, a, a.Inventory.Single(i => i.NameId == RedPotion).Index + 2, 4));
        Do(map, () => Trade.AddItemPacket(map, a, 0, 300)); // zeny
        Do(map, () => Trade.AddItemPacket(map, b, b.Inventory.Single(i => i.NameId == Knife).Index + 2, 1));
        Do(map, () => Trade.Ok(map, a));
        Do(map, () => Trade.Ok(map, b));
        Do(map, () => Trade.Commit(map, a));
        Do(map, () => Trade.Commit(map, b));
    }

    [Fact]
    public void ALongRequesterNameIsCutToNameLengthAndEncodes()
    {
        var a = _w.AddPlayer("LongTradeName" + Guid.NewGuid().ToString("N")[..17], "prontera", 156, 191); // 30 characters
        var b = _w.AddPlayer("TradeB" + Guid.NewGuid().ToString("N")[..6], "prontera", 157, 191);
        a.Skills[1] = 1; // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        var map = _w.World.Map("prontera")!;
        Do(map, () => Trade.Request(map, a, b.AccountId));
        var req = Sent(b).OfType<ZcReqExchangeItem2>().Single();
        var bytes = req.Encode(); // the str 24 field takes at most 23 bytes (safestrncpy NAME_LENGTH)
        Assert.Equal(a.Character.Name[..23], System.Text.Encoding.Latin1.GetString(ZcReqExchangeItem2.Decode(bytes).RequesterName).TrimEnd('\0'));
    }

    [Fact]
    public void BothSidesExchangeItemsAndZeny()
    {
        var (a, b, map) = Pair();
        var economy = new FakeEconomy();
        _w.World.Economy = economy;
        Deal(map, a, b);
        Assert.Equal("501x6,1201x1", Inv(a));
        Assert.Equal("501x4", Inv(b));
        Assert.Equal((700, 350), (a.Character.Zeny, b.Character.Zeny));
        var commit = Assert.Single(economy.Commits);
        Assert.Equal(new[] { a.CharId, b.CharId }, commit.Order()); // one write for both
        Assert.Contains(Sent(b), x => x is ZcReqExchangeItem2);
        Assert.Contains(Sent(a), x => x is ZcAckExchangeItem2 { Result: 3 });
        Assert.Contains(Sent(b), x => x is ZcAddExchangeItem3 { ItemId: RedPotion, Amount: 4 });
        Assert.Contains(Sent(b), x => x is ZcAddExchangeItem3 { ItemId: 0, Amount: 300 });
        Assert.Contains(Sent(a), x => x is ZcExecExchangeItem { Result: 0 });
        Assert.Contains(Sent(b), x => x is ZcExecExchangeItem { Result: 0 });
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
    }

    [Fact]
    public void FailedWriteCancelsForBothAndChangesNothing()
    {
        var (a, b, map) = Pair();
        _w.World.Economy = new FakeEconomy { Fail = true };
        var before = (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny, a.Status.Weight, b.Status.Weight);
        Deal(map, a, b);
        Assert.Equal(before, (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny, a.Status.Weight, b.Status.Weight));
        Assert.Contains(Sent(a), x => x is ZcCancelExchangeItem);
        Assert.Contains(Sent(b), x => x is ZcCancelExchangeItem);
        Assert.DoesNotContain(Sent(a), x => x is ZcExecExchangeItem);
        Assert.DoesNotContain(Sent(b), x => x is ZcExecExchangeItem);
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
    }

    [Fact]
    public void TooFarAndCancel()
    {
        var a = _w.AddPlayer("FarA", "prontera", 156, 191);
        var b = _w.AddPlayer("FarB", "prontera", 156, 180);
        a.Skills[1] = 1; // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        var map = _w.World.Map("prontera")!;
        Do(map, () => Trade.Request(map, a, b.AccountId));
        Assert.Contains(Sent(a), x => x is ZcAckExchangeItem2 { Result: 0 }); // too far
        var (c, d, _) = Pair();
        Do(map, () => Trade.Request(map, c, d.AccountId));
        Do(map, () => Trade.Ack(map, d, 3));
        Do(map, () => Trade.Cancel(map, d));
        Assert.Contains(Sent(c), x => x is ZcCancelExchangeItem);
        Assert.False(Trade.IsTrading(c) || Trade.IsTrading(d));
        // leaving the map cancels a trade
        Do(map, () => Trade.Request(map, c, d.AccountId));
        Do(map, () => Trade.Ack(map, d, 3));
        Do(map, () => map.Remove(d, Core.World.VanishType.OutOfSight));
        Assert.False(Trade.IsTrading(c));
    }
}
