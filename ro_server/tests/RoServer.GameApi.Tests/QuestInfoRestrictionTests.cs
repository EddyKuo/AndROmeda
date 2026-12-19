// M3: quest icons (questinfo, pc_show_questinfo), party kill sharing, item_db Trade restrictions with the
// groups.yml permissions, @hide visibility and the @storage busy checks.
using RoServer.Core.Achievements;
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

/// <summary>Answers conditions from a fixed table (stands in for the achievement condition runner).</summary>
internal sealed class FakeConditions : IAchievementScripts
{
    public Dictionary<string, bool> Answers { get; } = new(StringComparer.Ordinal);
    public List<string> Asked { get; } = [];
    public bool Condition(Player p, string script, IReadOnlyList<int> args)
    {
        lock (Asked) Asked.Add(script);
        return Answers.GetValueOrDefault(script);
    }
    public void Reward(Player p, string script) { }
}

public sealed class QuestInfoTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int PoringQuest = 4276; // "Ninja training-Exercise2": 10 PORING

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }

    private Npc AddNpc(string exName, int x, int y)
    {
        var nd = _w.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "prontera", X = x, Y = y, Name = System.Text.Encoding.Latin1.GetBytes(exName),
            ExName = exName + "#" + Guid.NewGuid().ToString("N")[..6], Class = 100,
        });
        _w.World.Map("prontera")!.Actor.Ask(() => 0).Wait(); // AddNpc posts the placement to the map
        return nd;
    }

    [Fact]
    public void QuestinfoShowsChangesAndHidesTheIcon()
    {
        var conditions = new FakeConditions();
        _w.World.Achievements.Scripts = conditions;
        var nd = AddNpc("Icon", 150, 180);
        var npcCtx = new CallContext(Caller.Npc(nd.Id));
        // questinfo QTYPE_QUEST, QMARK_YELLOW, "checkquest(4276) == -1"; then questinfo QTYPE_EVENT without a condition
        Assert.Equal(ResultCode.Ok, _w.Api.Quest.Info(npcCtx, 0, 1, "checkquest(4276) == -1").Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Quest.Info(npcCtx, 4, 2, null).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Quest.Info(npcCtx, 99, 9, null).Code); // bad icon and colour
        Assert.Equal([0, 4, QuestInfo.QTypeNone], QuestInfo.Of(nd).Select(q => q.Icon));
        Assert.Equal([1, 2, 0], QuestInfo.Of(nd).Select(q => q.Color));
        const string wrapped = "achievement_condition( checkquest(4276) == -1 );";
        Assert.Equal(wrapped, QuestInfo.Of(nd)[0].Condition);
        Assert.Equal(ResultCode.NotFound, _w.Api.Quest.Info(new CallContext(Caller.Npc(987654321)), 0, 0, null).Code);

        var p = _w.AddPlayer("Qi" + Guid.NewGuid().ToString("N")[..6]);
        var map = _w.World.Map("prontera")!;
        conditions.Answers[wrapped] = true;
        OnMap.Run(map, () => { QuestInfo.Reinit(p); QuestInfo.Show(p); return 0; }); // clif_parse_LoadEndAck
        Assert.Contains(Sent(p), x => x is ZcQuestNotifyEffect { Effect: 0, Color: 1 } e && e.NpcId == (uint)nd.Id);

        // the condition no longer holds: the second entry (no condition) shows instead
        conditions.Answers[wrapped] = false;
        var before = Sent(p).Count;
        Assert.True(_w.Api.Quest.Refresh(TestWorld.Npc(p)).Ok);
        Assert.Contains(Sent(p).Skip(before), x => x is ZcQuestNotifyEffect { Effect: 4, Color: 2 });
        // nothing changed: nothing is sent again
        before = Sent(p).Count;
        Assert.True(_w.Api.Quest.Refresh(TestWorld.Npc(p)).Ok);
        Assert.DoesNotContain(Sent(p).Skip(before), x => x is ZcQuestNotifyEffect);
    }

    [Fact]
    public void ASetquestRefreshesTheIcons()
    {
        var conditions = new FakeConditions();
        _w.World.Achievements.Scripts = conditions;
        var nd = AddNpc("Hunt", 152, 182);
        Assert.True(_w.Api.Quest.Info(new CallContext(Caller.Npc(nd.Id)), 0, 1, "achievement_condition(isbegin_quest(4276) == 0);").Ok);
        var p = _w.AddPlayer("Qs" + Guid.NewGuid().ToString("N")[..6]);
        var map = _w.World.Map("prontera")!;
        conditions.Answers["achievement_condition(isbegin_quest(4276) == 0);"] = true;
        OnMap.Run(map, () => { QuestInfo.Reinit(p); QuestInfo.Show(p); return 0; });
        Assert.Contains(Sent(p), x => x is ZcQuestNotifyEffect { Effect: 0 } e && e.NpcId == (uint)nd.Id);
        conditions.Answers["achievement_condition(isbegin_quest(4276) == 0);"] = false;
        var before = Sent(p).Count;
        Assert.True(_w.Api.Quest.Set(TestWorld.Npc(p), PoringQuest).Ok);
        // the icon goes away (QTYPE_NONE) right after setquest
        Assert.Contains(Sent(p).Skip(before), x => x is ZcQuestNotifyEffect { Effect: QuestInfo.QTypeNone } e && e.NpcId == (uint)nd.Id);
    }

    [Fact]
    public void PartyMembersAroundTheMonsterCountTheKill()
    {
        var map = _w.World.Map("prontera")!;
        var killer = _w.AddPlayer("Pk" + Guid.NewGuid().ToString("N")[..6], "prontera", 150, 150);
        var near = _w.AddPlayer("Pn" + Guid.NewGuid().ToString("N")[..6], "prontera", 155, 155);
        var far = _w.AddPlayer("Pf" + Guid.NewGuid().ToString("N")[..6], "prontera", 150, 190); // 40 cells away
        var other = _w.AddPlayer("Po" + Guid.NewGuid().ToString("N")[..6], "prontera", 151, 151); // another party
        foreach (var p in new[] { killer, near, far }) p.Character.PartyId = 77;
        other.Character.PartyId = 78;
        foreach (var p in new[] { killer, near, far, other }) Assert.True(_w.Api.Quest.Set(TestWorld.Npc(p), PoringQuest).Ok);
        var poring = new Mob(_w.World.NewUnitId(), Shared.Data.Mobs.Get(1002)!, null, "Poring", -1, 151, 150);
        OnMap.Run(map, () => { QuestPort.UpdateObjectiveForKill(map, killer, poring); return 0; });
        int Count(Player p) => _w.Api.Quest.Get(TestWorld.Npc(p), p.CharId).Value!.Single(q => q.QuestId == PoringQuest).Counts[0];
        Assert.Equal((1, 1, 0, 0), (Count(killer), Count(near), Count(far), Count(other)));

        // without a party only the killer counts it
        killer.Character.PartyId = null;
        OnMap.Run(map, () => { QuestPort.UpdateObjectiveForKill(map, killer, poring); return 0; });
        Assert.Equal((2, 1), (Count(killer), Count(near)));
    }
}

public sealed class TradeRestrictionTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int RedPotion = 501;
    private const int Restricted = 793; // 2ndTH_S_Booster_Ticket: NoDrop, NoTrade, NoSell, NoCart, NoStorage ... (Override 100)
    private const int EventManager = 4; // conf/groups.yml: can_trade false

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }
    private static bool Said(Player p, string text) =>
        Sent(p).OfType<ZcNotifyPlayerchat>().Any(m => System.Text.Encoding.Latin1.GetString(m.Message).TrimEnd('\0') == text);
    private static void Do(Core.World.MapInstance map, Action job) => OnMap.Run(map, () => { job(); return 0; });

    [Fact]
    public void GroupsYmlLevelsAndPermissions()
    {
        var g = Shared.Data.Groups;
        Assert.True(g.Loaded);
        Assert.Equal((0, 1, 2, 99), (g.Level(0), g.Level(EventManager), g.Level(10), g.Level(99)));
        Assert.True(g.CanGiveItems(0));
        Assert.True(g.CanGiveItems(10)); // inherits Support -> Super Player -> Player
        // Event Manager says can_trade: false, but loadingFinished ORs in the inherited Player permissions
        // (pc_groups.cpp:275), so in rathena it can trade after all
        Assert.True(g.CanGiveItems(EventManager));
        Assert.True(g.CanGiveBoundedItems(99));
        Assert.False(g.CanGiveBoundedItems(0));
    }

    /// <summary>A groups.yml with a group that has no can_trade (none of rathena's default groups lacks it).</summary>
    private static Core.Data.PlayerGroupDb NoTradeGroups()
    {
        var root = Path.Combine(Path.GetTempPath(), "ro-groups-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "conf"));
        File.WriteAllText(Path.Combine(root, "conf", "groups.yml"), """
            Header:
              Type: PLAYER_GROUP_DB
              Version: 1
            Body:
              - Id: 0
                Name: Player
                Level: 0
                Permissions:
                  can_trade: true
              - Id: 7
                Name: Jailed
                Level: 0
                Permissions:
                  can_party: true
              - Id: 8
                Name: Trader
                Level: 5
                Inherit:
                  Jailed: true
                Permissions:
                  trade_unconditional: true
            """);
        try { return Core.Data.PlayerGroupDb.Load(new Core.Data.RathenaPaths(root, Path.Combine(root, "import"))); }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ARestrictedItemCannotBeTradedEvenByAnAdmin()
    {
        var a = _w.AddPlayer("Ra" + Guid.NewGuid().ToString("N")[..6], "prontera", 156, 191, group: 99);
        var b = _w.AddPlayer("Rb" + Guid.NewGuid().ToString("N")[..6], "prontera", 157, 191);
        a.Skills[1] = 1; // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(a), new ItemAmount(Restricted, 1)).Ok);
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(a), new ItemAmount(RedPotion, 1)).Ok);
        var map = _w.World.Map("prontera")!;
        Do(map, () => Trade.Request(map, a, b.AccountId));
        Do(map, () => Trade.Ack(map, b, 3));
        var ticket = a.Inventory.Single(i => i.NameId == Restricted);
        Do(map, () => Trade.AddItemPacket(map, a, ticket.Index + 2, 1));
        // Trade.Override is 100 and no group level goes past 99, so even group 99 cannot trade it
        Assert.Contains(Sent(a), x => x is ZcAckAddExchangeItem { Result: (byte)ExItemAdd.FailedClosed } r && r.Index == ticket.Index + 2);
        Assert.True(Said(a, "This item cannot be traded."));
        Assert.DoesNotContain(Sent(b), x => x is ZcAddExchangeItem3);
        var potion = a.Inventory.Single(i => i.NameId == RedPotion);
        Do(map, () => Trade.AddItemPacket(map, a, potion.Index + 2, 1));
        Assert.Contains(Sent(b), x => x is ZcAddExchangeItem3 { ItemId: RedPotion });
    }

    [Fact]
    public void AGroupWithoutCanTradeCannotOpenStorageSellOrDrop()
    {
        var groups = NoTradeGroups();
        Assert.False(groups.CanGiveItems(7));
        Assert.True(groups.CanGiveItems(8)); // trade_unconditional
        Assert.Equal(5, groups.Level(8));
        var s = Shared.Data;
        var data = new Core.World.GameData { Groups = groups, Items = s.Items, Battle = s.Battle, Maps = s.Maps, Jobs = s.Jobs, Refine = s.Refine, Status = s.Status };
        var p = _w.AddPlayer("Ea" + Guid.NewGuid().ToString("N")[..6], group: 7);
        var map = _w.World.Map("prontera")!;
        Assert.Equal(1, OnMap.Run(map, () => Storage.Open(p, data)));
        Assert.True(Said(p, "Your GM level doesn't authorize you to perform this action."));
        Assert.DoesNotContain(Sent(p), x => x is ZcInventoryStart { InvType: 2 });
        var potion = new InventoryItem { NameId = RedPotion, Amount = 1, Identify = true };
        Assert.False(NpcShop.CanSell(p, potion, data));
        Assert.False(FloorItems.CanDrop(p, potion, data));
        var trader = _w.AddPlayer("Et" + Guid.NewGuid().ToString("N")[..6], group: 8);
        Assert.True(NpcShop.CanSell(trader, potion, data));
        Assert.True(FloorItems.CanDrop(trader, new InventoryItem { NameId = Restricted, Amount = 1 }, data)); // no restriction
    }

    [Fact]
    public void ARestrictedItemIsNotStoredSoldOrDropped()
    {
        var p = _w.AddPlayer("Rs" + Guid.NewGuid().ToString("N")[..6]);
        p.Character.Hp = p.Character.MaxHp = 100; // pc_dropitem needs a living player
        var map = _w.World.Map("prontera")!;
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(Restricted, 2)).Ok);
        var ticket = p.Inventory.Single(i => i.NameId == Restricted);
        Assert.True(_w.Api.Storage.Open(TestWorld.Npc(p)).Ok);
        Do(map, () => Storage.Add(map, p, ticket.Index + 2, 1));
        Assert.Empty(StorageState.Of(p).Items);
        Assert.True(Said(p, "This item cannot be stored."));
        Assert.Contains(Sent(p), x => x is ZcDeleteItemFromStore { Amount: 0 });

        Assert.False(NpcShop.CanSell(p, ticket, Shared.Data)); // NoSell
        var potion = new InventoryItem { NameId = RedPotion, Amount = 1, Identify = true };
        Assert.True(NpcShop.CanSell(p, potion, Shared.Data));

        // an open storage is pc_cant_act2, which refuses any drop first (clif.cpp:12051): close it to reach pc_candrop
        Do(map, () => Storage.Close(p));
        var dropped = OnMap.Run(map, () => FloorItems.Drop(p, Shared.Data, ticket.Index, 1));
        Assert.False(dropped);
        Assert.True(Said(p, "This item cannot be dropped."));
        Assert.Equal(2, p.Inventory.Single(i => i.NameId == Restricted).Amount);
    }

    [Fact]
    public void AtStorageIsRefusedWhileTrading()
    {
        var a = _w.AddPlayer("Sa" + Guid.NewGuid().ToString("N")[..6], "prontera", 156, 191, group: 99);
        var b = _w.AddPlayer("Sb" + Guid.NewGuid().ToString("N")[..6], "prontera", 157, 191);
        a.Skills[1] = 1; // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        var map = _w.World.Map("prontera")!;
        Do(map, () => Trade.Request(map, a, b.AccountId));
        Do(map, () => Trade.Ack(map, b, 3));
        var gm = new CallContext(Caller.Gm(a.AccountId, 99), a.CharId);
        Assert.Equal(ResultCode.Cancelled, _w.Api.Storage.Open(gm, atCommand: true).Code); // sd->state.trading
        Do(map, () => Trade.Cancel(map, a));
        Assert.Equal(ResultCode.Ok, _w.Api.Storage.Open(gm, atCommand: true).Code);
        Assert.Equal(ResultCode.Cancelled, _w.Api.Storage.Open(gm, atCommand: true).Code); // storage_flag
    }
}

public sealed class HideVisibilityTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }

    [Fact]
    public void AHiddenGmIsNotShownOrMovedForOthers()
    {
        var gm = _w.AddPlayer("Hg" + Guid.NewGuid().ToString("N")[..6], "prontera", 156, 191, group: 99);
        Assert.True(_w.Api.Admin.Hide(new CallContext(Caller.Gm(gm.AccountId, 99), gm.CharId)).Value);
        var watcher = _w.AddPlayer("Hw" + Guid.NewGuid().ToString("N")[..6], "prontera", 158, 191);
        bool AboutGm(IPacket x) => x switch
        {
            ZcNotifyStandentry e => e.Aid == (uint)gm.Id,
            ZcNotifyMoveentry e => e.Aid == (uint)gm.Id,
            ZcNotifyNewentry e => e.Aid == (uint)gm.Id,
            ZcNotifyVanish e => e.Gid == (uint)gm.Id,
            _ => false,
        };
        Assert.DoesNotContain(Sent(watcher), AboutGm); // clif_getareachar_unit: JT_INVISIBLE
        var map = _w.World.Map("prontera")!;
        Assert.True(OnMap.Run(map, () => map.WalkTo(gm, 160, 191)));
        Assert.DoesNotContain(Sent(watcher), AboutGm); // clif_move
        Assert.Contains(Sent(gm), x => x is ZcNotifyPlayermove); // the GM still walks

        // shown again: the area gets the GM's appear packet
        Assert.False(_w.Api.Admin.Hide(new CallContext(Caller.Gm(gm.AccountId, 99), gm.CharId)).Value);
        Assert.Contains(Sent(watcher), AboutGm);
    }
}
