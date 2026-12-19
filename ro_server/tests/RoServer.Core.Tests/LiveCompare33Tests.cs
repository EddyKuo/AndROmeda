// Local batch 33 (rathena commit 1c33058): what live batch 32 left.
//  - guild_member_withdraw (src/map/guild.cpp:1249-1276) runs guild_retrieveitembound (1321-1342) before
//    clif_guild_leave / clif_guild_expulsion, so the member gets pc_delitem's ZC_DELETE_ITEM_FROM_BODY (reason 4) and
//    storage_guild_storageclose's ZC_CLOSE_STORE before ZC_ACK_LEAVE_GUILD / ZC_ACK_BAN_GUILD. ro_server posted the
//    retrieval to the member's map actor from under the guild lock, so it came after the leave packets.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveCompare33Tests
{
    private static GameWorld World()
    {
        var data = TestData.Data();
        var world = new GameWorld(new GameData
        {
            Items = data.Items,
            Maps = new Dictionary<string, MapCells>
            {
                ["prt"] = new("prt", 30, 30, new byte[30 * 30]), ["gef"] = new("gef", 30, 30, new byte[30 * 30]),
            },
            Jobs = data.Jobs, Refine = data.Refine, Battle = data.Battle, Status = data.Status, Mobs = data.Mobs,
            Messages = data.Messages,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        world.Guilds.Store = new MemoryGuildStore();
        world.Guilds.StorageStore = new MemoryGuildStorageStore();
        return world;
    }

    private static Player Online(GameWorld world, string mapName, int charId, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"G{charId}", LastMap = mapName, LastX = 5, LastY = 5,
            SaveMap = mapName, SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100, InventorySlots = 100,
        };
        var p = new Player(client, row.AccountId, 0, row);
        Assert.True(world.TryAddOnline(p));
        var m = world.Map(mapName)!;
        m.Actor.Post(() => m.Add(p));
        m.Actor.Pump();
        client.Clear();
        return p;
    }

    private static void Pump(GameWorld world)
    {
        for (var i = 0; i < 20; i++)
            if (world.Map("prt")!.Actor.Pump() + world.Map("gef")!.Actor.Pump() == 0) return;
    }

    /// <summary>A guild of master and member with guild storage learnt; the member holds one BOUND_GUILD stack.</summary>
    private static async Task<(GameWorld W, Player Master, FakeClient Mc, Player Member, FakeClient Bc, int Id)> Guild(int baseId, string memberMap)
    {
        var world = World();
        var master = Online(world, "prt", baseId, out var mc);
        var member = Online(world, memberMap, baseId + 1, out var bc);
        Assert.True(world.Guilds.Create(master, "G33_" + baseId, emperiumCheck: false));
        await TestWait.Until(() => (master.Character.GuildId ?? 0) != 0, between: () => Pump(world));
        Pump(world);
        var id = master.Character.GuildId ?? 0;
        Assert.True(id > 0);
        Assert.True(world.Guilds.Invite(master, member));
        Assert.True(world.Guilds.ReplyInvite(member, id, 1));
        Pump(world);
        Assert.Equal(id, member.Character.GuildId);
        world.Guilds.Read(() => world.Guilds.Find(id)!.SkillLv[GuildStorage.GdGuildStorage - GuildDb.SkillBase] = 1);
        member.Inventory.Add(new InventoryItem { Index = 0, NameId = 909, Amount = 3, Bound = 2, Identify = true }); // BOUND_GUILD
        mc.Clear();
        bc.Clear();
        return (world, master, mc, member, bc, id);
    }

    private static int IndexOf<T>(FakeClient c)
    {
        lock (c.Sent) return c.Sent.FindIndex(p => p is T);
    }

    /// <summary>pc_delitem (reason 4) and storage_guild_storageclose come before the leave packet.</summary>
    private static void RetrievalFirst<TLeave>(FakeClient c)
    {
        var del = IndexOf<ZcDeleteItemFromBody>(c);
        var close = IndexOf<ZcCloseStore>(c);
        var leave = IndexOf<TLeave>(c);
        Assert.True(del >= 0 && close >= 0 && leave >= 0, $"del {del} close {close} leave {leave}");
        Assert.True(del < close, $"del {del} close {close}");
        Assert.True(close < leave, $"close {close} leave {leave}");
    }

    [Fact]
    public async Task LeavingTakesTheGuildBoundItemsBeforeTheLeavePacket()
    {
        var (w, _, _, member, bc, id) = await Guild(33001, "prt");
        var map = w.Map("prt")!;
        // CZ_REQ_LEAVE_GUILD runs on the member's map actor
        map.Actor.Post(() => Assert.True(w.Guilds.Leave(member, id, member.AccountId, member.CharId, "bye")));
        Pump(w);
        Assert.Null(member.Character.GuildId);
        Assert.Empty(member.Inventory);
        RetrievalFirst<ZcAckLeaveGuild>(bc);
        Assert.Single(w.Guilds.FindStorage(id)!.Items);
    }

    [Fact]
    public async Task ExpellingOnTheSameMapTakesTheItemsBeforeTheExpulsionPacket()
    {
        var (w, master, mc, member, bc, id) = await Guild(33011, "prt");
        var map = w.Map("prt")!;
        map.Actor.Post(() => Assert.True(w.Guilds.Expel(master, id, member.AccountId, member.CharId, "out")));
        Pump(w);
        Assert.Null(member.Character.GuildId);
        Assert.Empty(member.Inventory);
        RetrievalFirst<ZcAckBanGuild>(bc);
        Assert.Single(mc.Of<ZcAckBanGuild>());
    }

    [Fact]
    public async Task ExpellingAMemberOnAnotherMapTakesTheItemsThereFirst()
    {
        var (w, master, mc, member, bc, id) = await Guild(33021, "gef");
        var prt = w.Map("prt")!;
        var gef = w.Map("gef")!;
        prt.Actor.Post(() => Assert.True(w.Guilds.Expel(master, id, member.AccountId, member.CharId, "out")));
        prt.Actor.Pump();
        // the withdrawal waits on the member's map: nothing is sent and the member is still in the guild
        Assert.Empty(mc.Of<ZcAckBanGuild>());
        Assert.Equal(id, member.Character.GuildId);
        Assert.Single(member.Inventory);
        gef.Actor.Pump();
        Pump(w);
        Assert.Null(member.Character.GuildId);
        Assert.Empty(member.Inventory);
        RetrievalFirst<ZcAckBanGuild>(bc);
        Assert.Single(mc.Of<ZcAckBanGuild>());
        Assert.Single(w.Guilds.FindStorage(id)!.Items);
    }

    [Fact]
    public async Task ALeaveQueuedBehindTheExpulsionFindsNoMembership()
    {
        var (w, master, mc, member, bc, id) = await Guild(33031, "gef");
        var prt = w.Map("prt")!;
        var gef = w.Map("gef")!;
        prt.Actor.Post(() => Assert.True(w.Guilds.Expel(master, id, member.AccountId, member.CharId, "out")));
        prt.Actor.Pump();
        var left = true;
        gef.Actor.Post(() => left = w.Guilds.Leave(member, id, member.AccountId, member.CharId, "bye")); // queued after the expel's job
        Pump(w);
        Assert.False(left);
        Assert.Null(member.Character.GuildId);
        Assert.Empty(member.Inventory);
        Assert.Single(bc.Of<ZcAckBanGuild>()); // the expulsion ran first; the leave found no member any more
        Assert.Empty(bc.Of<ZcAckLeaveGuild>());
        Assert.Single(bc.Of<ZcDeleteItemFromBody>());
    }
}
