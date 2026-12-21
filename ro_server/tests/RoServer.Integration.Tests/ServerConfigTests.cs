using RoServer.Bootstrap;
using RoServer.Core.Data;

namespace RoServer.Integration.Tests;

public sealed class ServerConfigTests
{
    // A walk once passed a relative path from another folder and the tool wrote its test account to the live database.
    [Fact]
    public void AMissingConfigurationFileIsAnErrorNotTheDefaults()
    {
        var ex = Assert.Throws<FileNotFoundException>(() => ServerConfig.Load("no/such/ro_server.json"));
        Assert.Contains("ro_server.json", ex.Message);
    }

    [Fact]
    public void SizesAreKeptInTheirRange()
    {
        var d = new ServerConfig().Limits;
        Assert.Equal((600, 600, 40, 1000), (d.MaxStorage, d.MaxGuildStorage, d.MaxFriends, d.MaxRateCommand));
        var big = new ServerConfig { MaxStorage = 99999, MaxGuildStorage = 99999, MaxFriends = 99999, MaxRateCommand = int.MaxValue }.Limits;
        Assert.Equal((32767, 32767, 200, 100_000), (big.MaxStorage, big.MaxGuildStorage, big.MaxFriends, big.MaxRateCommand));
        var small = new ServerConfig { MaxStorage = -1, MaxGuildStorage = 0, MaxFriends = 0, MaxRateCommand = 0 }.Limits;
        Assert.Equal((1, 100, 1, 1), (small.MaxStorage, small.MaxGuildStorage, small.MaxFriends, small.MaxRateCommand));
    }

    // The shipped files must leave a new character as it was before these were settings.
    [Fact]
    public void TheShippedCharacterSettingsAreTheDefaults()
    {
        var config = ServerConfig.Load(null);
        var c = CharConf.Load(new RathenaPaths(config.Resolve(config.RathenaPath), config.Resolve("data/import")));
        Assert.Equivalent(CharConf.Default, c, strict: true);
    }
}
