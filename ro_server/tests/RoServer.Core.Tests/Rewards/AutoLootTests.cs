// @autoloot's pickup in mob_item_drop (rathena src/map/mob.cpp:2582-2620, commit 1c33058): the top loot priority gets an
// item straight into the inventory when its drop rate is at most the @autoloot rate or it is on the @alootid / @aloottype
// lists, unless idle_no_autoloot says the player is idle; homunculus kills use homunculus_autoloot instead.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Rewards;

public sealed class AutoLootTests
{
    private static MobData Poring => TestData.Mobs.Get(1002)!;

    // rnd() % 10000 per drop in mob_db order: Jellopy 6999 < 7000, Knife_ no, Sticky_Mucus 0 < 400, Apple / Wing / Apple /
    // Unripe no, Poring_Card 19 < 20 (as MobRewardTests.SoloPoringKillGivesExpAndDropsAfterTheTimer)
    private static ScriptedRandom ThreeDrops() => new(6999, 100, 0, 9999, 9999, 9999, 9999, 19);

    private static BattleConfig Battle(params (string Key, int Value)[] values)
    {
        var bc = BattleConfig.Load(TestData.Paths);
        foreach (var (k, v) in values) Assert.True(bc.Set(k, v.ToString()));
        return bc;
    }

    private static (int[] Floor, int[] Bag) Kill(RewardEnv env, Player p, ScriptedRandom rnd, bool homOnly = false)
    {
        env.Run(() => MobRewards.Distribute(env.Map, Poring, Poring.Level, 25, 25, [(p, 55)], env.Data, p, rnd,
            logFlags: homOnly ? [Units.MobDamageLogEntry.FlagHomun] : null));
        var floor = env.Run(() => env.Map.Units.OfType<FloorItem>().Select(f => f.Item.NameId).Order().ToArray());
        var bag = p.Inventory.Select(i => i.NameId).Where(id => id is 909 or 938 or 4001).Order().ToArray();
        return (floor, bag);
    }

    [Fact]
    public void FullRateTakesEveryDropIntoTheInventory()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out var client);
        AutoLoot.SetRate(p, 10000);
        var (floor, bag) = Kill(env, p, ThreeDrops());
        Assert.Empty(floor);
        Assert.Equal([909, 938, 4001], bag);
        Assert.Empty(client.Of<ZcItemFallEntry>());
        Assert.Equal(3, client.Of<ZcItemPickupAck>().Count()); // pc_additem: clif_additem per item
    }

    [Fact]
    public void ARateOnlyTakesTheRarerDrops()
    {
        // @autoloot 0.5: 50 / 10000; only Poring_Card (20) is at most that
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out _);
        AutoLoot.SetRate(p, 50);
        var (floor, bag) = Kill(env, p, ThreeDrops());
        Assert.Equal([909, 938], floor);
        Assert.Equal([4001], bag);
    }

    [Fact]
    public void TheItemAndTypeListsTakeTheirItemsAtRateZero()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out _);
        Assert.Equal(AutoLoot.Change.Done, AutoLoot.AddItem(p, 909)); // Jellopy
        Assert.Equal(AutoLoot.Change.Done, AutoLoot.AddType(p, 6)); // IT_CARD
        var (floor, bag) = Kill(env, p, ThreeDrops());
        Assert.Equal([938], floor);
        Assert.Equal([909, 4001], bag);
    }

    [Fact]
    public void ListsKeepTheirLimits()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out _);
        Assert.Equal(AutoLoot.Change.NotListed, AutoLoot.RemoveItem(p, 909));
        Assert.Equal(AutoLoot.Change.Done, AutoLoot.AddItem(p, 909));
        Assert.Equal(AutoLoot.Change.Already, AutoLoot.AddItem(p, 909));
        int[] more = [501, 502, 503, 504, 505, 506, 507, 508, 509]; // AUTOLOOTITEM_SIZE 10
        foreach (var id in more) Assert.Equal(AutoLoot.Change.Done, AutoLoot.AddItem(p, id));
        Assert.Equal(AutoLoot.Change.Full, AutoLoot.AddItem(p, 510));
        Assert.Equal(AutoLoot.Change.Done, AutoLoot.RemoveItem(p, 503));
        Assert.Equal(AutoLoot.Change.Done, AutoLoot.AddItem(p, 510)); // the free slot
        Assert.Equal(10, AutoLoot.Items(p).Count);
        AutoLoot.ResetItems(p);
        Assert.Empty(AutoLoot.Items(p));

        Assert.Equal(AutoLoot.Change.Done, AutoLoot.AddType(p, 0));
        Assert.Equal(AutoLoot.Change.Already, AutoLoot.AddType(p, 0));
        Assert.Equal(1, AutoLoot.Types(p));
        Assert.Equal(AutoLoot.Change.Done, AutoLoot.RemoveType(p, 0));
        Assert.Equal(AutoLoot.Change.NotListed, AutoLoot.RemoveType(p, 0));
    }

    [Fact]
    public void IdleNoAutolootStopsAnIdlePlayer()
    {
        // idle_no_autoloot 60: DIFF_TICK(last_tick, sd->idletime) < 60 loots, an idle player gets the drops on the floor
        var env = new RewardEnv(Battle(("idle_no_autoloot", 60)));
        var p = env.AddPlayer(30, 30, out _);
        AutoLoot.SetRate(p, 10000);
        PlayerIdle.Set(p, PlayerIdle.Now(p) - 120);
        var (floor, bag) = Kill(env, p, ThreeDrops());
        Assert.Equal([909, 938, 4001], floor);
        Assert.Empty(bag);

        var env2 = new RewardEnv(Battle(("idle_no_autoloot", 60)));
        var q = env2.AddPlayer(30, 30, out _);
        AutoLoot.SetRate(q, 10000);
        PlayerIdle.Set(q, PlayerIdle.Now(q));
        (floor, bag) = Kill(env2, q, ThreeDrops());
        Assert.Empty(floor);
        Assert.Equal([909, 938, 4001], bag);
    }

    [Fact]
    public void HomunculusKillsUseHomunculusAutoloot()
    {
        // mob_dead's homkillonly: homunculus_autoloot (default no) decides, not idle_no_autoloot
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out _);
        AutoLoot.SetRate(p, 10000);
        var (floor, bag) = Kill(env, p, ThreeDrops(), homOnly: true);
        Assert.Equal([909, 938, 4001], floor);
        Assert.Empty(bag);

        var env2 = new RewardEnv(Battle(("homunculus_autoloot", 1)));
        var q = env2.AddPlayer(30, 30, out _);
        AutoLoot.SetRate(q, 10000);
        (floor, bag) = Kill(env2, q, ThreeDrops(), homOnly: true);
        Assert.Empty(floor);
        Assert.Equal([909, 938, 4001], bag);
    }

    [Fact]
    public void AutolootAdjustComparesTheAdjustedRate()
    {
        // A level 10 player has the -9 drop penalty: Poring_Card 20 -> 16. With autoloot_adjust off (default) @autoloot
        // compares the mob_db rate 20 (mob.cpp:3303); on, the adjusted 16.
        foreach (var (adjust, looted) in new[] { (0, false), (1, true) })
        {
            var env = new RewardEnv(Battle(("autoloot_adjust", adjust)));
            var p = env.AddPlayer(30, 30, out _, baseLevel: 10);
            AutoLoot.SetRate(p, 16);
            var (floor, bag) = Kill(env, p, new ScriptedRandom(9999, 9999, 9999, 9999, 9999, 9999, 9999, 15));
            Assert.Equal(looted ? [] : [4001], floor);
            Assert.Equal(looted ? [4001] : [], bag);
        }
    }

    [Fact]
    public void ItemAutoGetTurnsAutolootOnAtLogin()
    {
        // pc_authok (pc.cpp:2158-2159): item_auto_get sets state.autoloot = 10000
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out _);
        AutoLoot.Login(p, TestData.Battle);
        Assert.Equal(0, AutoLoot.Rate(p));
        AutoLoot.Login(p, Battle(("item_auto_get", 1)));
        Assert.Equal(10000, AutoLoot.Rate(p));
    }

    [Theory]
    // create_item_link for PACKETVER 20260219 (itemdb.cpp:1283-1382): <ITEML>, the equip location in 5 base62 digits,
    // 1 / 0 for equipment, the id in base62, the look for equipment, the grade and four empty cards, " [0]" after
    // equipment without slots
    [InlineData(909, "<ITEML>000000eF'00)00)00)00)00</ITEML>")] // Jellopy: 909 = 14 * 62 + 41
    [InlineData(1201, "<ITEML>000021jn&00'00)00)00)00)00</ITEML>")] // Knife: right hand (2), no View (look 0, itemdb.cpp:597-605)
    public void ItemLinkFollowsTheClientFormat(int id, string link) =>
        Assert.Equal(link, ItemLink.Create(TestData.Items.Get(id)!, TestData.Battle));

    [Fact]
    public void ItemLinkWithoutTheFeatureIsTheNameAndSlots() =>
        Assert.Equal("Knife[3]", ItemLink.Create(TestData.Items.Get(1201)!, Battle(("feature.itemlink", 0))));
}
