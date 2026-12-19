// conf/groups.yml Commands and CharCommands (Core/Data/PlayerGroupDb.cs) with rathena's own groups.yml and
// atcommands.yml. rathena src/map/pc_groups.cpp:20-64, 236-252, 325-343, src/map/atcommand.cpp:185-194, 11501-11816
// (atcommand_base), 11837-11840 (atcommand_exists) (commit 1c33058).
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class PlayerGroupCommandTests
{
    private static readonly PlayerGroupDb Groups = PlayerGroupDb.Load(TestData.Paths);

    [Fact]
    public void ThePlayerGroupHasOnlyItsTwoCommands()
    {
        Assert.True(Groups.CanUseCommand(0, "changedress", charCommand: false));
        Assert.True(Groups.CanUseCommand(0, "Resurrect", charCommand: false)); // can_use_command lowers the name
        Assert.False(Groups.CanUseCommand(0, "item", charCommand: false));
        Assert.False(Groups.CanUseCommand(0, "autotrade", charCommand: false)); // Super Player (group 1) has it
        Assert.False(Groups.CanUseCommand(0, "changedress", charCommand: true)); // no CharCommands
    }

    [Fact]
    public void AnAliasStandsForItsCommandAndInheritanceAddsTheParentsCommands()
    {
        Assert.Equal("autotrade", Groups.CheckAlias("at"));
        Assert.True(Groups.CanUseCommand(1, "at", charCommand: false));
        Assert.True(Groups.CanUseCommand(1, "changedress", charCommand: false)); // Inherit: Player
        Assert.True(Groups.CanUseCommand(2, "autotrade", charCommand: false)); // Support inherits Super Player
        Assert.False(Groups.CanUseCommand(2, "monster", charCommand: false));
    }

    [Fact]
    public void CharCommandsAreTheirOwnList()
    {
        // Event Manager (4): @monster and @item, #item but not #monster
        Assert.True(Groups.CanUseCommand(4, "monster", charCommand: false));
        Assert.True(Groups.CanUseCommand(4, "monsterbig", charCommand: false));
        Assert.True(Groups.CanUseCommand(4, "item", charCommand: true));
        Assert.False(Groups.CanUseCommand(4, "monster", charCommand: true));
    }

    [Fact]
    public void AllCommandsAllowsEverythingAndAnUnknownGroupNothing()
    {
        Assert.True(Groups.CanUseCommand(99, "reloadnpcfile", charCommand: false)); // all_commands
        Assert.True(Groups.CanUseCommand(99, "item", charCommand: true));
        Assert.False(Groups.CanUseCommand(55, "changedress", charCommand: false));
        Assert.True(new PlayerGroupDb().CanUseCommand(0, "item", charCommand: false)); // no groups.yml loaded: no limits
    }

    [Fact]
    public void TheCommandListIsRathenasAndAnAliasCountsAsTheCommand()
    {
        Assert.Equal(313, AtCommandNames.Count); // ACMD_DEF* lines of atcommand_basecommands
        Assert.True(Groups.CommandExists("monsterbig"));
        Assert.True(Groups.CommandExists("MapMove")); // stridb: no case
        Assert.True(Groups.CommandExists("rura")); // conf/atcommands.yml alias of mapmove
        Assert.True(Groups.CommandExists("macrochecker")); // rathena has it, ro_server's GmCommands does not
        Assert.False(Groups.CommandExists("notacommand"));
        Assert.False(Groups.CommandExists(""));
    }

    [Fact]
    public void AGroupListingAnUnknownCommandIsSkippedAtLoad()
    {
        var dir = Directory.CreateTempSubdirectory("ro-groups-");
        try
        {
            Directory.CreateDirectory(Path.Combine(dir.FullName, "conf"));
            File.WriteAllText(Path.Combine(dir.FullName, "conf", "groups.yml"), """
                Header:
                  Type: PLAYER_GROUP_DB
                  Version: 1
                Body:
                  - Id: 50
                    Name: Typo
                    Level: 5
                    Commands:
                      item: true
                      notacommand: true
                  - Id: 51
                    Name: Alias
                    Level: 5
                    Commands:
                      rura: true
                      Monster: true
                """);
            var db = PlayerGroupDb.Load(new RathenaPaths(TestData.Paths.Root, dir.FullName));
            // pc_groups.cpp:32-41 "Unknown atcommand: notacommand": parseBodyNode returns 0, the group is not added
            Assert.Null(db.Get(50));
            Assert.False(db.CanUseCommand(50, "item", charCommand: false));
            // an alias becomes its command, a command name keeps its case until util::tolower
            Assert.Equal(["mapmove", "monster"], db.Get(51)!.Commands);
            Assert.True(db.CanUseCommand(51, "warp", charCommand: false)); // another alias of mapmove
            Assert.True(db.CanUseCommand(0, "changedress", charCommand: false)); // rathena's own groups still load
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
