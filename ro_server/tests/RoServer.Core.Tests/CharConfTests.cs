using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Protocol;
using Xunit;

namespace RoServer.Core.Tests;

/// <summary>Data/CharConf.cs (char_athena.conf, inter_athena.conf) and the sizes of ServerLimits.</summary>
public sealed class CharConfTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("charconf").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private RathenaPaths Files(string character, string importCharacter = "", string inter = "")
    {
        Directory.CreateDirectory(Path.Combine(_dir, "ra", "conf"));
        Directory.CreateDirectory(Path.Combine(_dir, "import", "conf"));
        File.WriteAllText(Path.Combine(_dir, "ra", "conf", "char_athena.conf"), character);
        File.WriteAllText(Path.Combine(_dir, "ra", "conf", "inter_athena.conf"), inter);
        File.WriteAllText(Path.Combine(_dir, "import", "conf", "char_conf.txt"), importCharacter);
        return new RathenaPaths(Path.Combine(_dir, "ra"), Path.Combine(_dir, "import"));
    }

    [Fact]
    public void TheImportWinsAndAbsentKeysKeepTheDefaults()
    {
        var c = CharConf.Load(Files(
            "// start_zeny: 7\nstart_zeny: 5\nstart_point: iz_int,18,26:iz_int01,18,26\nmail_return_days: 20\n",
            "start_zeny: 5000\nstart_point: prontera,156,191\nstart_items: 501,10,0:1201,1,2\nchar_del_delay: 0\n",
            "start_status_points: 100\nparty_share_level: 30\n"));
        Assert.Equal(5000, c.StartZeny);
        Assert.Equal([new StartPoint("prontera", 156, 191)], c.StartPoints);
        Assert.Equal([new StartItemSetting(501, 10, 0), new StartItemSetting(1201, 1, 2)], c.StartItems);
        Assert.Equal((0, 20, 15), (c.DeleteDelaySeconds, c.MailReturnDays, c.MailDeleteDays));
        Assert.Equal((100, 30), (c.StartStatusPoints, c.PartyShareLevel));
        Assert.Equal(CharConf.Default.StartPointsDoram, c.StartPointsDoram);
        Assert.Equal(4, c.NameMinLength);
    }

    [Fact]
    public void WrongEntriesAreReportedAndLeftOut()
    {
        var warnings = new List<string>();
        var c = CharConf.Load(Files("start_point: nowhere,1,1\nstart_items: 1201,1,2:99,1,0:abc\nstart_zeny: lots\nchar_name_min_length: 0\n"),
            m => m == "iz_int", id => id == 1201, warnings.Add);
        Assert.Equal(CharConf.Default.StartPoints, c.StartPoints); // a character has to start somewhere
        Assert.Equal([new StartItemSetting(1201, 1, 2)], c.StartItems);
        Assert.Equal((0, 4), (c.StartZeny, c.NameMinLength));
        Assert.Equal(5, warnings.Count);
    }

    [Fact]
    public void NoStartItemsIsAChoice() => Assert.Empty(CharConf.Load(Files("start_items: 1201,1,2\n", "start_items: \n")).StartItems);

    [Fact]
    public void TheGuildStorageGrowsInFiveStepsToItsSize()
    {
        var g = new Guild();
        g.SkillLv[16] = 1;
        Assert.Equal((200, 380), (GuildStorage.MaxFor(g), GuildStorage.MaxFor(g, 1500)));
        g.SkillLv[16] = 5;
        Assert.Equal((600, 1500), (GuildStorage.MaxFor(g), GuildStorage.MaxFor(g, 1500)));
    }

    [Fact]
    public void MailDaysAreTheSettingAndZeroIsNever()
    {
        var mail = new MailMessage { Time = 1000, Type = Mail.InboxNormal };
        Assert.Equal(1000 + 3 * 86400L, Mail.ScheduledDeletion(mail, 3, 1));
        Assert.Equal(0, Mail.ScheduledDeletion(mail, 0, 1));
    }

    [Fact]
    public void TheStorageSizeIsASettingAndALoweredOneLosesNothing()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out var client);
        env.Data.Limits = new ServerLimits { MaxStorage = 2 };
        StorageState.Of(p).Load(Enumerable.Range(0, 3).Select(i => new InventoryItem { NameId = 909, Amount = 1, Index = i, Bound = (byte)0, UniqueId = i + 1 }));
        Assert.Equal(0, env.Run(() => Storage.Open(p, env.Data)));
        Assert.Equal((ushort)2, client.Of<ZcNotifyStoreitemCountinfo>().Last().MaxAmount);
        var it = env.Give(p, 909, 1);
        env.Run(() => Storage.Add(env.Map, p, it.Index + 2, 1)); // full
        Assert.Equal(3, StorageState.Of(p).Items.Count);
        env.Run(() => Storage.Get(env.Map, p, 3, 1)); // slot 2, past the size
        Assert.Equal(2, StorageState.Of(p).Items.Count);
    }

    [Fact]
    public void AStorageTooLargeForOnePacketIsListedInParts()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out var client);
        env.Data.Limits = new ServerLimits { MaxStorage = ServerLimits.StorageCap };
        StorageState.Of(p).Load(Enumerable.Range(0, ServerLimits.StorageCap).Select(i => new InventoryItem { NameId = 909, Amount = 1, Index = i, UniqueId = i + 1 }));
        env.Run(() => Storage.Open(p, env.Data));
        var lists = client.Of<ZcInventoryItemlistNormal>().ToList();
        Assert.Equal(Enumerable.Range(1, ServerLimits.StorageCap), lists.SelectMany(l => l.Items).Select(i => (int)i.Index));
        Assert.All(lists, l => Assert.InRange(l.Items.Count * EquipitemInfo.Size + 5, 0, ushort.MaxValue)); // also true for equipment
    }
}
