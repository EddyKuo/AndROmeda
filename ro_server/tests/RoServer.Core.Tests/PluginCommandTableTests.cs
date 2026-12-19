// L2 plugin commands in the group database (code review §5 Wave 3, Data/PluginCommands.cs): while registered they exist
// for is_atcommand, groups.yml all_commands or the plugin's groups decide who may use them, they show up in the
// suggestions, and they can never take a rAthena name. With none registered nothing changes.
using RoServer.Core.Data;
using RoServer.GameApi;

namespace RoServer.Core.Tests;

public sealed class PluginCommandTableTests
{
    private static PluginCommandEntry Entry(string name, int[] groups, int[]? charGroups = null) =>
        new(name, groups, charGroups ?? [], "test", _ => Task.FromResult(CommandResult.Ok));

    [Fact]
    public void APluginCommandExistsWhileRegisteredAndFollowsItsGroups()
    {
        var groups = PlayerGroupDb.Load(TestData.Paths);
        Assert.False(groups.CommandExists("plugintest"));
        Assert.False(groups.CanUseCommand(2, "plugintest", charCommand: false));

        using (groups.PluginCommands.Add(Entry("plugintest", [2])))
        {
            Assert.True(groups.CommandExists("plugintest"));
            Assert.True(groups.CommandExists("PluginTest")); // atcommand_db is a stridb
            Assert.True(groups.CanUseCommand(2, "plugintest", charCommand: false));    // the plugin's group
            Assert.False(groups.CanUseCommand(2, "plugintest", charCommand: true));    // no CharGroups
            Assert.False(groups.CanUseCommand(0, "plugintest", charCommand: false));
            Assert.False(groups.CanUseCommand(10, "plugintest", charCommand: false));  // groups.yml gives 10 no all_commands
            Assert.True(groups.CanUseCommand(99, "plugintest", charCommand: true));    // all_commands (groups.yml)
            Assert.Equal(["plugintest"], groups.PluginCommands.Names);
        }
        Assert.False(groups.CommandExists("plugintest"));
        Assert.True(groups.PluginCommands.IsEmpty);
    }

    [Fact]
    public void RathenaNamesAndTakenNamesAreRefused()
    {
        var table = new PluginCommandTable();
        Assert.Throws<InvalidOperationException>(() => table.Add(Entry("heal", [99]))); // the alias check is the plugin host's (ContentSetup.CheckCommand)
        using var first = table.Add(Entry("plugintest", [99]));
        var ex = Assert.Throws<InvalidOperationException>(() => table.Add(Entry("PLUGINTEST", [99])));
        Assert.Contains("registered by test", ex.Message);
        first.Dispose();
        first.Dispose(); // twice is harmless
        using var again = table.Add(Entry("plugintest", [99]));
        Assert.True(table.Contains("plugintest"));
    }

    [Fact]
    public void SuggestionsListPluginCommandsOnlyWhileTheyAreRegistered()
    {
        var bc = BattleConfig.Load(TestData.Paths);
        Assert.True(bc.Set("feature.atcommand_suggestions", "on"));
        var groups = PlayerGroupDb.Load(TestData.Paths);
        bool All(string _) => true;
        var before = AtCommandSuggestions.Suggest(bc, groups, "monst", All, "Maybe you meant: ");
        Assert.Null(AtCommandSuggestions.Suggest(bc, groups, "plugint", All, "Maybe you meant: "));

        using (groups.PluginCommands.Add(Entry("plugintest", [99])))
        {
            Assert.Equal("Maybe you meant: \nplugintest ", AtCommandSuggestions.Suggest(bc, groups, "plugint", All, "Maybe you meant: "));
            Assert.Equal(before, AtCommandSuggestions.Suggest(bc, groups, "monst", All, "Maybe you meant: "));
        }
        Assert.Null(AtCommandSuggestions.Suggest(bc, groups, "plugint", All, "Maybe you meant: "));
    }
}
