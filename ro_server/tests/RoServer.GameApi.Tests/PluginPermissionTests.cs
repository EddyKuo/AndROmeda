// CallerKind.Plugin (Game API 0.55, 917-plugin-platform-architecture.md §11): a plugin may call only the areas it declared,
// and there what C# content may; a plugin command (the GM level of whoever typed it) also what that GM may. Dialog is
// always open, the declaration is checked when the plugin loads (Permissions.CheckGrant).
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class PluginPermissionTests
{
    [Theory]
    [InlineData(new string[0], "Player.Get", false)]
    [InlineData(new[] { "Player.Get" }, "Player.Get", true)]
    [InlineData(new[] { "Player.Get" }, "Player.AddZeny", false)]
    [InlineData(new[] { "Player" }, "Player.AddZeny", true)]
    [InlineData(new[] { "Player.*" }, "Player.AddZeny", true)]
    [InlineData(new[] { "Player" }, "Inventory.Give", false)]
    [InlineData(new[] { "*" }, "Inventory.Give", true)]
    [InlineData(new string[0], "Dialog.Say", true)] // a plugin NPC's dialog
    [InlineData(new[] { "Pla" }, "Player.Get", false)] // a group is a whole word
    public void APluginCallsOnlyWhatItDeclared(string[] grants, string operation, bool allowed) =>
        Assert.Equal(allowed, Permissions.Allowed(Caller.Plugin("p", grants), operation));

    [Fact]
    public void ADeclarationGivesNoMoreThanContentHas()
    {
        // Admin.Kick: content may not, so a plugin that declares everything may not either
        var content = new Caller(CallerKind.Content);
        Assert.False(Permissions.Allowed(content, "Admin.Kick"));
        Assert.False(Permissions.Allowed(Caller.Plugin("p", ["*"]), "Admin.Kick"));
        // a plugin command typed by a GM 99 adds what that GM may, inside the declaration
        Assert.True(Permissions.Allowed(Caller.Plugin("p", ["Admin"], gmLevel: 99, accountId: 5), "Admin.Kick"));
        Assert.False(Permissions.Allowed(Caller.Plugin("p", ["Player"], gmLevel: 99, accountId: 5), "Admin.Kick"));
        Assert.False(Permissions.Allowed(Caller.Plugin("p", ["Admin"], gmLevel: 1, accountId: 5), "Admin.Kick"));
    }

    [Theory]
    [InlineData("*", null)]
    [InlineData("Player", null)]
    [InlineData("Player.*", null)]
    [InlineData("Player.AddZeny", null)]
    [InlineData("Nothing", "no Game API group")]
    [InlineData("Player.", "expected")]
    [InlineData("Player.Add-Zeny", "expected")]
    public void TheDeclarationIsCheckedWhenThePluginLoads(string grant, string? error)
    {
        var why = Permissions.CheckGrant(grant);
        if (error is null) Assert.Null(why);
        else Assert.Contains(error, why);
    }

    [Fact]
    public void APluginCallerCarriesItsIdAndDeclaration()
    {
        var c = Caller.Plugin("sample", ["Player"], npcId: 7, accountId: 2, gmLevel: 10);
        Assert.Equal(CallerKind.Plugin, c.Kind);
        Assert.Equal("sample", c.PluginId);
        Assert.Equal(["Player"], c.PluginGrants);
        Assert.Equal((7, 2, 10), (c.NpcId, c.AccountId, c.GmLevel));
    }
}
