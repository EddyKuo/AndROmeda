// R6-1 (918-code-review-and-refactor-plan.md §2.5.2): the server hands one service object for several Game API groups
// (GameApiFacade: Inventory and Storage are the same InventoryApiService; Party and Friend are Social). A plugin's API
// wraps each group once; the wrapper of one group must not come back for another, in either order.
using RoServer.GameApi;
using RoServer.Scripting.ContentHost;

namespace RoServer.Scripting.Tests;

/// <summary>One object behind Inventory and Storage, as GameApiFacade has it.</summary>
public interface IInventoryAndStorage : IInventoryApi, IStorageApi;

/// <summary>Reads the groups named in <see cref="Order"/> when it loads; what it got or what was thrown.</summary>
public sealed class GroupReaderPlugin : IRoPlugin
{
    public static string[] Order = [];
    public static readonly List<string> Got = [];

    public PluginMetadata Meta { get; } = new("groupreader", new Version(1, 0)) { Permissions = ["Inventory", "Storage", "Party", "Friend"] };

    public void Load(IPluginContext plugin)
    {
        Got.Clear();
        foreach (var group in Order)
        {
            try
            {
#pragma warning disable CS0618 // the obsolete groups stay until 1.0
                object g = group switch
                {
                    "Inventory" => plugin.Api.Inventory,
                    "Storage" => plugin.Api.Storage,
                    "Party" => plugin.Api.Party,
                    "Friend" => plugin.Api.Friend,
                    "Social" => plugin.Api.Social,
                    _ => throw new ArgumentException(group),
                };
#pragma warning restore CS0618
                Got.Add(g is null ? "null" : "ok");
            }
            catch (InvalidCastException)
            {
                Got.Add("InvalidCast");
            }
        }
    }

    public void Unload() { }
}

/// <summary>Declares the groups of IGameApi since 0.45 (R6-4).</summary>
public sealed class NewGroupsPlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("newgroups", new Version(1, 0)) { Permissions = ["Social", "Economy.*", "Social.Get"] };
    public void Load(IPluginContext plugin) { }
    public void Unload() { }
}

/// <summary>An id longer than plugin_kv.plugin_id (varchar(64)) (R6-4).</summary>
public sealed class LongIdPlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new(new string('p', 65), new Version(1, 0));
    public void Load(IPluginContext plugin) { }
    public void Unload() { }
}

/// <summary>Declares an operation the Game API does not have (R6-4).</summary>
public sealed class TypoPlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("typo", new Version(1, 0)) { Permissions = ["Inventory.Typo"] };
    public void Load(IPluginContext plugin) { }
    public void Unload() { }
}

[Collection(nameof(GroupReaderPlugin))]
public sealed class PluginApiGroupTests
{
    private static PluginHost NewHost()
    {
        var (game, gf) = FakeGroup.Create<IGameApi>();
        var (both, _) = FakeGroup.Create<IInventoryAndStorage>();
        var (social, _) = FakeGroup.Create<ISocialApi>();
        gf.Handlers["get_Dialog"] = _ => new FakeDialog();
        gf.Handlers["get_Events"] = _ => new FakeEvents();
        gf.Handlers["get_Inventory"] = _ => both;
        gf.Handlers["get_Storage"] = _ => both;
        gf.Handlers["get_Social"] = _ => social;
        gf.Handlers["get_Party"] = _ => social;
        gf.Handlers["get_Friend"] = _ => social;
        return new PluginHost(game, new FakePluginWorld(new FakeDialog()), _ => { }) { StopWait = TimeSpan.FromSeconds(5) };
    }

    [Theory]
    [InlineData("Inventory", "Storage")]
    [InlineData("Storage", "Inventory")]
    [InlineData("Party", "Social")]
    [InlineData("Social", "Party")]
    [InlineData("Party", "Friend")]
    public void TwoGroupsOfOneServiceAreBothUsable(string first, string second)
    {
        GroupReaderPlugin.Order = [first, second, first, second];
        using var host = NewHost();
        host.LoadPluginTypes("groupreader", [typeof(GroupReaderPlugin)]);
        Assert.Equal(["ok", "ok", "ok", "ok"], GroupReaderPlugin.Got);
    }

    [Fact]
    public void APluginMayDeclareSocialAndEconomy()
    {
        using var host = NewHost();
        host.LoadPluginTypes("newgroups", [typeof(NewGroupsPlugin)]);
        Assert.Contains("newgroups", host.Plugins.Keys);
    }

    [Fact]
    public void AnIdTooLongForTheStoreOrAnUnknownOperationIsRefused()
    {
        using var host = NewHost();
        var tooLong = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("longid", [typeof(LongIdPlugin)]));
        Assert.Contains(tooLong.Errors, e => e.Contains("65 characters (at most 64)", StringComparison.Ordinal));
        var typo = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("typo", [typeof(TypoPlugin)]));
        Assert.Contains(typo.Errors, e => e.Contains("no operation 'Typo'", StringComparison.Ordinal));
        Assert.Empty(host.Plugins);
    }
}
