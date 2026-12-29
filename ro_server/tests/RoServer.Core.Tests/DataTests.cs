using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class DataTests
{
    [Fact]
    public void RenewalMapCacheOverridesTheBaseOne()
    {
        // prontera is only in db/re/map_cache.dat; the base cache has the pre-renewal maps.
        var prontera = TestData.Maps["prontera"];
        Assert.Equal((312, 392), (prontera.Width, prontera.Height));
        Assert.True(prontera.Walkable(156, 191));
        Assert.False(prontera.Walkable(158, 195)); // fountain wall
        Assert.True(TestData.Maps.Count > 1000);
    }

    [Fact]
    public void ItemDbFollowsImportsAndParsesEquipment()
    {
        var knife = TestData.Items.Get(1201)!;
        Assert.Equal("Knife", knife.AegisName);
        Assert.Equal(ItemType.Weapon, knife.Type);
        Assert.Equal(EquipPos.HandR, knife.Locations);
        Assert.Equal(400, knife.Weight);
        var shirt = TestData.Items.Get("Cotton_Shirt")!;
        Assert.Equal(EquipPos.Armor, shirt.Locations);
        Assert.Same(shirt, TestData.Items.Get(2301));
        Assert.True(TestData.Items.Count > 20000);
    }

    [Fact]
    public void ImportFolderOverridesRathenaEntries()
    {
        var dir = Directory.CreateTempSubdirectory("ro-import-");
        try
        {
            Directory.CreateDirectory(Path.Combine(dir.FullName, "db"));
            File.WriteAllText(Path.Combine(dir.FullName, "db", "item_db.yml"), """
                Header:
                  Type: ITEM_DB
                  Version: 3
                Body:
                  - Id: 1201
                    Weight: 10
                  - Id: 990001
                    AegisName: Test_Item
                    Name: Test Item
                    Type: Etc
                """);
            var items = ItemDb.Load(new RathenaPaths(TestData.Paths.Root, dir.FullName));
            Assert.Equal(10, items.Get(1201)!.Weight);
            Assert.Equal("Knife", items.Get(1201)!.AegisName); // fields not listed are kept
            Assert.Equal(ItemType.Etc, items.Get("Test_Item")!.Type);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    /// <summary>itemdb.cpp ItemDatabase::loadingFinished: a price that is not given is based off the other one.</summary>
    [Fact]
    public void APriceThatIsNotGivenComesFromTheOther()
    {
        var dir = Directory.CreateTempSubdirectory("ro-import-");
        try
        {
            Directory.CreateDirectory(Path.Combine(dir.FullName, "db"));
            string Entry(int id, string fields) => $"  - Id: {id}\n    AegisName: Test_{id}\n    Name: Test\n{fields}";
            // White Potion (504): Buy 1200 and Red Potion (501): Buy 10 in re/item_db_usable.yml, without a Sell.
            File.WriteAllText(Path.Combine(dir.FullName, "db", "item_db.yml"),
                "Header:\n  Type: ITEM_DB\n  Version: 3\nBody:\n" +
                "  - Id: 504\n    Buy: 100\n" +
                "  - Id: 501\n    Weight: 10\n" +
                "  - Id: 502\n    Sell: 40\n" +
                Entry(990001, "    Sell: 10\n") +
                Entry(990002, "    Buy: 10\n    Sell: 9\n") +
                Entry(990003, "    Buy: 124\n    Sell: 75\n") +
                Entry(990004, ""));
            var items = ItemDb.Load(new RathenaPaths(TestData.Paths.Root, dir.FullName));
            var usual = TestData.Items.Get(501)!;
            (int Buy, int Sell) Price(int id) => (items.Get(id)!.Buy, items.Get(id)!.Sell);
            Assert.Equal((100, 50), Price(504)); // it stayed at 600: bought for 100 and sold for 600
            Assert.True(usual.Sell > 0);
            Assert.Equal((usual.Buy, usual.Sell), Price(501));
            Assert.Equal((80, 40), Price(502));
            Assert.Equal((20, 10), Price(990001));
            Assert.Equal((10, 1), Price(990002));
            Assert.Equal((124, 75), Price(990003));
            Assert.Equal((0, 0), Price(990004));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
