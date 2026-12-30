// Instances (Core/Instances): map names, instance_db, NPC copies, keep and idle timers on a manual clock.
using RoServer.Core.Data;
using RoServer.Core.Instances;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class InstanceTests
{
    private sealed class FakeScripts : IInstanceScripts
    {
        public List<string> Calls { get; } = [];
        public void Duplicated(Npc source, Npc copy, int instanceId) => Calls.Add($"dup {source.ExName}->{copy.ExName} {instanceId}");
        public void RunLabel(Npc npc, string label) => Calls.Add($"{label} {npc.ExName}");
        public void Removed(Npc npc) => Calls.Add($"removed {npc.ExName}");
        public void Destroyed(int instanceId) => Calls.Add($"destroyed {instanceId}");
    }

    private static MapCells Open(string name) => new(name, 30, 30, new byte[30 * 30]);

    /// <summary>Maps prt, 1@tst, 2@tst; instance "Test Dungeon" (1@tst at 10,10 plus 2@tst), 60 s limit, 30 s idle.</summary>
    private static (GameWorld World, ManualClock Clock, FakeScripts Scripts) NewWorld(Action<InstanceData>? tweak = null,
        Dictionary<string, int>? battle = null)
    {
        var clock = new ManualClock(1_000_000);
        var maps = new Dictionary<string, MapCells> { ["prt"] = Open("prt"), ["1@tst"] = Open("1@tst"), ["2@tst"] = Open("2@tst") };
        var db = new InstanceDb();
        var d = new InstanceData { Id = 7, Name = "Test Dungeon", Limit = 60, Timeout = 30, EnterMap = "1@tst", EnterX = 10, EnterY = 10 };
        d.MapList.Add("2@tst");
        tweak?.Invoke(d);
        db.Add(d);
        var data = TestData.Data();
        var world = new GameWorld(new GameData
        {
            Items = data.Items, Maps = maps, Jobs = data.Jobs, Refine = data.Refine,
            Battle = battle is null ? data.Battle : BattleConfig.FromValues(new Dictionary<string, int>(battle)), Status = data.Status,
            Mobs = data.Mobs, InstanceDb = db, StatusChanges = SkillData_.StatusChanges, Skills = SkillData_.Skills,
        }, clock) { RunActors = false, SpawnMobs = false };
        var scripts = new FakeScripts();
        world.Instances.Scripts = scripts;
        world.Instances.MapIdOf = name => name switch { "prt" => 0, "1@tst" => 1, "2@tst" => 2, _ => -1 };
        return (world, clock, scripts);
    }

    private static NpcSpawn Script(string map, string exName, int x, int y) =>
        new() { Subtype = NpcSubtype.Script, Map = map, X = x, Y = y, Name = "Guide"u8.ToArray(), ExName = exName, Class = 111 };

    /// <summary>Runs everything queued on the instance actor and on every map, until nothing is left.</summary>
    private static void PumpAll(GameWorld world)
    {
        for (var i = 0; i < 20; i++)
        {
            var ran = world.Instances.Actor.Pump();
            foreach (var name in new[] { "prt", "1@tst", "2@tst", "0001#000001", "0002#000001", "0001#000002", "0002#000002" })
                if (world.Map(name) is { } m) ran += m.Actor.Pump();
            if (ran == 0) return;
        }
    }

    private static Player Online(GameWorld world, int charId, string map, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"P{charId}", LastMap = map, LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3,
        };
        var p = new Player(client, row.AccountId, 0, row);
        Assert.True(world.TryAddOnline(p));
        var m = world.Map(map)!;
        m.Actor.Post(() => m.Add(p));
        m.Actor.Pump();
        return p;
    }

    [Theory]
    [InlineData(5, 1, "0005#000001")]
    [InlineData(1234, 42, "1234#000042")]
    [InlineData(12345, 1234567, "2345#234567")] // %04u / %06u of id % 10000 and % 1000000
    public void MapNamesFollowInstanceGenerateMapname(int mapId, int instanceId, string expected) =>
        Assert.Equal(expected, InstanceManager.GenerateMapName(mapId, instanceId));

    [Fact]
    public void InstanceDbReadsTheRenewalTable()
    {
        var db = InstanceDb.Load(TestData.Paths, TestData.Maps);
        var tower = db.ByName("Endless Tower");
        Assert.NotNull(tower);
        Assert.Equal(1, tower.Id);
        Assert.Equal(14400, tower.Limit);
        Assert.Equal(300, tower.Timeout); // IdleTimeOut default
        Assert.Equal(("1@tower", 50, 355), (tower.EnterMap, tower.EnterX, tower.EnterY));
        Assert.Equal(["2@tower", "3@tower", "4@tower", "5@tower", "6@tower"], tower.MapList);
        Assert.True(db.Count > 20);
    }

    [Fact]
    public void CreateCopiesMapsAndNpcsAndRunsOnInstanceInit()
    {
        var (world, _, scripts) = NewWorld();
        var src = world.AddNpc(Script("1@tst", "Guide#tst", 12, 12));
        var warp = world.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Warp, Map = "1@tst", X = 20, Y = 20, Name = [], ExName = "tst_warp", Class = Npc.WarpClass,
            TouchXs = 1, TouchYs = 1, WarpMap = "2@tst", WarpX = 5, WarpY = 5,
        });
        world.AddNpc(Script("prt", "Elsewhere", 7, 7));

        var id = world.Instances.Create(0, "Test Dungeon", InstanceMode.None);
        PumpAll(world);

        Assert.Equal(1, id);
        var run = world.Instances.Get(id)!;
        Assert.True(run.Busy);
        Assert.Equal(["0001#000001", "0002#000001"], run.Maps.Select(m => m.Map.Name));
        Assert.Equal("1@tst", world.Map("0001#000001")!.ClientName); // the client loads the source map
        Assert.Equal("0001#000001", world.Instances.MapOf("1@tst", id));
        Assert.Equal("prt", world.Instances.MapOf("prt", id)); // no copy: the map itself

        var copy = world.Npcs.ByExName($"dup_{id}_{src.Id}");
        Assert.NotNull(copy);
        Assert.Equal(world.Map("0001#000001"), copy.Map);
        Assert.Equal(id, world.Instances.OfNpc(copy.Id));
        Assert.Equal($"dup_{id}_{src.Id}", world.Instances.NpcName("Guide#tst", id));
        var warpCopy = world.Npcs.ByExName($"dup_{id}_{warp.Id}");
        Assert.Equal("0002#000001", warpCopy!.Spawn.WarpMap); // the warp leads to the instance's copy
        Assert.Null(world.Npcs.ByExName($"dup_{id}_{world.Npcs.ByExName("Elsewhere")!.Id}"));

        Assert.Contains($"dup Guide#tst->dup_{id}_{src.Id} {id}", scripts.Calls);
        Assert.Contains($"OnInstanceInit dup_{id}_{src.Id}", scripts.Calls);
        Assert.Equal([id], world.Instances.List("1@tst", null));
        Assert.Empty(world.Instances.List("prt", null));
    }

    [Fact]
    public void IdleTimeoutDestroysAndCleansUp()
    {
        var (world, clock, scripts) = NewWorld();
        var src = world.AddNpc(Script("1@tst", "Guide#tst", 12, 12));
        var p = Online(world, 150001, "prt", out var client);
        var id = world.Instances.Create(p.CharId, "Test Dungeon", InstanceMode.Char);
        PumpAll(world);
        Assert.Equal(1, id);
        var info = Assert.Single(client.Of<ZcMemorialdungeonSubscriptionInfo>());
        Assert.Equal(1, info.Num);
        Assert.NotEmpty(client.Of<ZcMemorialdungeonInfo>());
        Assert.Equal(id, world.Instances.OfPlayer(p, InstanceMode.Char));
        Assert.Equal(-3, world.Instances.Create(p.CharId, "Test Dungeon", InstanceMode.Char)); // already instancing

        clock.Advance(29_000);
        PumpAll(world);
        Assert.NotNull(world.Instances.Get(id));
        clock.Advance(1_000); // IdleTimeOut 30 s: nobody entered
        PumpAll(world);

        Assert.Null(world.Instances.Get(id));
        var notify = Assert.Single(client.Of<ZcMemorialdungeonNotify>());
        Assert.Equal(2u, notify.Type); // INSTANCE_DESTROY_ENTER_TIMEOUT
        Assert.Null(world.Map("0001#000001"));
        Assert.False(world.HasMap("0002#000001"));
        Assert.Null(world.Npcs.ByExName($"dup_{id}_{src.Id}"));
        Assert.Contains($"OnInstanceDestroy dup_{id}_{src.Id}", scripts.Calls);
        Assert.Contains($"removed dup_{id}_{src.Id}", scripts.Calls);
        Assert.Equal($"destroyed {id}", scripts.Calls[^1]);
        Assert.Equal(0, world.Instances.OfPlayer(p, InstanceMode.Char));
    }

    [Fact]
    public void EnteringStopsTheIdleTimerAndTheKeepLimitEndsTheInstance()
    {
        var (world, clock, _) = NewWorld();
        var p = Online(world, 150002, "prt", out var client);
        var id = world.Instances.Create(p.CharId, "Test Dungeon", InstanceMode.Char);
        PumpAll(world);

        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(p, id, "Test Dungeon", -1, -1));
        PumpAll(world);
        Assert.Equal(world.Map("0001#000001"), p.PendingMap);
        Assert.Equal((10, 10), (p.X, p.Y));
        var move = client.Of<ZcNpcackMapmove>().Last();
        Assert.Equal("1@tst.gat", System.Text.Encoding.ASCII.GetString(move.MapName).TrimEnd('\0'));
        Assert.Equal(0, world.Instances.Get(id)!.IdleLimit); // instance_addusers stopped the idle timer

        clock.Advance(40_000); // past IdleTimeOut, but somebody is inside
        PumpAll(world);
        Assert.NotNull(world.Instances.Get(id));
        clock.Advance(20_000); // TimeLimit 60 s
        PumpAll(world);

        Assert.Null(world.Instances.Get(id));
        Assert.Equal(1u, client.Of<ZcMemorialdungeonNotify>().Last().Type); // INSTANCE_DESTROY_LIVE_TIMEOUT
        Assert.Equal(world.Map("prt"), p.PendingMap); // kicked to the save point
        Assert.Equal((3, 3), (p.X, p.Y));
    }

    [Fact]
    public void LeavingStartsTheIdleTimerAgain()
    {
        var (world, clock, _) = NewWorld();
        var p = Online(world, 150003, "prt", out _);
        var id = world.Instances.Create(p.CharId, "Test Dungeon", InstanceMode.Char);
        PumpAll(world);
        world.Instances.Enter(p, id, "Test Dungeon", 10, 10);
        PumpAll(world);
        _ = world.WarpAsync(p, "prt", 5, 5);
        PumpAll(world);
        Assert.NotEqual(0, world.Instances.Get(id)!.IdleLimit);
        clock.Advance(30_000);
        PumpAll(world);
        Assert.Null(world.Instances.Get(id));
    }

    [Fact]
    public void TheDestroyButtonOnlyWorksForDestroyableInstances()
    {
        var (world, _, _) = NewWorld(d => d.Destroyable = false);
        var p = Online(world, 150004, "prt", out var client);
        var id = world.Instances.Create(p.CharId, "Test Dungeon", InstanceMode.Char);
        PumpAll(world);
        world.Instances.Enter(p, id, "Test Dungeon", 10, 10);
        PumpAll(world);
        _ = world.WarpAsync(p, "prt", 5, 5); // leaving stores sd->instance_mode
        PumpAll(world);
        Assert.False(world.Instances.DestroyCommand(p));
        Assert.NotNull(world.Instances.Get(id));

        world.Instances.Get(id)!.Db.Destroyable = true;
        Assert.True(world.Instances.DestroyCommand(p));
        PumpAll(world);
        Assert.Null(world.Instances.Get(id));
        Assert.Equal(3u, client.Of<ZcMemorialdungeonNotify>().Last().Type); // INSTANCE_DESTROY_USER_REQUEST
    }

    [Fact]
    public async Task AMemberInsideHearsOfTheDestructionAfterTheWarpAndTheOthersAtOnce()
    {
        // instance_destroy (instance.cpp:993-1024): map_delinstancemap (map.cpp:2950-2951) warps everyone on the maps
        // to their save point, then clif_instance_changestatus tells every member, all before the script that called
        // it goes on. Live batch 38: the member inside got ZC_NPCACK_MAPMOVE, then ZC_MEMORIALDUNGEON_NOTIFY 3; the one
        // outside got the notice before the script's next mes.
        var (world, _, _) = NewWorld();
        var a = Online(world, 150011, "prt", out var ca);
        var b = Online(world, 150012, "prt", out var cb);
        a.Skills[1] = 9; // NV_BASIC 9: may create a party
        var party = await world.Social.Parties.CreateAsync(a, "DestroyTeam", 0, 0);
        Assert.True(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.True(world.Social.Parties.ReplyInvite(b, party, 1));
        PumpAll(world);
        var id = world.Instances.Create(party, "Test Dungeon", InstanceMode.Party);
        PumpAll(world);
        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(b, id, "Test Dungeon", 10, 10));
        PumpAll(world);
        // b's LoadEnd: on the instance map, as the member of live batch 38 was. A member still loading it gets no map
        // change at once, only the rewarp tag (pc.cpp:7115-7120, code review round 5 R5-4)
        var inside = b.PendingMap!;
        inside.Actor.Post(() => inside.Add(b));
        PumpAll(world);
        Assert.Same(inside, b.Map);
        ca.Clear();
        cb.Clear();

        Assert.True(world.Instances.Destroy(id));
        Assert.Equal(3u, Assert.Single(ca.Of<ZcMemorialdungeonNotify>()).Type); // INSTANCE_DESTROY_USER_REQUEST, at once
        Assert.Empty(cb.Of<ZcMemorialdungeonNotify>());
        PumpAll(world);
        Assert.Single(ca.Of<ZcMemorialdungeonNotify>());
        var sent = cb.Sent.Where(x => x is ZcNpcackMapmove or ZcMemorialdungeonNotify).ToList();
        Assert.Equal(2, sent.Count);
        Assert.Equal("prt.gat", System.Text.Encoding.ASCII.GetString(Assert.IsType<ZcNpcackMapmove>(sent[0]).MapName).TrimEnd('\0'));
        Assert.Equal(3u, Assert.IsType<ZcMemorialdungeonNotify>(sent[1]).Type);
    }

    [Fact]
    public void OwnerChecksAndErrors()
    {
        var (world, _, _) = NewWorld();
        Assert.Equal(-1, world.Instances.Create(0, "No Such Dungeon", InstanceMode.None));
        Assert.Equal(-2, world.Instances.Create(424242, "Test Dungeon", InstanceMode.Char)); // not online
        Assert.Equal(-2, world.Instances.Create(77, "Test Dungeon", InstanceMode.Party)); // no such party
        var p = Online(world, 150005, "prt", out _);
        var other = Online(world, 150006, "prt", out _);
        var id = world.Instances.Create(p.CharId, "Test Dungeon", InstanceMode.Char);
        PumpAll(world);
        Assert.Equal(InstanceEnterResult.NoInstance, world.Instances.Enter(other, id, "Test Dungeon", -1, -1));
        Assert.Equal(InstanceEnterResult.NoInstance, world.Instances.Enter(p, id + 1, "Test Dungeon", -1, -1));
        Assert.Equal(InstanceEnterResult.Other, world.Instances.Enter(p, id, "No Such Dungeon", -1, -1));
        Assert.True(world.Instances.MayReconnect(p, world.Map("0001#000001")!));
        Assert.False(world.Instances.MayReconnect(other, world.Map("0001#000001")!));
    }

    [Fact]
    public void WhoLeftTheGameInAnInstanceIsToldTheNameOfItsSourceMap()
    {
        // Live 2026-12-30: the char server sent "1076#000002.gat", for which no client has a map: it ended right after the login.
        var (world, _, _) = NewWorld();
        var p = Online(world, 150005, "prt", out _);
        var id = world.Instances.Create(p.CharId, "Test Dungeon", InstanceMode.Char);
        PumpAll(world);
        Assert.Equal("1@tst", world.ClientMapName("0001#000001", "prt"));
        Assert.Equal("prt", world.ClientMapName("prt", "2@tst"));
        Assert.Equal("prt", world.ClientMapName("0001#000009", "prt")); // no such instance (any more): the save point
        Assert.True(world.Instances.Destroy(id));
        PumpAll(world);
        Assert.Equal("prt", world.ClientMapName("0001#000001", "prt"));
    }

    [Fact]
    public async Task AJoiningPartyMemberGetsTheInstanceStatusRightAfterThePartyInfo()
    {
        // Live batch 43: party_recv_info sends the new member's clif_party_info and then instance_reqinfo, both to the
        // whole party (party.cpp:347-366), before party_member_added answers the inviter (party.cpp:665-670). The status
        // was posted to the member's map actor, so it came after the answer.
        var (world, _, _) = NewWorld(battle: new() { ["instance_block_invite"] = 0 });
        var a = Online(world, 150031, "prt", out var ca);
        var b = Online(world, 150032, "prt", out var cb);
        a.Skills[1] = 9; // NV_BASIC 9: may create a party
        var party = await world.Social.Parties.CreateAsync(a, "JoinOrder", 0, 0);
        PumpAll(world);
        var id = world.Instances.Create(party, "Test Dungeon", InstanceMode.Party);
        PumpAll(world);
        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(a, id, "Test Dungeon", -1, -1)); // busy now
        PumpAll(world);
        Assert.True(world.Instances.Get(id)!.Busy);
        ca.Clear();
        cb.Clear();

        Assert.True(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.True(world.Social.Parties.ReplyInvite(b, party, 1));
        PumpAll(world);
        static string Seq(FakeClient c) => string.Join(" ", c.Sent
            .Where(x => x is ZcGroupList or ZcMemorialdungeonInfo or ZcPartyJoinReqAck)
            .Select(x => x switch { ZcGroupList => "L", ZcMemorialdungeonInfo => "I", _ => "A" }));
        Assert.StartsWith("L I A", Seq(ca));
        Assert.StartsWith("L I L", Seq(cb)); // then party_member_added's clif_party_info to the new member
    }

    [Fact]
    public async Task EnteringAnInstanceVanishesOutOfSight()
    {
        // instance_enter: pc_setpos(..., CLR_OUTSIGHT) (instance.cpp:1134): the players left behind get
        // ZC_NOTIFY_VANISH type 0, not the teleport effect (live batch 43, pon)
        var (world, _, _) = NewWorld(battle: new() { ["instance_block_invite"] = 0 });
        var a = Online(world, 150051, "prt", out _);
        var b = Online(world, 150052, "prt", out var cb);
        a.Skills[1] = 9;
        var party = await world.Social.Parties.CreateAsync(a, "Outsight", 0, 0);
        Assert.True(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.True(world.Social.Parties.ReplyInvite(b, party, 1));
        PumpAll(world);
        var id = world.Instances.Create(party, "Test Dungeon", InstanceMode.Party);
        PumpAll(world);
        cb.Clear();
        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(a, id, "Test Dungeon", -1, -1));
        PumpAll(world);
        var v = Assert.Single(cb.Of<ZcNotifyVanish>(), x => x.Gid == (uint)a.Id);
        Assert.Equal((byte)VanishType.OutOfSight, v.Type);
        // instance_addusers (pc.cpp:6977-6978) stops the idle timer before unit_remove_map_pc: the party member left
        // behind gets ZC_MEMORIALDUNGEON_NOTIFY before the vanish (live batch 43, coff)
        var order = cb.Sent.Where(x => x is ZcMemorialdungeonNotify || x is ZcNotifyVanish { Gid: var g } && g == (uint)a.Id)
            .Select(x => x is ZcNotifyVanish ? "V" : "N").ToList();
        Assert.Equal(["N", "V"], order);
    }

    [Fact]
    public async Task AMapChangeRemovesThePartyDotTwiceForTheMembersLeftBehind()
    {
        // pc_setpos with state.changemap calls party_send_dot_remove (pc.cpp:7014), then unit_remove_map_pc calls it
        // again (unit.cpp:3693): a member on the old map gets ZC_NOTIFY_POSITION_TO_GROUPM -1,-1 twice. A warp on the
        // same map only goes through unit_remove_map. Live batch 43 (batch 41 bg1 saw the same with the bg dots).
        var (world, _, _) = NewWorld();
        var a = Online(world, 150041, "prt", out _);
        var b = Online(world, 150042, "prt", out var cb);
        a.Skills[1] = 9; // NV_BASIC 9: may create a party
        var party = await world.Social.Parties.CreateAsync(a, "DotTwice", 0, 0);
        Assert.True(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.True(world.Social.Parties.ReplyInvite(b, party, 1));
        PumpAll(world);
        int Removes() => cb.Of<ZcNotifyPositionToGroupm>().Count(x => x.Aid == (uint)a.AccountId && x.X == -1 && x.Y == -1);

        cb.Clear();
        _ = world.WarpPost(a, "prt", 7, 7);
        PumpAll(world);
        Assert.Equal(1, Removes());

        var m = world.Map("prt")!;
        m.Actor.Post(() => m.Add(a)); // the client's LoadEnd
        PumpAll(world);
        cb.Clear();
        _ = world.WarpPost(a, "2@tst", 5, 5);
        PumpAll(world);
        Assert.Equal(2, Removes());
    }

    [Fact]
    public async Task PartyInstancesUseTheMembersOnline()
    {
        var (world, _, _) = NewWorld();
        var a = Online(world, 150007, "prt", out var ca);
        var b = Online(world, 150008, "prt", out _);
        a.Skills[1] = 9; // NV_BASIC 9: may create a party
        var party = await world.Social.Parties.CreateAsync(a, "InstanceTeam", 0, 0);
        Assert.True(party > 0);
        Assert.True(world.Social.Parties.Invite(a, b.Character.Name));
        Assert.True(world.Social.Parties.ReplyInvite(b, party, 1));
        PumpAll(world);
        var id = world.Instances.Create(party, "Test Dungeon", InstanceMode.Party);
        PumpAll(world);
        Assert.True(id > 0, $"instance_create returned {id}");
        Assert.Equal(id, world.Instances.OfPlayer(b, InstanceMode.Party));
        Assert.Equal(-3, world.Instances.Create(party, "Test Dungeon", InstanceMode.Party));
        Assert.NotEmpty(ca.Of<ZcMemorialdungeonSubscriptionInfo>());
        Assert.Equal(InstanceEnterResult.Ok, world.Instances.Enter(b, id, "Test Dungeon", -1, -1));
        PumpAll(world);
        Assert.Equal(1, world.Instances.WarpAll(id, "2@tst", 6, 6, skipDead: false));
        PumpAll(world);
        Assert.Equal("0002#000001", b.PendingMap!.Name);
    }

    [Fact]
    public void AMonsterOnItsWayToARemovedInstanceMapIsFreedWithIt()
    {
        // rathena's unit_warp has no gap: the monster arrives and map_instancemap_clean frees it (unit_free,
        // status_change_clear). Here the warp was decided with the map in hand, and the map went before the hand-off.
        var (world, _, _) = NewWorld();
        var id = world.Instances.Create(0, "Test Dungeon", InstanceMode.None);
        PumpAll(world);
        var inst = world.Map("0001#000001")!;
        var prt = world.Map("prt")!;
        var poring = world.Data.Mobs.Get("PORING")!;
        var md = new Mob(150_901, poring, null, poring.Name, -1, 5, 5);
        prt.Actor.Post(() =>
        {
            Assert.Equal(0, Spawner.Spawn(prt, md));
            StatusChange.ScStart1(prt, md, md, Status.Sc.Blind, 10000, 1, 30_000);
        });
        prt.Actor.Pump();
        Assert.True(md.Sc.Has(Status.Sc.Blind));
        Assert.True(world.Instances.Destroy(id));
        PumpAll(world);
        Assert.Null(world.Map("0001#000001"));

        prt.Actor.Post(() => Assert.Equal(0, MobWarp.Warp(prt, md, inst, 5, 5, VanishType.Teleport)));
        PumpAll(world);
        Assert.False(world.InTransit(md.Id));
        Assert.Null(md.Map);
        Assert.Null(world.UnitAt(md.Id));
        Assert.False(md.Sc.Has(Status.Sc.Blind));
    }
}
