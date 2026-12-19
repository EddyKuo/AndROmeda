// db/battleground_db.yml with ro_server's import (data/import/db/battleground_db.yml): every queue the
// twRO client lists must resolve by name, or applying answers result 3 (invalid name, battleground.cpp bg_queue_join).
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class BattlegroundDbTests
{
    // twRO grf: data/luafiles514/lua files/entryqueue/entryqueuelist.lub (read by tools/datagen/build_appearance.py
    // read_battlegrounds; the client's /battleground window sends these names in CZ_REQ_ENTRY_QUEUE_APPLY).
    public static readonly TheoryData<string, int> TwroQueues = new()
    {
        { "Tierra Gorge", 1 },
        { "Flavius", 2 },
        { "KVM (Above Lv80)", 3 },
    };

    private static readonly Lazy<BattlegroundDb> Db = new(() => BattlegroundDb.Load(TestData.Paths, RathenaConstants.Jobs(TestData.Paths),
        m => TestData.Maps.TryGetValue(m, out var c) ? (c.Width, c.Height) : null));

    [Theory]
    [MemberData(nameof(TwroQueues))]
    public void EveryTwroQueueNameResolves(string name, int id)
    {
        var bg = Db.Value.ByName(name);
        Assert.NotNull(bg);
        Assert.Equal(id, bg!.Id);
    }

    [Fact]
    public void ImportRenamesOnlyTheName()
    {
        var kvm = Db.Value.Get(3)!;
        Assert.Equal("KVM (Above Lv80)", kvm.Name);
        Assert.Null(Db.Value.ByName("KVM (Level 80 and up)"));
        // The rest of rAthena's entry stays (upstream/rathena/db/battleground_db.yml Id 3: MinPlayers 5, MinLevel 80).
        Assert.Equal(5, kvm.RequiredPlayers);
        Assert.Equal("KVM (Level 60~79)", Db.Value.Get(4)!.Name);
    }
}
