// tail51: the GM command log. Expected behaviour follows rathena (commit 1c33058), GPL-3.0: log.cpp:341-375
// (log_atcommand), 593-700 (log_config_read: log_commands), pc_groups.cpp:111-123 (LogCommands, default false, not
// inherited), pc.cpp:13179-13181 (pc_should_log_commands).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class AtCommandLogTests
{
    [Fact]
    public void LogCommandsComesFromEachGroup()
    {
        var groups = PlayerGroupDb.Load(TestData.Paths);
        Assert.False(groups.ShouldLogCommands(0)); // Player
        Assert.False(groups.ShouldLogCommands(1)); // Super Player
        Assert.True(groups.ShouldLogCommands(2)); // Support: LogCommands: true
        Assert.False(groups.ShouldLogCommands(5)); // VIP
        Assert.True(groups.ShouldLogCommands(99)); // Admin
        Assert.False(groups.ShouldLogCommands(12345)); // no such group
        Assert.False(new PlayerGroupDb().ShouldLogCommands(99)); // groups.yml not loaded
    }

    [Fact]
    public void LogAthenaConfTurnsTheCommandLogOn()
    {
        Assert.True(LogConfig.Load(TestData.Paths).Commands); // conf/log_athena.conf: log_commands: yes
        Assert.False(LogConfig.Off.Commands);
    }

    private static (GameWorld World, MemoryAtCommandLogStore Store) World(bool logCommands)
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            Groups = PlayerGroupDb.Load(TestData.Paths), Log = new LogConfig { Commands = logCommands },
        };
        var store = new MemoryAtCommandLogStore();
        var w = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false, AtCommandLogStore = store };
        return (w, store);
    }

    private static Player Pc(int group, string name = "Logger51") =>
        new(new FakeClient(), 2_400_001, group, new CharacterRow { CharId = 400_001, AccountId = 2_400_001, Name = name });

    [Fact]
    public async Task OnlyAGroupWithLogCommandsWhileLogCommandsIsOn()
    {
        var (w, store) = World(logCommands: true);
        AtCommandLog.Write(w, Pc(99), "@speed 100");
        AtCommandLog.Write(w, Pc(0), "@noask");
        await AtCommandLog.FlushAsync(w);
        var row = Assert.Single(store.Rows);
        Assert.Equal((2_400_001, 400_001, "Logger51", "", "@speed 100"), (row.AccountId, row.CharId, row.CharName, row.Map, row.Command));

        var (off, offStore) = World(logCommands: false);
        AtCommandLog.Write(off, Pc(99), "@speed 100");
        await AtCommandLog.FlushAsync(off);
        Assert.Empty(offStore.Rows);
    }

    [Fact]
    public async Task TheCommandIsCutAt255Bytes()
    {
        // safestrnlen(message, 255) (log.cpp:355)
        var (w, store) = World(logCommands: true);
        AtCommandLog.Write(w, Pc(99), "@broadcast " + new string('x', 400));
        await AtCommandLog.FlushAsync(w);
        Assert.Equal(255, Assert.Single(store.Rows).Command.Length);
    }
}
