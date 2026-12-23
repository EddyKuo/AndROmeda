// Guild storage (Items/GuildStorage.cs, Social/GuildService.Storage.cs) on a test map with the in-memory stores:
// storage_guild_storageopen's answers, the load-then-open path, moves with their guild_storage_log rows,
// one member at a time, the rollback of a failed write, and closing on leave.
using System.Text;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class GuildStorageTests
{
    private const int Jellopy = 909;

    private sealed record Setup(MarketEnv Env, Player Master, FakeClient MasterClient, Player Member, FakeClient MemberClient,
        int GuildId, MemoryGuildStorageStore Store);

    /// <summary>A guild with GD_GUILD_STORAGE at storageLv; the master (position 0) may use it, the member (position 1) only with memberMode.</summary>
    private static async Task<Setup> New(int storageLv = 1, int memberMode = 0, Data.ItemDb? items = null)
    {
        var env = new MarketEnv(items: items);
        var p = env.AddPlayer(10, 10, out var pc);
        var q = env.AddPlayer(12, 10, out var qc);
        var names = new Dictionary<int, Player> { [p.CharId] = p, [q.CharId] = q };
        var store = new MemoryGuildStore
        {
            CharLookup = cid => names.TryGetValue(cid, out var x) ? new GuildLoad.MemberChar(cid, x.Character.Name, 0, 0, 0, 5, 50, 0) : null,
        };
        env.World.Guilds.Store = store;
        var storage = new MemoryGuildStorageStore();
        env.World.Guilds.StorageStore = storage;
        var g = new Guild { Name = "Vault", Master = p.Character.Name };
        g.Members[0].AccountId = p.AccountId; g.Members[0].CharId = p.CharId; g.Members[0].Position = 0;
        g.Members[1].AccountId = q.AccountId; g.Members[1].CharId = q.CharId; g.Members[1].Position = 1;
        g.Positions[0].Name = "Master"; g.Positions[0].Mode = (int)GuildPermission.All;
        g.Positions[1].Name = "Member"; g.Positions[1].Mode = memberMode;
        g.SkillLv[GuildStorage.GdGuildStorage - Data.GuildDb.SkillBase] = storageLv;
        var id = await store.CreateAsync(GuildSnapshot.Of(g));
        p.Character.GuildId = id;
        q.Character.GuildId = id;
        await env.World.Guilds.MemberJoinedAsync(p);
        await env.World.Guilds.MemberJoinedAsync(q);
        env.Map.Actor.Pump();
        pc.Clear();
        qc.Clear();
        return new Setup(env, p, pc, q, qc, id, storage);
    }

    /// <summary>Opens and waits for the load (intif_request_guild_storage answers on another thread, then opens again).</summary>
    private static async Task<GuildStorageOpen> Open(Setup s, Player who)
    {
        var r = s.Env.Run(() => GuildStorage.Open(who, s.Env.World));
        // the load posts the second open to the map queue after it stored the box: pump until that open ran
        await TestWait.Until(() => GuildStorage.IsOpen(who), between: () => s.Env.Map.Actor.Pump());
        return r;
    }

    [Fact]
    public async Task OpenAnswersLikeStorageGuildStorageopen()
    {
        var none = await New(storageLv: 0);
        Assert.Equal(GuildStorageOpen.NoStorage, none.Env.Run(() => GuildStorage.Open(none.Master, none.Env.World)));

        var s = await New();
        Assert.Equal(GuildStorageOpen.NoPermission, s.Env.Run(() => GuildStorage.Open(s.Member, s.Env.World)));
        var outsider = s.Env.AddPlayer(14, 10, out _);
        Assert.Equal(GuildStorageOpen.NoGuild, s.Env.Run(() => GuildStorage.Open(outsider, s.Env.World)));
        s.Env.Run(() => Assert.Equal(0, Storage.Open(s.Master, s.Env.Data)));
        Assert.Equal(GuildStorageOpen.StorageAlreadyOpen, s.Env.Run(() => GuildStorage.Open(s.Master, s.Env.World)));
    }

    [Fact]
    public async Task TheFirstOpenLoadsThenListsTheStorage()
    {
        var s = await New(storageLv: 2);
        Assert.Equal(GuildStorageOpen.Open, await Open(s, s.Master));
        Assert.True(GuildStorage.IsOpen(s.Master));
        var start = Assert.Single(s.MasterClient.Of<ZcInventoryStart>());
        Assert.Equal("Guild Storage", Encoding.Latin1.GetString(start.InvName));
        Assert.Equal(300, s.MasterClient.Of<ZcNotifyStoreitemCountinfo>().Last().MaxAmount); // 100 + 2 * 100
        Assert.Equal(GuildStorageOpen.AlreadyOpen, s.Env.Run(() => GuildStorage.Open(s.Master, s.Env.World)));
        s.Env.Run(() => Assert.Equal(1, Storage.Open(s.Master, s.Env.Data))); // storage_flag is set: no account storage now
    }

    [Fact]
    public async Task OneMemberAtATime()
    {
        var s = await New(memberMode: (int)GuildPermission.Storage);
        Assert.Equal(GuildStorageOpen.Open, await Open(s, s.Master));
        Assert.Equal(GuildStorageOpen.AlreadyOpen, s.Env.Run(() => GuildStorage.Open(s.Member, s.Env.World))); // gstor->status
        s.Env.Run(() => GuildStorage.Close(s.Master, s.Env.World));
        Assert.Single(s.MasterClient.Of<ZcCloseStore>());
        Assert.Equal(GuildStorageOpen.Open, s.Env.Run(() => GuildStorage.Open(s.Member, s.Env.World)));
        Assert.True(GuildStorage.IsOpen(s.Member));
    }

    [Fact]
    public async Task MovesAreLoggedAndSaved()
    {
        var s = await New();
        var it = s.Env.Give(s.Master, Jellopy, 5);
        await Open(s, s.Master);
        s.Env.Run(() => GuildStorage.Add(s.Env.Map, s.Master, it.Index + 2, 3));
        var box = s.Env.World.Guilds.FindStorage(s.GuildId)!;
        Assert.Equal(3, Assert.Single(box.Items).Amount);
        Assert.Equal(2, s.Master.Inventory.Single(i => i.NameId == Jellopy).Amount);
        Assert.Single(s.MasterClient.Of<ZcAddItemToStore>(), a => a.Amount == 3);

        s.Env.Run(() => GuildStorage.Get(s.Env.Map, s.Master, 1, 1));
        Assert.Equal(2, box.Items.Single().Amount);
        Assert.Equal(3, s.Master.Inventory.Single(i => i.NameId == Jellopy).Amount);
        Assert.Equal(2, (await s.Store.LoadAsync(s.GuildId)).Single().Amount); // written with the move

        var log = await s.Store.ReadLogAsync(s.GuildId, 10);
        Assert.Equal([-1, 3], log.Select(l => l.Amount)); // newest first
        Assert.All(log, l => Assert.Equal(s.Master.Character.Name, l.Name));

        s.MasterClient.Clear();
        Assert.Equal(GuildStorageLogResult.FinalSuccess, GuildStorage.ReadLog(s.Master, s.Env.World));
        var packet = Assert.Single(s.MasterClient.Of<ZcAckGuildstorageLog>());
        Assert.Equal((2, 1, 0), (packet.Amount, packet.Items[1].Action, packet.Items[0].Action)); // action 1: put in
        Assert.Equal(1, packet.Items[0].Amount);
        packet.Encode();
    }

    // storage_guild_additem (storage.cpp:741-742, 757): with Stack.GuildStorage, more than Stack.Amount in one move or on
    // top of a stack fails without a message (the item stays in the bag).
    [Fact]
    public async Task TheGuildStorageStackLimitHoldsTheItemBack()
    {
        var s = await New(items: StackLimitTests.StackedItems());
        var it = s.Env.Give(s.Master, Jellopy, 9);
        await Open(s, s.Master);
        s.MasterClient.Clear();
        s.Env.Run(() => GuildStorage.Add(s.Env.Map, s.Master, it.Index + 2, 6)); // over Stack.Amount 5
        var box = s.Env.World.Guilds.FindStorage(s.GuildId)!;
        Assert.Empty(box.Items);
        Assert.Equal(9, s.Master.Inventory.Single(i => i.NameId == Jellopy).Amount);
        Assert.Empty(s.MasterClient.Of<ZcNotifyPlayerchat>()); // no msg 264
        s.Env.Run(() => GuildStorage.Add(s.Env.Map, s.Master, it.Index + 2, 4));
        s.Env.Run(() => GuildStorage.Add(s.Env.Map, s.Master, it.Index + 2, 2)); // 4 + 2 > 5
        Assert.Equal(4, Assert.Single(box.Items).Amount);
        s.Env.Run(() => GuildStorage.Add(s.Env.Map, s.Master, it.Index + 2, 1));
        Assert.Equal(5, box.Items.Single().Amount);
    }

    [Fact]
    public async Task AFailedWriteChangesNothing()
    {
        var s = await New();
        var it = s.Env.Give(s.Master, Jellopy, 5);
        await Open(s, s.Master);
        s.MasterClient.Clear();
        s.Store.FailNext = true;
        s.Env.Run(() => GuildStorage.Add(s.Env.Map, s.Master, it.Index + 2, 3));
        Assert.Empty(s.Env.World.Guilds.FindStorage(s.GuildId)!.Items);
        Assert.Same(it, s.Master.Inventory.Single(i => i.NameId == Jellopy)); // the same object with its old fields (R8-3)
        Assert.Equal(5, it.Amount);
        Assert.Empty(s.MasterClient.Of<ZcAddItemToStore>()); // held packets dropped
        Assert.Single(s.MasterClient.Of<ZcItemThrowAck>(), a => a.Count == 0); // clif_dropitem(index, 0)
        Assert.Empty(await s.Store.ReadLogAsync(s.GuildId, 10));
    }

    [Fact]
    public async Task LeavingTheGuildOrTheMapClosesIt()
    {
        var s = await New(memberMode: (int)GuildPermission.Storage);
        await Open(s, s.Member);
        Assert.True(s.Env.World.Guilds.Leave(s.Member, s.GuildId, s.Member.AccountId, s.Member.CharId, "bye"));
        s.Env.Map.Actor.Pump();
        Assert.False(GuildStorage.IsOpen(s.Member));
        Assert.Single(s.MemberClient.Of<ZcCloseStore>());
        Assert.False(s.Env.World.Guilds.FindStorage(s.GuildId)!.Status);

        Assert.Equal(GuildStorageOpen.Open, s.Env.Run(() => GuildStorage.Open(s.Master, s.Env.World)));
        s.Env.Run(() => s.Env.Map.Remove(s.Master, VanishType.OutOfSight)); // unit_remove_map: storage_guild_storage_quit(sd, 0)
        Assert.False(GuildStorage.IsOpen(s.Master));
        Assert.False(s.Env.World.Guilds.FindStorage(s.GuildId)!.Status);
    }

    [Fact]
    public void MaximumFollowsTheGuildStorageSkill()
    {
        var g = new Guild();
        Assert.Equal(0, GuildStorage.MaxFor(g));
        g.SkillLv[16] = 5;
        Assert.Equal(600, GuildStorage.MaxFor(g));
        Assert.Equal(352, GuildStorage.MaxLogPacket);
    }

    private sealed class BulkClient : IClient
    {
        public List<IReadOnlyList<IPacket>> Bulks { get; } = [];
        public void Send(IPacket packet) { }
        public void SendBulk(IReadOnlyList<IPacket> packets) => Bulks.Add(packets);
        public void Disconnect() { }
    }

    [Fact] // code review R8-1: the list goes out as one answer, which a connection takes above its limit
    public async Task BothStoragesSendTheirListAsOneAnswer()
    {
        var s = await New();
        await Open(s, s.Master);
        var client = new BulkClient();
        s.Master.ReplaceClient(client);
        s.Env.Run(() => GuildStorage.Refresh(s.Master, s.Env.World));
        s.Env.Run(() => GuildStorage.Close(s.Master, s.Env.World));
        const int Knife = 1201;
        for (var i = 0; i < 2000; i++) StorageState.Of(s.Master).Items.Add(new InventoryItem { NameId = i % 2 == 0 ? Knife : Jellopy, Amount = 1, Index = i });
        s.Env.Run(() => Storage.Open(s.Master, s.Env.Data));
        Assert.Equal(2, client.Bulks.Count);
        Assert.All(client.Bulks, b => Assert.True(b[0] is ZcInventoryStart && b[^1] is ZcInventoryEnd));
        Assert.Equal(1000, client.Bulks[1].OfType<ZcInventoryItemlistNormal>().Sum(x => x.Items.Count));
        Assert.Equal(1000, client.Bulks[1].OfType<ZcInventoryItemlistEquip>().Sum(x => x.Items.Count));
    }
}
