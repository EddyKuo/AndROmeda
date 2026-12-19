// Barter shops (Data/BarterDb.cs, Economy/NpcBarter.cs): reading npc/barters.yml, the two windows, the exchange
// (npc_barter_purchase), the stock and its rows, and what callshop and a click open.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Economy;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using YamlDotNet.RepresentationModel;

namespace RoServer.Core.Tests;

public sealed class BarterTests
{
    private const int RedPotion = 501, OrangePotion = 502, Apple = 512, Jellopy = 909, Knife = 1201, Sword = 1101;

    private static int _nextAid = 2_700_000;

    /// <summary>Body entries of a BARTER_DB file written inline.</summary>
    private static IEnumerable<YamlMappingNode> Entries(string body)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader("Body:\n" + body));
        var root = (YamlMappingNode)stream.Documents[0].RootNode;
        return ((YamlSequenceNode)root.Children[new YamlScalarNode("Body")]).Children.OfType<YamlMappingNode>();
    }

    private static readonly Dictionary<string, long> Sprites = new(StringComparer.OrdinalIgnoreCase) { ["4_M_MERCHANT"] = 86, ["JT_4_M_MERCHANT"] = 86 };

    private static BarterDb Db(string body, List<string>? log = null, bool normal = true, bool extended = true) =>
        BarterDb.Load(Entries(body), TestData.Items, m => m == "test" ? (40, 40) : null, Sprites, normal, extended, log is null ? null : log.Add);

    private const string Shops = """
          - Name: bt_normal
            Items:
              - Index: 0
                Item: Orange_Potion
                Stock: 5
                RequiredItems:
                  - Index: 0
                    Item: Red_Potion
                    Amount: 2
              - Index: 1
                Item: Knife
                RequiredItems:
                  - Index: 0
                    Item: Jellopy
                    Amount: 3
          - Name: bt_ext
            Map: test
            X: 10
            Y: 11
            Direction: East
            Sprite: 4_M_MERCHANT
            Items:
              - Index: 0
                Item: Sword
                Zeny: 100
                Refine: 4
                RequiredItems:
                  - Index: 0
                    Item: Knife
                    Refine: 2
                  - Index: 1
                    Item: Apple
                    Amount: 10
        """;

    private sealed class Env
    {
        public Env(BarterDb barters)
        {
            var d = TestData.Data();
            Data = new GameData
            {
                Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
                Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
                StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Barters = barters,
            };
            World = new GameWorld(Data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false, BarterShops = Store };
            Map = World.Map("test")!;
            Map.Actor.Pump();
            Npcs = NpcBarter.CreateNpcs(World, Log.Add);
            Map.Actor.Pump();
        }

        public GameData Data { get; }
        public GameWorld World { get; }
        public MapInstance Map { get; }
        public MemoryBarterStore Store { get; } = new();
        public List<Npc> Npcs { get; }
        public List<string> Log { get; } = [];

        public Npc Npc(string name) => Npcs.Single(n => n.ExName == name);

        public T Run<T>(Func<T> f)
        {
            T result = default!;
            Map.Actor.Post(() => result = f());
            Map.Actor.Pump();
            return result;
        }

        public Player AddPlayer(out FakeClient client, int zeny = 0)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "B" + aid, Class = 5, BaseLevel = 50, JobLevel = 40,
                LastMap = "test", LastX = 12, LastY = 12, InventorySlots = 100, Zeny = zeny, Str = 50,
            };
            var p = new Player(client, aid, 0, row);
            p.Status = Data.Status.Calc(p);
            Assert.True(World.TryAddOnline(p));
            Run(() => { Map.Add(p); return 0; });
            client.Clear();
            return p;
        }

        public InventoryItem Give(Player p, int itemId, int amount = 1, int refine = 0) => Run(() =>
        {
            Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, Data, new InventoryItem { NameId = itemId, Identify = true, Refine = (byte)refine }, amount));
            return p.Inventory.Last(i => i.NameId == itemId);
        });
    }

    private static int Count(Player p, int itemId) => p.Inventory.Where(i => i.NameId == itemId).Sum(i => i.Amount);

    [Fact]
    public void TheRenewalFileAndItsImportsAreRead()
    {
        var log = new List<string>();
        var db = BarterDb.Load(TestData.Paths, TestData.Items, m => TestData.Maps.TryGetValue(m, out var c) ? (c.Width, c.Height) : null,
            true, true, log.Add);
        // npc/barters.yml -> npc/re/merchants/barters.yml (Mode: Renewal) -> one file per group, e.g. Pet_Groomer.yml
        var names = Directory.GetFiles(Path.Combine(TestData.Paths.Root, "npc", "re", "merchants", "barters"), "*.yml")
            .SelectMany(File.ReadLines).Where(l => l.StartsWith("  - Name: ", StringComparison.Ordinal)).Select(l => l[10..].Trim()).ToHashSet();
        Assert.Equal(names.Count, db.Count);
        Assert.Empty(log);
        var bagger = db.Find("Gemstone_Bagger")!;
        Assert.False(bagger.Extended); // one item each, no zeny
        Assert.Null(bagger.Map);
        Assert.Equal(BarterDb.FakeNpc, bagger.Sprite);
        Assert.Equal(TestData.Items.Get("Blue_Gemstone")!.Id, bagger.Items[0].Requirements[0].ItemId);
        Assert.Equal(500, bagger.Items[0].Requirements[0].Amount);
        Assert.Equal(-1, bagger.Items[0].Requirements[0].Refine);
        Assert.NotNull(db.Find("barter_Pet_Groomer")); // the last import of npc/re/merchants/barters.yml
        Assert.Contains(db.All, b => b.Extended);
    }

    [Fact]
    public void ParsingFollowsBarterParseBodyNode()
    {
        var log = new List<string>();
        var db = Db(Shops + "\n" + """
          - Name: bt_normal
            Items:
              - Index: 0
                Stock: 7
          - Name: bt_bad
            Items:
              - Index: 0
                Item: No_Such_Item
          - Name: bt_unrefinable
            Items:
              - Index: 0
                Item: Red_Potion
                Refine: 3
          - Name: bt_cap
            Map: test
            X: 40
        """, log);
        var normal = db.Find("bt_normal")!;
        Assert.False(normal.Extended);
        Assert.Equal((true, 7u), (normal.Items[0].StockLimited, normal.Items[0].Stock)); // a later entry with the same name changes it
        Assert.Equal(OrangePotion, normal.Items[0].ItemId);
        Assert.False(normal.Items[1].StockLimited);
        var ext = db.Find("bt_ext")!;
        Assert.True(ext.Extended);
        Assert.Equal(("test", 10, 11, 6, 86), (ext.Map, ext.X, ext.Y, ext.Dir, ext.Sprite));
        Assert.Equal((100u, 4), (ext.Items[0].Price, ext.Items[0].Refine));
        Assert.Equal([(Knife, 1, 2), (Apple, 10, -1)], ext.Items[0].Requirements.Values.Select(r => (r.ItemId, r.Amount, r.Refine)));
        Assert.Null(db.Find("bt_bad"));
        Assert.Contains("barter_parseBodyNode: Unknown item No_Such_Item.", log);
        Assert.Null(db.Find("bt_unrefinable"));
        Assert.Contains(log, l => l.Contains("is not refineable"));
        Assert.Null(db.Find("bt_cap"));
        Assert.Contains("barter_parseBodyNode: X coordinate 40 is out of bound 40...", log);

        // feature.barter_extended off drops the extended shop; both off: nothing
        var onlyNormal = Db(Shops, log, extended: false);
        Assert.Equal(["bt_normal"], onlyNormal.All.Select(b => b.Name));
        Assert.Contains("Barter bt_ext uses extended mechanics but this is not enabled.", log);
        Assert.Equal(0, Db(Shops, log, normal: false, extended: false).Count);
        Assert.Contains("Barter system is not enabled.", log);
    }

    [Fact]
    public void TooManyRequirementsStopTheEntry()
    {
        var reqs = string.Concat(Enumerable.Range(0, 7).Select(i => $"\n          - Index: {i}\n            Item: Red_Potion"));
        var log = new List<string>();
        var db = Db("  - Name: bt_many\n    Items:\n      - Index: 0\n        Item: Apple\n        RequiredItems:" + reqs, log);
        Assert.Null(db.Find("bt_many"));
        Assert.Contains(log, l => l.Contains("Too many requirements, Barters support up to 6."));
    }

    [Fact]
    public async Task ANormalBarterOpensAndExchanges()
    {
        var env = new Env(Db(Shops));
        var nd = env.Npc("bt_normal");
        Assert.Equal((NpcSubtype.Barter, (string?)null), (nd.Subtype, nd.Map?.Name)); // floating
        var p = env.AddPlayer(out var client);
        env.Give(p, RedPotion, 9);
        env.Give(p, Jellopy, 3);
        client.Clear();

        // callshop: sd->npc_shopid and the window
        Assert.True(env.Run(() => ScriptUnits.CallShop(env.Map, p, nd, 0)));
        Assert.Equal(nd.Id, NpcPlayerState.Of(p).ShopId);
        var open = client.Of<ZcNpcBarterMarketIteminfo>().Single();
        Assert.Equal([(OrangePotion, 5u, RedPotion, 2u, 0u), (Knife, uint.MaxValue, Jellopy, 3u, 1u)],
            open.Items.Select(i => ((int)i.ItemId, i.Amount, (int)i.CurrencyItemId, i.CurrencyAmount, i.Index)));
        Assert.Equal((byte)ItemType.Weapon, open.Items[1].ItemType);
        Assert.NotEqual(0u, open.Items[1].Location);
        Assert.Equal(open.Items.Count * 31 + 4, open.Encode().Length);
        // a second open while the window is open sends nothing
        env.Run(() => ScriptUnits.CallShop(env.Map, p, nd, 0));
        Assert.Single(client.Of<ZcNpcBarterMarketIteminfo>());

        // 3 orange potions for 6 red ones, and the knife for 3 jellopies
        Assert.Equal((byte)0, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 3), new(1, 1)], extended: false)));
        Assert.Equal((3, 3, 0, 1), (Count(p, RedPotion), Count(p, OrangePotion), Count(p, Jellopy), Count(p, Knife)));
        Assert.Equal(2u, nd.BarterStockOf(0));
        Assert.Equal(0, client.Of<ZcPcPurchaseResult>().Last().Result);
        await NpcBarter.FlushAsync(env.World);
        Assert.Equal([new BarterStockRow("bt_normal", 0, 2)], await env.Store.LoadAllAsync());

        // more than the stock, too few goods: nothing changes
        Assert.Equal(NpcBarter.FailStockEmpty, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 3)], extended: false)));
        Assert.Equal(NpcBarter.FailGoods, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 2)], extended: false)));
        Assert.Equal((3, 3, 2u), (Count(p, RedPotion), Count(p, OrangePotion), nd.BarterStockOf(0)));
        Assert.Equal(NpcBarter.FailGoods, client.Of<ZcPcPurchaseResult>().Last().Result);
        // the same index twice, an unknown index, the extended packet: ignored, no answer
        var answers = client.Of<ZcPcPurchaseResult>().Count();
        Assert.Null(env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1), new(0, 1)], extended: false)));
        Assert.Null(env.Run(() => NpcBarter.Buy(env.Map, p, [new(9, 1)], extended: false)));
        Assert.Null(env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: true)));
        Assert.Equal(answers, client.Of<ZcPcPurchaseResult>().Count());

        // closing: the shop is forgotten and a purchase is ignored
        env.Run(() => { NpcBarter.Close(p, extended: false); return 0; });
        Assert.Equal((0, false), (NpcPlayerState.Of(p).ShopId, NpcPlayerState.Of(p).BarterOpen));
        Assert.Null(env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: false)));
    }

    [Fact]
    public void AnExtendedBarterTakesZenyAndRefinedItems()
    {
        var env = new Env(Db(Shops));
        var nd = env.Npc("bt_ext");
        Assert.Equal(("test", 10, 11, 86), (nd.MapName, nd.X, nd.Y, nd.Class));
        var p = env.AddPlayer(out var client, zeny: 150);
        var plain = env.Give(p, Knife, 1, refine: 0);
        var higher = env.Give(p, Knife, 1, refine: 5); // no +2 knife: the next higher refine is taken
        env.Give(p, Apple, 10);
        client.Clear();

        // a click on the NPC on its map opens the extended window
        Assert.True(env.Run(() => NpcClick.Click(env.Map, p, nd)));
        var open = client.Of<ZcNpcExpandedBarterMarketIteminfo>().Single();
        var item = open.Items.Single();
        Assert.Equal((Sword, 100u, 4u, uint.MaxValue), ((int)item.ItemId, item.Zeny, item.RefineLevel, item.Amount));
        Assert.Equal([(Knife, 2, 1u), (Apple, 0, 10u)], item.Currencies.Select(c => ((int)c.ItemId, (int)c.RefineLevel, c.Amount)));
        Assert.Equal(8 + 36 + 2 * 12, open.Encode().Length);
        Assert.Null(env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: false))); // the normal packet is ignored

        Assert.Equal((byte)0, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: true)));
        Assert.Equal(50, p.Character.Zeny);
        Assert.Contains(p.Inventory, i => i.Index == plain.Index && i.NameId == Knife); // the +0 knife stays
        Assert.DoesNotContain(p.Inventory, i => i.NameId == Knife && i.Refine == 5);
        Assert.Equal(0, Count(p, Apple));
        Assert.Equal(4, p.Inventory.Single(i => i.NameId == Sword).Refine);
        _ = higher;

        // again: not enough zeny is checked after the goods, so the goods fail first
        Assert.Equal(NpcBarter.FailGoods, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: true)));
        env.Give(p, Knife, 1, refine: 2);
        env.Give(p, Apple, 10);
        Assert.Equal((byte)PurchaseResult.FailMoney, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: true)));
        Assert.Equal(10, Count(p, Apple));

        // pc_setpos closes the window
        NpcBarter.WindowsClosed(p);
        Assert.False(NpcPlayerState.Of(p).BarterExtendedOpen);
        Assert.Null(env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: true)));
    }

    [Fact]
    public void GoodsInTheEquipSwitchAreNotTaken()
    {
        var env = new Env(Db(Shops));
        var p = env.AddPlayer(out _);
        var jellopy = env.Give(p, Jellopy, 3);
        env.Run(() => ScriptUnits.CallShop(env.Map, p, env.Npc("bt_normal"), 0));
        jellopy.EquipSwitch = 1;
        Assert.Equal(NpcBarter.FailGoods, env.Run(() => NpcBarter.Buy(env.Map, p, [new(1, 1)], extended: false)));
        jellopy.EquipSwitch = 0;
        Assert.Equal((byte)0, env.Run(() => NpcBarter.Buy(env.Map, p, [new(1, 1)], extended: false)));
    }

    [Fact]
    public async Task TheStockKeptInTableBarterWinsAtStart()
    {
        var env = new Env(Db(Shops));
        await env.Store.SaveAsync(new BarterStockRow("bt_normal", 0, 1));
        await env.Store.SaveAsync(new BarterStockRow("bt_normal", 1, 4)); // not limited any more: deleted
        await NpcBarter.StartAsync(env.World);
        Assert.Equal(1u, env.Npc("bt_normal").BarterStockOf(0));
        Assert.Equal([new BarterStockRow("bt_normal", 0, 1)], await env.Store.LoadAllAsync());

        var p = env.AddPlayer(out var client);
        env.Give(p, RedPotion, 4);
        env.Run(() => ScriptUnits.CallShop(env.Map, p, env.Npc("bt_normal"), 0));
        Assert.Equal(1u, client.Of<ZcNpcBarterMarketIteminfo>().Single().Items[0].Amount);
        Assert.Equal(NpcBarter.FailStockEmpty, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 2)], extended: false)));
        Assert.Equal((byte)0, env.Run(() => NpcBarter.Buy(env.Map, p, [new(0, 1)], extended: false)));
        await NpcBarter.FlushAsync(env.World);
        Assert.Equal([new BarterStockRow("bt_normal", 0, 0)], await env.Store.LoadAllAsync());
    }

    [Fact]
    public void ADuplicateUniqueNameIsRenamed()
    {
        // npc_parsename: a script NPC already has the barter's name, so the barter gets 1_-1_0_0
        var data = new Env(Db(Shops)).Data;
        var w = new GameWorld(data, new ManualClock(0)) { RunActors = false, SpawnMobs = false };
        w.AddNpc(new NpcSpawn { Subtype = NpcSubtype.Script, Map = "-", X = 0, Y = 0, Name = Encoding.Latin1.GetBytes("x"), ExName = "bt_normal", Class = -1 });
        var log = new List<string>();
        var made = NpcBarter.CreateNpcs(w, log.Add);
        Assert.Equal(["1_-1_0_0", "bt_ext"], made.Select(n => n.ExName));
        Assert.Contains("npc_parsename: Duplicate unique name. Renaming 'bt_normal' to '1_-1_0_0'.", log);
    }
}
