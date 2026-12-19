// clan_member_join / clan_member_leave with a clan instance (rathena src/map/clan.cpp:169-171, 191-193, commit
// 1c33058): instance_block_invite refuses the join and instance_block_leave the leave while the clan has an IM_CLAN
// instance; with the options off both go through. Live batch 43.
using RoServer.Core.Data;
using RoServer.Core.Instances;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class ClanInstanceTests
{
    private static MapCells Open(string name) => new(name, 30, 30, new byte[30 * 30]);

    /// <summary>Maps prt and 1@tst, instance "Test Dungeon", clans 1 and 2; battle settings from conf, or only the given ones.</summary>
    private static GameWorld NewWorld(Dictionary<string, int>? battle = null)
    {
        var maps = new Dictionary<string, MapCells> { ["prt"] = Open("prt"), ["1@tst"] = Open("1@tst") };
        var db = new InstanceDb();
        db.Add(new InstanceData { Id = 7, Name = "Test Dungeon", Limit = 60, Timeout = 30, EnterMap = "1@tst", EnterX = 10, EnterY = 10 });
        var data = TestData.Data();
        var bc = battle is null ? data.Battle : BattleConfig.FromValues(new Dictionary<string, int>(battle));
        var world = new GameWorld(new GameData
        {
            Items = data.Items, Maps = maps, Jobs = data.Jobs, Refine = data.Refine, Battle = bc, Status = data.Status,
            Mobs = data.Mobs, InstanceDb = db, Messages = data.Messages,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        world.Instances.MapIdOf = name => name switch { "prt" => 0, "1@tst" => 1, _ => -1 };
        world.Clans.Load([
            new Clan { Id = 1, Name = "Swordman Clan", Master = "Raffam Oranpere", Map = "prontera", MaxMember = 500 },
            new Clan { Id = 2, Name = "Arcwand Clan", Master = "Devon Aire", Map = "geffen", MaxMember = 500 },
        ]);
        return world;
    }

    private static void PumpAll(GameWorld world)
    {
        for (var i = 0; i < 20; i++)
        {
            var ran = world.Instances.Actor.Pump();
            foreach (var name in new[] { "prt", "1@tst", "0001#000001" })
                if (world.Map(name) is { } m) ran += m.Actor.Pump();
            if (ran == 0) return;
        }
    }

    private static Player Online(GameWorld world, int charId, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"C{charId}", LastMap = "prt", LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100,
        };
        var p = new Player(client, row.AccountId, 0, row);
        Assert.True(world.TryAddOnline(p));
        var m = world.Map("prt")!;
        m.Actor.Post(() => m.Add(p));
        m.Actor.Pump();
        return p;
    }

    /// <summary>a joins clan 1 and makes its instance; b is outside the clan.</summary>
    private static (Player A, FakeClient Ca, Player B, FakeClient Cb, int Id) WithInstance(GameWorld world)
    {
        var a = Online(world, 150101, out var ca);
        var b = Online(world, 150102, out var cb);
        Assert.True(world.Clans.Join(a, 1));
        var id = world.Instances.Create(1, "Test Dungeon", InstanceMode.Clan);
        PumpAll(world);
        Assert.True(id > 0, $"instance_create returned {id}");
        ca.Clear();
        cb.Clear();
        return (a, ca, b, cb, id);
    }

    [Fact]
    public void WithTheBlocksOnAClanWithAnInstanceTakesNobodyInAndLetsNobodyOut()
    {
        var world = NewWorld(); // conf/battle/instance.conf: instance_block_invite yes, instance_block_leave yes
        var (a, ca, b, cb, _) = WithInstance(world);

        Assert.False(world.Clans.Join(b, 1)); // clan.cpp:169-171
        Assert.Equal(0, b.Character.ClanId ?? 0);
        Assert.Empty(cb.Of<ZcClaninfo>());
        Assert.True(world.Clans.Join(b, 2)); // another clan without an instance

        Assert.False(world.Clans.Leave(a)); // clan.cpp:191-193
        Assert.Equal(1, a.Character.ClanId);
        Assert.Empty(ca.Of<ZcAckClanLeave>());
        Assert.Equal(1, world.Clans.OnlineCount(1));
    }

    [Fact]
    public void WithTheBlocksOffAClanWithAnInstanceTakesMembersInAndOut()
    {
        var world = NewWorld(new() { ["instance_block_invite"] = 0, ["instance_block_leave"] = 0 });
        var (a, ca, b, cb, _) = WithInstance(world);

        Assert.True(world.Clans.Join(b, 1));
        Assert.Equal(1, b.Character.ClanId);
        Assert.Single(cb.Of<ZcClaninfo>());
        Assert.Equal(2, world.Clans.OnlineCount(1));

        Assert.True(world.Clans.Leave(a));
        Assert.Equal(0, a.Character.ClanId);
        Assert.Single(ca.Of<ZcAckClanLeave>());
        Assert.Equal(1, world.Clans.OnlineCount(1));
    }

    [Fact]
    public void OnceTheInstanceIsGoneTheBlocksNoLongerApply()
    {
        var world = NewWorld();
        var (a, _, b, _, id) = WithInstance(world);
        Assert.True(world.Instances.Destroy(id));
        PumpAll(world);

        Assert.True(world.Clans.Join(b, 1));
        Assert.True(world.Clans.Leave(a));
    }
}
