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
}
