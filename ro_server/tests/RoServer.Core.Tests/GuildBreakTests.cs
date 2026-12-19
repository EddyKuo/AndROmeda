// guild_break's steps between the member check and intif_guild_break (rathena src/map/guild.cpp:2321-2362, commit
// 1c33058): the guildlock map flag (msg 228), the guild's instance (instance_block_leave, else instance_destroy) and
// the master's guild-bound items (BOUND_ITEMS). Also guild_create without the Emperium check (ACMD_FUNC(guild),
// src/map/atcommand.cpp:3994-3997). Local batch 28.
using RoServer.Core.Data;
using RoServer.Core.Instances;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class GuildBreakTests
{
    private static MapCells Open(string name) => new(name, 30, 30, new byte[30 * 30]);

    /// <summary>Maps prt and 1@tst, instance "Test Dungeon"; battle settings from conf, or only the given ones.</summary>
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
        world.Guilds.Store = new MemoryGuildStore();
        return world;
    }

    private static void PumpAll(GameWorld world)
    {
        for (var i = 0; i < 20; i++)
        {
            var ran = world.Instances.Actor.Pump();
            foreach (var name in new[] { "prt", "1@tst", "0001#000001", "0001#000002" })
                if (world.Map(name) is { } m) ran += m.Actor.Pump();
            if (ran == 0) return;
        }
    }

    private static Player Online(GameWorld world, int charId, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"G{charId}", LastMap = "prt", LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100,
        };
        var p = new Player(client, row.AccountId, 0, row);
        Assert.True(world.TryAddOnline(p));
        var m = world.Map("prt")!;
        m.Actor.Post(() => m.Add(p));
        m.Actor.Pump();
        return p;
    }

    /// <summary>guild_create without the Emperium check, then the char side's answer.</summary>
    private static async Task<int> Create(GameWorld world, Player p, string name)
    {
        Assert.True(world.Guilds.Create(p, name, emperiumCheck: false));
        await TestWait.Until(() => (p.Character.GuildId ?? 0) != 0, between: () => PumpAll(world));
        PumpAll(world);
        var id = p.Character.GuildId ?? 0;
        Assert.True(id > 0);
        return id;
    }

    [Fact]
    public async Task CreateWithoutTheEmperiumCheckStillUsesUpAnEmperiumThePlayerHas()
    {
        var world = NewWorld();
        var a = Online(world, 160101, out var ca);
        Assert.False(world.Guilds.Create(a, "NoEmp"));
        Assert.Contains(ca.Of<ZcResultMakeGuild>(), r => r.Result == 3); // item required
        await Create(world, a, "NoEmp");
        Assert.Contains(ca.Of<ZcResultMakeGuild>(), r => r.Result == 0);

        // guild_created checks battle_config.guild_emperium_check again, after @guild restored it
        var b = Online(world, 160102, out _);
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = 714, Amount = 2 });
        await Create(world, b, "WithEmp");
        Assert.Equal(1, InventoryOps.Count(b, 714));
        Assert.False(world.Guilds.Create(b, "Again", emperiumCheck: false)); // already in a guild
    }

    [Fact]
    public async Task AGuildlockMapRefusesTheBreak()
    {
        var world = NewWorld();
        var a = Online(world, 160111, out var ca);
        var id = await Create(world, a, "Locked");
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 1;
        ca.Clear();
        Assert.False(world.Guilds.Break(a, "Locked"));
        var msg = world.Data.Msg(228); // Guild modification is disabled on this map.
        Assert.Contains(ca.Of<ZcNotifyPlayerchat>(), m => System.Text.Encoding.Latin1.GetString(m.Message).TrimEnd('\0') == msg);
        Assert.Empty(ca.Of<ZcAckDisorganizeGuildResult>());
        Assert.Equal(id, a.Character.GuildId);
        world.MapFlags.Values[("prt", MapFlags.GuildLock)] = 0;
        Assert.True(world.Guilds.Break(a, "Locked"));
        Assert.Contains(ca.Of<ZcAckDisorganizeGuildResult>(), r => r.Result == 0);
        Assert.Null(world.Guilds.Find(id));
    }

    [Fact]
    public async Task AGuildInstanceBlocksTheBreakWhenInstanceBlockLeaveIsOn()
    {
        var world = NewWorld(); // conf/battle/instance.conf: instance_block_leave yes
        var a = Online(world, 160121, out var ca);
        var id = await Create(world, a, "InstBlock");
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild);
        Assert.True(instance > 0);
        PumpAll(world);
        ca.Clear();
        Assert.False(world.Guilds.Break(a, "InstBlock"));
        Assert.Empty(ca.Of<ZcAckDisorganizeGuildResult>());
        Assert.NotNull(world.Guilds.Find(id));
        Assert.False(world.Instances.Get(instance)!.Destroyed);
    }

    [Fact]
    public async Task WithoutInstanceBlockLeaveTheBreakDestroysTheGuildInstance()
    {
        var world = NewWorld(new() { ["instance_block_leave"] = 0, ["guild_emperium_check"] = 1 });
        var a = Online(world, 160131, out var ca);
        var id = await Create(world, a, "InstGone");
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Guild);
        Assert.True(instance > 0);
        PumpAll(world);
        Assert.True(world.Guilds.Break(a, "InstGone"));
        PumpAll(world);
        Assert.Contains(ca.Of<ZcAckDisorganizeGuildResult>(), r => r.Result == 0);
        Assert.True(world.Instances.Get(instance) is null or { Destroyed: true });
    }

    [Fact]
    public async Task BreakingDeletesTheMastersGuildBoundItems()
    {
        var world = NewWorld();
        var a = Online(world, 160141, out var ca);
        await Create(world, a, "Bound");
        a.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 3, Bound = 2 }); // BOUND_GUILD
        a.Inventory.Add(new InventoryItem { Index = 1, NameId = 501, Amount = 4, Bound = 0 });
        a.Inventory.Add(new InventoryItem { Index = 2, NameId = 502, Amount = 1, Bound = 4 }); // BOUND_CHAR stays
        ca.Clear();
        Assert.True(world.Guilds.Break(a, "Bound"));
        Assert.Equal([1, 2], a.Inventory.Select(i => i.Index).Order().ToArray());
        var del = Assert.Single(ca.Of<ZcDeleteItemFromBody>());
        Assert.Equal((1, 2, 3), ((int)del.DeleteType, (int)del.Index, (int)del.Count)); // pc_delitem(..., 0, 1, LOG_TYPE_BOUND_REMOVAL)
    }
}
