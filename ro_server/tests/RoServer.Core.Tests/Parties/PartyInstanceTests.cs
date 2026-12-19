// Parties and instances (Instances/InstanceOwners.cs, the instance parts of Social/PartyService.cs) and the
// party operations behind the script commands. Expected behaviour from rathena (commit 1c33058):
// party.cpp party_member_added / party_recv_info (instance_reqinfo), party_invite / party_reply_invite /
// party_leave / party_changeleader (instance_block_*), party_broken (instance_destroy), script.cpp
// party_addmember / party_delmember / party_changeleader / party_changeoption / party_destroy.
using RoServer.Core.Data;
using RoServer.Core.Instances;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Parties;

public sealed class PartyInstanceTests
{
    private static MapCells Open(string name) => new(name, 30, 30, new byte[30 * 30]);

    /// <summary>Maps prt and 1@tst, instance "Test Dungeon"; battle settings from conf plus the overrides.</summary>
    private static GameWorld NewWorld(Dictionary<string, int>? battle = null)
    {
        var maps = new Dictionary<string, MapCells> { ["prt"] = Open("prt"), ["1@tst"] = Open("1@tst") };
        var db = new InstanceDb();
        db.Add(new InstanceData { Id = 7, Name = "Test Dungeon", Limit = 60, Timeout = 30, EnterMap = "1@tst", EnterX = 10, EnterY = 10 });
        var data = TestData.Data();
        var bc = data.Battle;
        if (battle is not null)
        {
            var values = new Dictionary<string, int>(battle);
            bc = BattleConfig.FromValues(values);
        }
        var world = new GameWorld(new GameData
        {
            Items = data.Items, Maps = maps, Jobs = data.Jobs, Refine = data.Refine, Battle = bc, Status = data.Status,
            Mobs = data.Mobs, InstanceDb = db,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        world.Instances.MapIdOf = name => name switch { "prt" => 0, "1@tst" => 1, _ => -1 };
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
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"P{charId}", LastMap = "prt", LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100,
        };
        var p = new Player(client, row.AccountId, 0, row);
        Assert.True(world.TryAddOnline(p));
        var m = world.Map("prt")!;
        m.Actor.Post(() => m.Add(p));
        m.Actor.Pump();
        return p;
    }

    private static async Task<int> Party(GameWorld world, Player leader, params Player[] members)
    {
        var id = await world.Social.Parties.CreateAsync(leader, "Team" + leader.CharId, 0, 0);
        Assert.True(id > 0);
        foreach (var m in members)
        {
            Assert.True(world.Social.Parties.Invite(leader, m.Character.Name));
            Assert.True(world.Social.Parties.ReplyInvite(m, id, 1));
        }
        PumpAll(world);
        return id;
    }

    [Fact]
    public async Task OwnersComeFromThePartyService()
    {
        var world = NewWorld();
        var a = Online(world, 150101, out _);
        var b = Online(world, 150102, out _);
        var owners = world.Instances.Owners;
        Assert.False(owners.Exists(InstanceMode.Party, 55));
        b.Character.PartyId = 55; // a party id alone is not a party (party_search)
        Assert.False(owners.Exists(InstanceMode.Party, 55));
        b.Character.PartyId = 0;
        var id = await Party(world, a, b);
        Assert.True(owners.Exists(InstanceMode.Party, id));
        Assert.Equal([a, b], owners.Members(InstanceMode.Party, id));
        Assert.True(owners.IsLeader(a, InstanceMode.Party, id));
        Assert.False(owners.IsLeader(b, InstanceMode.Party, id)); // the old stub said yes for every member
        Assert.False(owners.Exists(InstanceMode.Guild, 4242));
        Assert.Empty(owners.Members(InstanceMode.Guild, 4242));
        Assert.False(owners.Exists(InstanceMode.Clan, 4242));
    }

    [Fact]
    public async Task InstanceBlocksInvitesLeavingAndLeaderChanges()
    {
        // conf/battle/instance.conf: instance_block_invite / _leave / _expulsion / _leaderchange yes
        var world = NewWorld();
        var a = Online(world, 150111, out var ca);
        var b = Online(world, 150112, out var cb);
        var c = Online(world, 150113, out _);
        var id = await Party(world, a, b);
        Assert.True(world.Instances.Create(id, "Test Dungeon", InstanceMode.Party) > 0);
        PumpAll(world);

        Assert.False(world.Social.Parties.Invite(a, c.Character.Name));
        Assert.Contains(ca.Of<ZcPartyJoinReqAck>(), r => r.Result == (int)PartyReply.MemorialDungeon);
        Assert.False(world.Social.Parties.Leave(b, showMessage: true));
        Assert.Contains(cb.Of<ZcDeleteMemberFromGroup>(), d => d.Result == (byte)PartyWithdraw.CantLeave);
        Assert.Equal(id, b.Character.PartyId);
        Assert.False(world.Social.Parties.Expel(a, b.AccountId, b.Character.Name));
        Assert.Equal(0, world.Social.Parties.ChangeLeader(a, b));
        Assert.Equal(0, world.Social.Parties.ScriptAddMember(id, c)); // party_reply_invite refuses too
        Assert.Equal(0, world.Social.Parties.Destroy(id)); // the online leader cannot leave
    }

    [Fact]
    public async Task ANewMemberHearsAboutThePartysInstanceAndBreakingDestroysIt()
    {
        var world = NewWorld(new() { ["instance_block_invite"] = 0, ["instance_block_leave"] = 0 });
        var a = Online(world, 150121, out _);
        var b = Online(world, 150122, out var cb);
        var id = await Party(world, a);
        var instance = world.Instances.Create(id, "Test Dungeon", InstanceMode.Party);
        Assert.True(instance > 0);
        PumpAll(world);
        Assert.True(world.Instances.Get(instance)!.Busy);
        cb.Clear();

        Assert.True(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.True(world.Social.Parties.ReplyInvite(b, id, 1));
        PumpAll(world);
        // instance_reqinfo on a busy instance: clif_instance_status
        Assert.NotEmpty(cb.Of<ZcMemorialdungeonInfo>());

        Assert.Equal(1, world.Social.Parties.Destroy(id)); // the leader leaves: party_broken -> instance_destroy
        PumpAll(world);
        Assert.Null(world.Social.Parties.Get(id));
        Assert.True(world.Instances.Get(instance) is null or { Destroyed: true });
    }

    [Fact]
    public async Task ScriptOperationsAnswerLikeRathena()
    {
        var world = NewWorld();
        var a = Online(world, 150131, out _);
        var b = Online(world, 150132, out _);
        var c = Online(world, 150133, out _);
        var parties = world.Social.Parties;
        var id = await Party(world, a);
        Assert.Equal(id, parties.FindByName("Team150131"));
        Assert.Equal(0, parties.FindByName("nope"));

        Assert.Equal(-3, parties.ScriptAddMember(999, b));
        Assert.Equal(-2, parties.ScriptAddMember(id, a));
        Assert.Equal(1, parties.ScriptAddMember(id, b));
        PumpAll(world);
        Assert.Equal(id, b.Character.PartyId);

        Assert.Equal(-3, parties.ScriptChangeLeader(id, c));
        Assert.Equal(-4, parties.ScriptChangeLeader(id, a));
        Assert.True(parties.IsLeader(a, id));
        Assert.Equal(1, parties.ScriptChangeLeader(id, b));
        Assert.True(parties.IsLeader(b, id));
        Assert.False(parties.IsLeader(a, id));

        Assert.Equal(-1, parties.SetOption(999, 0, 1));
        Assert.Equal(0, parties.SetOption(id, 3, 1));
        Assert.Equal(1, parties.SetOption(id, 0, 1));
        Assert.Equal(1, parties.SetOption(id, 2, 1));
        Assert.Equal((1, 2), (parties.Get(id)!.Exp, parties.Get(id)!.Item));
        Assert.Equal(1, parties.SetOption(id, 2, 0));
        Assert.Equal(0, parties.Get(id)!.Item);

        Assert.Equal(-3, parties.ScriptRemove(c, c.CharId, 0)); // online and in no party
        Assert.Equal(-2, parties.ScriptRemove(null, a.CharId, 999));
        Assert.Equal(-1, parties.ScriptRemove(null, c.CharId, id));
        Assert.Equal(1, parties.ScriptRemove(a, a.CharId, 0));
        Assert.Equal(0, a.Character.PartyId ?? 0);
        Assert.Equal(id, b.Character.PartyId);

        Assert.Equal(0, parties.Destroy(999));
        Assert.Equal(1, parties.Destroy(id));
        Assert.Null(parties.Get(id));
        Assert.Equal(0, b.Character.PartyId ?? 0);
    }
}
