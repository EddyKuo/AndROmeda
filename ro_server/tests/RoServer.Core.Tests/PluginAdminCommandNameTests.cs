// ro_server's own GM commands for the L2 plugin folders (Game API 0.55, Core/Data/AtCommandNames.RoServerOnly): they
// exist like rAthena's names, so conf/groups.yml can give them to a group by name (pc_groups.cpp:32-41 drops a group
// whose Commands name a command that does not exist), a plugin cannot take the name, and @commands does not list them.
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class PluginAdminCommandNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ro_groups_" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void GroupsYmlCanGiveThePluginCommandsByName()
    {
        Directory.CreateDirectory(Path.Combine(_root, "conf"));
        File.WriteAllText(Path.Combine(_root, "conf", "atcommands.yml"), "Header:\n  Type: ATCOMMAND_DB\n  Version: 1\n");
        File.WriteAllText(Path.Combine(_root, "conf", "groups.yml"), """
            Header:
              Type: PLAYER_GROUP_DB
              Version: 1
            Body:
              - Id: 0
                Name: Player
                Level: 0
              - Id: 3
                Name: Script Manager
                Level: 1
                Commands:
                  plugins: true
                  reloadplugin: true
            """);
        var groups = PlayerGroupDb.Load(new RathenaPaths(_root, Path.Combine(_root, "import")));
        Assert.True(groups.CanUseCommand(3, "reloadplugin", charCommand: false));
        Assert.True(groups.CanUseCommand(3, "plugins", charCommand: false));
        Assert.False(groups.CanUseCommand(3, "unloadplugin", charCommand: false));
        Assert.False(groups.CanUseCommand(0, "plugins", charCommand: false));
        Assert.True(groups.CommandExists("loadplugin"));
    }

    [Fact]
    public void TheNamesAreTakenButNotListedAsRathenaCommands()
    {
        foreach (var name in AtCommandNames.RoServerOnly)
        {
            Assert.True(AtCommandNames.Exists(name));
            Assert.DoesNotContain(name, AtCommandNames.All);
        }
        var table = new PluginCommandTable();
        Assert.Throws<InvalidOperationException>(() => table.Add(new PluginCommandEntry("reloadplugin", [99], [], "p", _ => default!)));
    }
}
