using System.Text;
// Differences live batch 32 found against the docker rAthena (rathena commit 1c33058).
//  - guild_member_added (src/map/guild.cpp:1105-1150) sends clif_guild_emblem_area before clif_guild_inviteack(2) and
//    before the guild info that carries the new member; ro_server posted the area packet to the map actor although
//    CZ_JOIN_GUILD already runs there, so ZC_CHANGE_GUILD came after ZC_ACK_REQ_JOIN_GUILD, ZC_GUILD_INFO and
//    ZC_MEMBERMGR_INFO.
//  - @mapinfo 2 lists map_data.npc[] in map_addnpc's swapped order; ro_server kept the load order inside each group.
//  - guild_expulsion (guild.cpp:1233-1235) cancels the expelled player's bound trade before intif_guild_leave, so on
//    one map ZC_CANCEL_EXCHANGE_ITEM comes before ZC_ACK_BAN_GUILD; ro_server posted the cancel to the target's map
//    actor even when the expel already ran there.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveCompare32Tests
{
    private static GameWorld World()
    {
        var data = TestData.Data();
        var world = new GameWorld(new GameData
        {
            Items = data.Items, Maps = new Dictionary<string, MapCells> { ["prt"] = new("prt", 30, 30, new byte[30 * 30]) },
            Jobs = data.Jobs, Refine = data.Refine, Battle = data.Battle, Status = data.Status, Mobs = data.Mobs,
            Messages = data.Messages,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        world.Guilds.Store = new MemoryGuildStore();
        world.Guilds.StorageStore = new MemoryGuildStorageStore();
        return world;
    }

    private static Player Online(GameWorld world, int charId, int x, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"G{charId}", LastMap = "prt", LastX = (short)x, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100, InventorySlots = 100,
        };
        var p = new Player(client, row.AccountId, 0, row);
        p.Skills[1] = 1; // NV_BASIC 1: may ask for a trade (basic_skill_check, clif.cpp:12516-12519)
        Assert.True(world.TryAddOnline(p));
        var m = world.Map("prt")!;
        m.Actor.Post(() => m.Add(p));
        m.Actor.Pump();
        client.Clear();
        return p;
    }

    private static int IndexOf<T>(FakeClient c)
    {
        lock (c.Sent) return c.Sent.FindIndex(p => p is T);
    }

    [Fact]
    public async Task AcceptingAGuildInviteSendsTheEmblemToTheAreaBeforeTheInviteAnswerAndTheGuildInfo()
    {
        var world = World();
        var map = world.Map("prt")!;
        var master = Online(world, 1, 5, out var mc);
        var member = Online(world, 2, 6, out var bc);
        Assert.True(world.Guilds.Create(master, "G32", emperiumCheck: false));
        await TestWait.Until(() => (master.Character.GuildId ?? 0) != 0, between: () => map.Actor.Pump());
        map.Actor.Pump();
        var guildId = master.Character.GuildId ?? 0;
        Assert.True(guildId > 0);
        Assert.True(world.Guilds.Invite(master, member));
        mc.Clear();
        bc.Clear();

        // CZ_JOIN_GUILD is handled on the member's map actor (MapServer posts guild packets there)
        map.Actor.Post(() => Assert.True(world.Guilds.ReplyInvite(member, guildId, 1)));
        for (var i = 0; i < 10 && map.Actor.Pump() > 0; i++) { }

        Assert.Equal(guildId, member.Character.GuildId);
        // the inviter: ZC_CHANGE_GUILD (area) before ZC_ACK_REQ_JOIN_GUILD 2 (guild.cpp:1139-1142)
        Assert.True(IndexOf<ZcChangeGuild>(mc) >= 0);
        Assert.True(IndexOf<ZcChangeGuild>(mc) < IndexOf<ZcAckReqJoinGuild>(mc));
        // the new member: ZC_CHANGE_GUILD before the guild info of the char server's answer
        Assert.True(IndexOf<ZcChangeGuild>(bc) >= 0);
        Assert.True(IndexOf<ZcChangeGuild>(bc) < IndexOf<ZcGuildInfo>(bc));
    }

    [Fact]
    public async Task ExpellingOnTheSameMapCancelsTheBoundTradeBeforeTheExpulsionNotice()
    {
        var world = World();
        var map = world.Map("prt")!;
        var master = Online(world, 11, 5, out var mc);
        var member = Online(world, 12, 6, out var bc);
        Assert.True(world.Guilds.Create(master, "G32x", emperiumCheck: false));
        await TestWait.Until(() => (master.Character.GuildId ?? 0) != 0, between: () => map.Actor.Pump());
        map.Actor.Pump();
        var guildId = master.Character.GuildId ?? 0;
        Assert.True(world.Guilds.Invite(master, member));
        map.Actor.Post(() => world.Guilds.ReplyInvite(member, guildId, 1));
        for (var i = 0; i < 10 && map.Actor.Pump() > 0; i++) { }
        Assert.Equal(guildId, member.Character.GuildId);
        member.Inventory.Add(new InventoryItem { Index = 0, NameId = 501, Amount = 2, Bound = 2 }); // BOUND_GUILD
        master.Status.MaxWeight = member.Status.MaxWeight = 20000;
        map.Actor.Post(() =>
        {
            Trade.Request(map, master, member.AccountId);
            Trade.Ack(map, member, 3);
            Trade.AddItem(map, member, 0, 1);
        });
        map.Actor.Pump();
        Assert.True(Trade.IsTrading(member));
        mc.Clear();

        // CZ_REQ_BAN_GUILD runs on the master's map actor, which is the member's too
        map.Actor.Post(() => Assert.True(world.Guilds.Expel(master, guildId, member.AccountId, member.CharId, "out")));
        map.Actor.Pump();
        Assert.False(Trade.IsTrading(member) || Trade.IsTrading(master));
        Assert.True(IndexOf<ZcCancelExchangeItem>(mc) >= 0);
        Assert.True(IndexOf<ZcCancelExchangeItem>(mc) < IndexOf<ZcAckBanGuild>(mc));
    }

    private static Npc Nd(int id, NpcSubtype type, int touch) =>
        new(new NpcSpawn { Subtype = type, Class = 45, Map = "prt", X = 5, Y = 5, Name = Encoding.ASCII.GetBytes($"n{id}"),
            ExName = $"n{id}", TouchXs = touch, TouchYs = touch }, 110_000_000 + id);

    [Fact]
    public void MapNpcsAreGroupedBySwappingAsMapAddnpcDoes()
    {
        // map_addnpc (map.cpp:2789-2811): load order s1 (script, area), x2 (no area), w3 (warp), w4 (warp), s5 (script, area)
        var list = new List<Npc>();
        int warps = 0, area = 0;
        Npc s1 = Nd(1, NpcSubtype.Script, 1), x2 = Nd(2, NpcSubtype.Script, -1), w3 = Nd(3, NpcSubtype.Warp, 1),
            w4 = Nd(4, NpcSubtype.Warp, 1), s5 = Nd(5, NpcSubtype.Script, 1);
        foreach (var nd in new[] { s1, x2, w3, w4, s5 }) MapInstance.AddInOrder(list, ref warps, ref area, nd);
        // traced step by step from the C: x2 is pushed to the end each time an area NPC comes in
        Assert.Equal(new[] { w3, w4, s1, s5, x2 }, list);
        Assert.Equal((2, 4), (warps, area));

        // npc_remove_map (npc.cpp:3419-3437): the last warp fills w3's slot, the last area NPC the freed warp slot
        Assert.True(MapInstance.RemoveInOrder(list, ref warps, ref area, w3));
        Assert.Equal(new[] { w4, s5, s1, x2 }, list);
        Assert.Equal((1, 3), (warps, area));
    }

    /// <summary>
    /// Local batch 39: the registry keeps map_data.npc[] for a map that is not loaded yet, so an unload before the load
    /// (rathena's OnInit after every map is placed) swaps like npc_remove_map; placing that list keeps its order.
    /// </summary>
    [Fact]
    public void AnUnloadBeforeTheMapLoadsSwapsAsNpcRemoveMapDoes()
    {
        var world = new GameWorld(SkillData_.Data(), new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        Npc Add(int id, NpcSubtype type, int touch) => world.AddNpc(new NpcSpawn
        {
            Subtype = type, Class = 45, Map = "nowhere39", X = 5, Y = 5, Name = Encoding.ASCII.GetBytes($"n{id}"),
            ExName = $"z39n{id}", TouchXs = touch, TouchYs = touch,
        });
        Npc s1 = Add(1, NpcSubtype.Script, 1), x2 = Add(2, NpcSubtype.Script, -1), w3 = Add(3, NpcSubtype.Warp, 1),
            w4 = Add(4, NpcSubtype.Warp, 1), s5 = Add(5, NpcSubtype.Script, 1), x6 = Add(6, NpcSubtype.Shop, -1),
            x7 = Add(7, NpcSubtype.Script, -1);
        Assert.Equal(new[] { w3, w4, s1, s5, x2, x6, x7 }, world.Npcs.Layout("nowhere39"));
        world.UnloadNpc(x2); // the last one (x7) fills the slot
        Assert.Equal(new[] { w3, w4, s1, s5, x7, x6 }, world.Npcs.Layout("nowhere39"));
        world.UnloadNpc(w3); // the last warp, then the last area NPC, then the last one move up
        Assert.Equal(new[] { w4, s5, s1, x6, x7 }, world.Npcs.Layout("nowhere39"));
        Assert.Equal(new[] { s1, w4, s5, x6, x7 }, world.Npcs.OnMap("nowhere39")); // still the load order
        // map_addnpc on an already grouped list changes nothing (MapInstance.PlaceNpcs)
        var placed = new List<Npc>();
        int warps = 0, area = 0;
        foreach (var nd in world.Npcs.Layout("nowhere39")) MapInstance.AddInOrder(placed, ref warps, ref area, nd);
        Assert.Equal(world.Npcs.Layout("nowhere39"), placed);
        Assert.Equal((1, 3), (warps, area));
    }
}
