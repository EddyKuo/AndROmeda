// The battleground queue (Battle/BattlegroundQueue.cs): applying, the lobby window, the start of the battleground,
// cancelling with the apply delay, the deserter status and its block, the expiry of the lobby window.
// Expected values follow rathena (commit 1c33058) battleground.cpp bg_queue_* and clif.cpp:18581-18771.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class BattlegroundQueueTests
{
    private const string BgName = "Test BG";

    private sealed record Env(GameWorld World, ManualClock Clock, MapInstance Map, Player A, Player B, List<GameEvent> Events)
    {
        public FakeClient Ca => (FakeClient)A.Client;
        public FakeClient Cb => (FakeClient)B.Client;
        public BattlegroundQueues Q => World.Battlegrounds.Queues;

        public void On(Action f)
        {
            Map.Actor.Post(f);
            Map.Actor.Pump();
        }

        public void Advance(long ms)
        {
            Clock.Advance(ms);
            Map.Actor.Pump();
        }
    }

    private static MapCells Named(string name, MapCells c) => new(name, c.Width, c.Height, c.Gat);

    private static Env New(int required = 1, int startDelay = 0, int deserter = 600)
    {
        var d = TestData.Data();
        var rows = Enumerable.Repeat(new string('.', 40), 40).ToArray();
        var bg = new BattlegroundType
        {
            Id = 1, Name = BgName, RequiredPlayers = required, MaxPlayers = 5, StartDelay = startDelay, DeserterTime = deserter,
        };
        bg.Maps.Add(new BattlegroundMap
        {
            Id = 1, Map = "bgmap",
            Team1 = new BattlegroundTeamInfo(5, 5, "", "", "Team1::OnActive", "$@TestBG_id1"),
            Team2 = new BattlegroundTeamInfo(30, 30, "", "", "Team2::OnActive", "$@TestBG_id2"),
            StartEvent = "TestBG::OnStart",
        });
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(rows), ["bgmap"] = Named("bgmap", TestData.Grid(rows)) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, StatusChanges = SkillData_.StatusChanges,
            Battlegrounds = BattlegroundDb.With(bg),
        };
        var clock = new ManualClock(10_000);
        var events = new List<GameEvent>();
        var world = new GameWorld(data, clock) { RunActors = false, SpawnMobs = false, RaiseEvent = events.Add };
        var map = world.Map("test")!;
        map.Actor.Pump();
        Player Add(int n, int x)
        {
            var row = new CharacterRow
            {
                CharId = 4_300_000 + n, AccountId = 4_400_000 + n, Name = "Queuer" + n, LastMap = "test", LastX = (short)x, LastY = 10,
                SaveMap = "test", SaveX = 20, SaveY = 20, BaseLevel = 80, Hp = 100, MaxHp = 100,
            };
            var p = new Player(new FakeClient(), row.AccountId, 0, row);
            p.Status = data.Status.Calc(p);
            Assert.True(world.TryAddOnline(p));
            map.Actor.Post(() => map.Add(p));
            map.Actor.Pump();
            return p;
        }
        var a = Add(1, 10);
        var b = Add(2, 12);
        ((FakeClient)a.Client).Clear();
        ((FakeClient)b.Client).Clear();
        return new Env(world, clock, map, a, b, events);
    }

    private static string Name(byte[] b) => System.Text.Encoding.Latin1.GetString(b).TrimEnd('\0');

    [Fact]
    public void ApplyingAloneAcceptsAndCountsTheQueue()
    {
        var e = New(required: 2);
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        var ack = Assert.Single(e.Ca.Of<ZcAckEntryQueueApply>());
        Assert.Equal((byte)BgApplyAck.Accept, ack.Result);
        Assert.Equal(BgName, Name(ack.Name));
        Assert.Equal(1, Assert.Single(e.Ca.Of<ZcNotifyEntryQueueApply>()).Rank);
        Assert.NotEqual(0, BattlegroundQueues.QueueIdOf(e.A));

        e.Ca.Clear();
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName)); // sd->bg_queue_id > 0
        Assert.Equal((byte)BgApplyAck.Duplicate, Assert.Single(e.Ca.Of<ZcAckEntryQueueApply>()).Result);
        e.On(() => e.Q.ApplyRequest(e.B, 3, BgName)); // invalid queue type
        Assert.Equal((byte)BgApplyAck.InvalidApp, Assert.Single(e.Cb.Of<ZcAckEntryQueueApply>()).Result);
    }

    [Fact]
    public void LevelAndUnknownNamesAreRefused()
    {
        var e = New();
        e.A.Character.BaseLevel = 1;
        e.World.Data.Battlegrounds.ByName(BgName)!.MinLevel = 60;
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        Assert.Equal((byte)BgApplyAck.PlayerLevel, Assert.Single(e.Ca.Of<ZcAckEntryQueueApply>()).Result);
        e.On(() => e.Q.ApplyRequest(e.B, 2, BgName)); // party queue without a party
        Assert.Equal((byte)BgApplyAck.InvalidApp, Assert.Single(e.Cb.Of<ZcAckEntryQueueApply>()).Result);
    }

    [Fact]
    public void AFullQueueAsksBothSidesThenStartsTheBattleground()
    {
        var e = New(required: 1);
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        e.On(() => e.Q.ApplyRequest(e.B, 1, BgName));
        // one on each side (the designated team is full otherwise): both get the lobby window
        var lobby = Assert.Single(e.Ca.Of<ZcNotifyLobbyAdmission>());
        Assert.Equal((BgName, BgName), (Name(lobby.Name), Name(lobby.LobbyName)));
        Assert.Single(e.Cb.Of<ZcNotifyLobbyAdmission>());
        var queue = e.Q.Search(BattlegroundQueues.QueueIdOf(e.A))!;
        Assert.Equal(BgQueueState.SetupDelay, queue.State);
        Assert.True(queue.Map!.IsReserved);

        e.On(() => e.Q.LobbyReply(e.A, 1));
        var ack = Assert.Single(e.Ca.Of<ZcReplyAckLobbyAdmission>());
        Assert.Equal((1, "bgmap"), (ack.Result, Name(ack.Name)));
        e.On(() => e.Q.LobbyReply(e.B, 1));
        e.Advance(0); // start_delay 0
        Assert.Equal(BgQueueState.Active, queue.State);
        Assert.NotEqual(0, Battlegrounds.BgIdOf(e.A));
        Assert.NotEqual(0, Battlegrounds.BgIdOf(e.B));
        Assert.NotEqual(Battlegrounds.BgIdOf(e.A), Battlegrounds.BgIdOf(e.B));
        Assert.NotEmpty(e.Ca.Of<ZcEntryQueueInit>());
        var started = Assert.Single(e.Events.OfType<BattlegroundQueueStarted>());
        Assert.Equal(("$@TestBG_id1", "$@TestBG_id2", "TestBG::OnStart"), (started.Team1Var, started.Team2Var, started.StartEvent));
        Assert.Equal(new[] { queue.Team1Id, queue.Team2Id }.Order(), new[] { Battlegrounds.BgIdOf(e.A), Battlegrounds.BgIdOf(e.B) }.Order());
    }

    [Fact]
    public void NobodyAcceptingInTwentySecondsEndsTheQueue()
    {
        var e = New(required: 1);
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        e.On(() => e.Q.ApplyRequest(e.B, 1, BgName));
        var queue = e.Q.Search(BattlegroundQueues.QueueIdOf(e.A))!;
        var map = queue.Map!;
        e.Advance(19_999);
        Assert.Equal(BgQueueState.SetupDelay, queue.State);
        e.Advance(1);
        Assert.Equal((byte)BgApplyAck.QueueFinished, e.Ca.Of<ZcAckEntryQueueApply>().Last().Result);
        Assert.NotEmpty(e.Ca.Of<ZcEntryQueueInit>());
        Assert.Equal(BgQueueState.Setup, queue.State);
        Assert.False(map.IsReserved);
        Assert.Equal(0, BattlegroundQueues.QueueIdOf(e.A));
    }

    [Fact]
    public void CancellingGivesTheApplyDelay()
    {
        var e = New(required: 2);
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        e.On(() => e.Q.CancelRequest(e.A, BgName));
        Assert.Equal(1, Assert.Single(e.Ca.Of<ZcAckEntryQueueCancel>()).Result);
        Assert.Equal(0, BattlegroundQueues.QueueIdOf(e.A));
        var delay = e.World.Data.StatusChanges.IdOf("ENTRY_QUEUE_APPLY_DELAY");
        Assert.True(e.A.Sc.Has(delay));
        Assert.Equal(e.Map.Now + 60_000, e.A.Sc.Get(delay)!.EndTick);

        e.Ca.Clear();
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName)); // bg_queue_check_status
        Assert.Equal((byte)BgApplyAck.None, Assert.Single(e.Ca.Of<ZcAckEntryQueueApply>()).Result);
        Assert.Single(e.Ca.Of<ZcNpcChat>()); // msg 339 in light green
        Assert.Equal(0, BattlegroundQueues.QueueIdOf(e.A));
    }

    [Fact]
    public void DesertingStartsTheDeserterStatusAndBlocksTheQueue()
    {
        var e = New(deserter: 300);
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("bgmap", BattlegroundTeamInfo.Empty);
        e.On(() => Assert.True(bgs.Join(t, e.A, false)));
        e.On(() => bgs.MapChanged(e.A, "test")); // pc_setpos off the battleground: bg_team_leave(sd, false, true); the type is bg_id 1
        var deserter = e.World.Data.StatusChanges.IdOf("ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT");
        Assert.Equal(e.Map.Now + 300_000, e.A.Sc.Get(deserter)!.EndTick);
        e.Ca.Clear();
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        Assert.Equal((byte)BgApplyAck.None, Assert.Single(e.Ca.Of<ZcAckEntryQueueApply>()).Result);
    }

    [Fact]
    public async Task AWarpOffTheBattlegroundFirstMovesToTheEntryPointAndRewarpsAfterLoadEnd()
    {
        // pc_setpos -> bg_team_leave -> pc_setpos(entry point) inside the first one (battleground.cpp:584-590), then the
        // outer pc_setpos tags state.rewarp (pc.cpp:7115-7120): one ZC_NPCACK_MAPMOVE to the entry point now, the
        // destination after LoadEnd (clif.cpp:10761-10765). Live batch 41: rAthena sent prontera 158,180 then 150,150.
        var e = New();
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("bgmap", BattlegroundTeamInfo.Empty);
        e.On(() => Assert.True(bgs.Join(t, e.A, true))); // is_queue: the entry point is test 10,10
        e.Ca.Clear();
        var warp = e.World.WarpAsync(e.A, "bgmap", 7, 7);
        e.Map.Actor.Pump();
        Assert.True(await warp);
        var move = Assert.Single(e.Ca.Of<ZcNpcackMapmove>());
        Assert.Equal(("test.gat", 10, 10), (System.Text.Encoding.ASCII.GetString(move.MapName).TrimEnd('\0'), (int)move.X, (int)move.Y));
        Assert.True(e.A.Rewarp);
        Assert.Equal((7, 7), (e.A.X, e.A.Y)); // the outer pc_setpos: sd->x, sd->y of the real destination
        Assert.Equal("bgmap", e.A.PendingMap!.Name);
        Assert.Equal(0, Battlegrounds.BgIdOf(e.A));
        // sc_start inside pc_setpos: the player has the deserter icon with the first map move, before "Warped." follows
        Assert.True(e.A.Sc.Has(e.World.Data.StatusChanges.IdOf("ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT")));
        Assert.Single(e.Ca.Of<ZcMsgStateChange3>());
    }

    [Fact]
    public void QuittingInTheBattlegroundTeleportsToTheEntryPointWithTheDeserterStatus()
    {
        // map_quit: bg_team_leave(sd, true, true) (map.cpp:2253-2254) still runs pc_setpos(entry point, CLR_TELEPORT) with
        // the queue system: the area sees a teleport, the entry point is what pc_makesavestatus saves and the deserter
        // status is on the character when it is saved. Live batch 41: rAthena saved prontera 157,182 (the entry point).
        var e = New(deserter: 300);
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("bgmap", BattlegroundTeamInfo.Empty);
        e.On(() => Assert.True(bgs.Join(t, e.A, true)));
        e.On(() => Assert.True(bgs.Join(t, e.B, false)));
        e.Cb.Clear();
        MapInstance? to = null;
        e.On(() => to = bgs.LeaveOnQuit(e.Map, e.A));
        Assert.Equal("test", to!.Name);
        Assert.Null(e.A.Map);
        Assert.Equal(("test", 10, 10), (e.A.Character.LastMap, e.A.X, e.A.Y));
        Assert.Contains(e.Cb.Of<ZcNotifyVanish>(), v => v.Gid == (uint)e.A.Id && v.Type == (byte)VanishType.Teleport);
        var chat = Assert.Single(e.Cb.Of<ZcBattlefieldChat>());
        Assert.Equal("Server: Queuer1 has quit the game...", System.Text.Encoding.Latin1.GetString(chat.Message).TrimEnd('\0'));
        Assert.True(e.A.Sc.Has(e.World.Data.StatusChanges.IdOf("ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT")));
    }

    [Fact]
    public void LoggingOutLeavesTheQueueWithoutTheDelay()
    {
        var e = New(required: 2);
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        var queue = e.Q.Search(BattlegroundQueues.QueueIdOf(e.A))!;
        e.World.RemoveOnline(e.A);
        e.Map.Actor.Pump();
        Assert.Empty(queue.TeamA.Concat(queue.TeamB));
        Assert.False(e.A.Sc.Has(e.World.Data.StatusChanges.IdOf("ENTRY_QUEUE_APPLY_DELAY")));
    }

    [Fact]
    public void QueuePacketsEncodeWithFullLengthNames()
    {
        // FakeClient keeps the packet objects; encode them as the network would. A 24-byte padded name made
        // PacketIo.Text throw for every queue packet (live test against ro_client, 2026-12-12).
        var e = New(required: 2);
        e.On(() => e.Q.ApplyRequest(e.A, 1, BgName));
        var longName = new string('N', 30); // an invalid queue type: BG_APPLY_INVALID_APP echoes the name
        e.On(() => e.Q.ApplyRequest(e.B, 3, longName));
        foreach (var packet in e.Ca.Sent.Concat(e.Cb.Sent))
            Assert.NotEmpty(packet.Encode());
        var ack = Assert.Single(e.Cb.Of<ZcAckEntryQueueApply>()).Encode();
        Assert.Equal(ZcAckEntryQueueApply.PacketLength, ack.Length);
        Assert.Equal(new string('N', 23), System.Text.Encoding.Latin1.GetString(ack, 3, 23));
        Assert.Equal(0, ack[26]); // safestrncpy: the NUL stays
        var full = new ZcAckEntryQueueApply { Result = 1, Name = BattlegroundQueues.Name24(new string('x', 23)) }.Encode();
        Assert.Equal(ZcAckEntryQueueApply.PacketLength, full.Length);
        Assert.NotEmpty(new ZcNotifyEntryQueueApply { Name = BattlegroundQueues.Name24(BgName), Rank = 1 }.Encode());
    }
}
