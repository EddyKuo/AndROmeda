// The special item announcement (item_db Flags.DropAnnounce) and the looted items of a monster that gives no rewards,
// rathena commit 1c33058: mob.cpp:2602-2606 (autoloot), 3233-3249 and 3431-3435 (the looted items still go through
// mob_item_drop when mob_dead gives no rewards), pc.cpp:6260-6264 (pick-up), clif.cpp:21340-21416.
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Rewards;

public sealed class SpecialItemBroadcastTests
{
    private const int GoldKey = 7782; // Gold_Key77: Flags.DropAnnounce in db/re/item_db_etc.yml
    private static int _nextAid = 2_300_000;

    private sealed class Env
    {
        public GameWorld World { get; }
        public ManualClock Clock { get; }
        public MapInstance Map { get; }

        public Env()
        {
            var d = TestData.Data();
            var data = new GameData
            {
                Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
                Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
                StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            };
            Clock = new ManualClock(10_000);
            World = new GameWorld(data, Clock) { RunActors = false, SpawnMobs = false };
            Map = World.Map("test")!;
            Map.Actor.Pump();
        }

        public void Run(Action a)
        {
            Map.Actor.Post(a);
            Map.Actor.Pump();
        }

        public T Run2<T>(Func<T> f)
        {
            var r = default(T)!;
            Run(() => r = f());
            return r;
        }

        public Player Add(string name, int x = 10, int y = 10)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = name, Class = 0, BaseLevel = 10, JobLevel = 10,
                LastMap = "test", LastX = (short)x, LastY = (short)y, InventorySlots = 100, StatusPoint = 50,
            };
            var p = new Player(new FakeClient(), aid, 0, row);
            p.Status = World.Data.Status.Calc(p);
            Assert.True(World.TryAddOnline(p));
            Run(() => Map.Add(p));
            return p;
        }
    }

    private static ZcBroadcastingSpecialItemObtain[] Announced(Player p) => ((FakeClient)p.Client).Of<ZcBroadcastingSpecialItemObtain>().ToArray();

    [Fact]
    public void ALooterKilledWithoutRewardsAutolootsAndAnnounces()
    {
        // status_kill (type 3): no rewards, yet the looted Gold_Key77 goes through mob_item_drop with rate 10000, so a
        // full @autoloot takes it and everyone hears of it with the looter monster's name
        var env = new Env();
        var p = env.Add("Looter49");
        var other = env.Add("Other49", 30, 30);
        var md = new Mob(140_000_001, env.World.Data.Mobs.Get(1002)!, null, "Poring", -1, 12, 12);
        Assert.Equal(0, env.Run2(() => Spawner.Spawn(env.Map, md)));
        md.LootItems.Add((new InventoryItem { NameId = GoldKey, Amount = 1, Identify = true }, 1002));
        md.LogDamage(p.CharId, 10);
        AutoLoot.SetRate(p, 10000);
        env.Run(() => Combat.MobDead(env.Map, md, p, type: 3));
        env.Clock.Advance(1000);
        env.Map.Actor.Pump();

        Assert.Contains(p.Inventory, i => i.NameId == GoldKey);
        Assert.DoesNotContain(env.Run2(() => env.Map.Units.OfType<FloorItem>().ToList()), f => f.Item.NameId == GoldKey);
        foreach (var to in new[] { p, other })
        {
            var a = Assert.Single(Announced(to));
            Assert.Equal((1, (uint)GoldKey, (sbyte)24, (byte)24), (a.Type, a.ItemId, a.NameLen, a.MonsterNameLen));
            Assert.Equal("Poring", Encoding.Latin1.GetString(a.MonsterName));
            Assert.Equal("Looter**", Encoding.Latin1.GetString(a.Name)); // broadcast_hide_name: 2 (conf/battle/items.conf:124)
        }
    }

    [Fact]
    public void WithoutAutolootTheLootStillDropsWithTheKillersPriority()
    {
        var env = new Env();
        var p = env.Add("Killer49");
        var md = new Mob(140_000_002, env.World.Data.Mobs.Get(1002)!, null, "Poring", -1, 12, 12);
        Assert.Equal(0, env.Run2(() => Spawner.Spawn(env.Map, md)));
        md.LootItems.Add((new InventoryItem { NameId = GoldKey, Amount = 1, Identify = true }, 1002));
        md.LogDamage(p.CharId, 10);
        env.Run(() => Combat.MobDead(env.Map, md, p, type: 3));
        env.Clock.Advance(1000);
        env.Map.Actor.Pump();

        var f = Assert.Single(env.Run2(() => env.Map.Units.OfType<FloorItem>().ToList()), f => f.Item.NameId == GoldKey);
        Assert.True(f.Looted);
        Assert.Equal(p.CharId, f.FirstGetCharId); // lootlist->first_charid (mob.cpp:3239)
        Assert.Empty(Announced(p));
    }

    [Fact]
    public void HideNameStarsTheEndButKeepsOneCharacter()
    {
        Assert.Equal("Abcd**", Encoding.Latin1.GetString(SpecialItemBroadcast.HideName("Abcdef"u8.ToArray(), 2)));
        Assert.Equal("A*", Encoding.Latin1.GetString(SpecialItemBroadcast.HideName("Ab"u8.ToArray(), 5)));
        Assert.Equal("Ab", Encoding.Latin1.GetString(SpecialItemBroadcast.HideName("Ab"u8.ToArray(), 0)));
    }
    private static readonly Lazy<ItemGroupDb> Groups = new(() => ItemGroupDb.Load(TestData.Paths, TestData.Items, RandomOptionDb.Load(TestData.Paths)));

    [Fact]
    public void AnAnnouncedGroupItemGoesToEveryoneWithTheBoxLayout()
    {
        // pc_get_itemgroup_sub (itemdb.cpp:3104-3109): an entry with Announced that pc_additem took ->
        // intif_broadcast_obtain_special_item(sd, nameid, sd->itemid, ITEMOBTAIN_TYPE_BOXITEM) -> the 44-byte
        // PACKET_ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN_item under 0x07fd to ALL_CLIENT (clif.cpp:21365-21386).
        // FORTUNE_COOKIE2 gives Guidebook_Exchange (6359) with Announced: true.
        var env = new Env();
        var p = env.Add("Opener51");
        var other = env.Add("Other51", 30, 30);
        p.SkillState.ItemId = 12345; // sd->itemid: the item whose script ran getgroupitem
        var groups = Groups.Value;
        env.Run(() => Assert.True(groups.GiveGroup(groups.Names["IG_FORTUNE_COOKIE2"], true, p, env.World.Data, env.Map.Random)));
        env.Map.Actor.Pump();

        foreach (var who in new[] { p, other })
        {
            var box = Assert.Single(((FakeClient)who.Client).Of<ZcBroadcastingSpecialItemObtainItem>());
            Assert.Equal((byte)0, box.Type); // ITEMOBTAIN_TYPE_BOXITEM
            Assert.Equal(6359u, box.ItemId);
            Assert.Equal((sbyte)24, box.NameLen);
            Assert.Equal("Opener**", Encoding.Latin1.GetString(box.Name)); // broadcast_hide_name: 2 (conf/battle/items.conf)
            Assert.Equal((sbyte)4, box.BoxItemIdLen);
            Assert.Equal(12345u, box.BoxItemId);
            Assert.Equal((sbyte)4, box.RefineLevelLen);
            Assert.Equal(0u, box.RefineLevel); // "TODO: implement" in rathena
            Assert.Empty(Announced(who));
            Assert.Equal(44, box.Encode().Length);
        }
    }

    [Fact]
    public void AGroupItemWithoutAnnouncedOrThatDidNotFitIsNotAnnounced()
    {
        // only on ADDITEM_SUCCESS and with isAnnounced (itemdb.cpp:3104-3112)
        var env = new Env();
        var p = env.Add("Opener51b");
        var groups = Groups.Value;
        env.Run(() => Assert.True(groups.GiveGroup(groups.Names["IG_FRUIT"], true, p, env.World.Data, env.Map.Random)));
        Assert.Empty(((FakeClient)p.Client).Of<ZcBroadcastingSpecialItemObtainItem>());
        p.Character.InventorySlots = 0; // pc_additem fails: no room
        env.Run(() => groups.GiveGroup(groups.Names["IG_FORTUNE_COOKIE2"], true, p, env.World.Data, env.Map.Random));
        Assert.Empty(((FakeClient)p.Client).Of<ZcBroadcastingSpecialItemObtainItem>());
    }
}
