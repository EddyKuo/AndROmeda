// IDuelApi, IBattlegroundApi and IWaitingRoomApi (GameApi/PvpBattle.cs, Core/Api/DuelApiService.cs, BattlegroundApiService.cs, WaitingRoomApiService.cs) on the real data:
// rathena script.cpp waitingroom ... warpwaitingpc, bg_* and atcommand.cpp duel (commit 1c33058).
using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using RoServer.Core.Social;
using RoServer.Core.Units;

namespace RoServer.GameApi.Tests;

public sealed class PvpBattleApiTests : IDisposable
{
    private readonly TestWorld _t = new();

    public void Dispose() => _t.Dispose();

    private static readonly CallContext Sys = new(Caller.System);

    private Npc Guide()
    {
        var nd = _t.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "prontera", X = 150, Y = 180, Name = Encoding.Latin1.GetBytes("Arena Guide"), ExName = "arena_guide_test", Class = 111,
        });
        var m = _t.World.Map("prontera")!;
        OnMap.Run(m, () => 0); // the NPC is placed
        return nd;
    }

    private bool JoinRoom(Player p, Npc nd)
    {
        var m = _t.World.Map("prontera")!;
        return OnMap.Run(m, () => ChatRooms.OfNpc(m, nd) is { } cd && ChatRooms.Join(m, p, cd.Id, []));
    }

    [Fact]
    public void WaitingRoomStateUsersAndWarp()
    {
        var nd = Guide();
        var api = _t.Api.WaitingRoom;
        Assert.Equal(ResultCode.NotFound, api.State(Sys, nd.Id).Code);
        Assert.True(api.Create(Sys, nd.Id, "Arena"u8.ToArray(), 5, "arena_guide_test::OnFull", 3, 0, 1, 275).Ok);
        Assert.Equal(ResultCode.InvalidArgument, api.Create(Sys, nd.Id, "Again"u8.ToArray(), 5, "", 3, 0, 1, 275).Code);
        var a = _t.AddPlayer("RoomA", x: 151, y: 180);
        var b = _t.AddPlayer("RoomB", x: 152, y: 180);
        Assert.True(JoinRoom(a, nd));
        Assert.True(JoinRoom(b, nd));
        var st = api.State(Sys, nd.Id).Value!;
        Assert.Equal((2, 5, 3, "Arena", "arena_guide_test::OnFull"), (st.Users, st.Limit, st.Trigger, Encoding.Latin1.GetString(st.Title), st.Event));
        Assert.Equal([a.AccountId, b.AccountId], api.Users(Sys, nd.Id).Value!);
        Assert.True(api.SetEvent(Sys, nd.Id, false).Ok);
        Assert.Equal(0x83, api.State(Sys, nd.Id).Value!.Trigger);
        var warped = api.WarpUsers(Sys, nd.Id, "izlude", 128, 114, 1);
        Assert.Equal([a.AccountId], warped.Value!); // the one waiting longest
        Assert.Equal([b.AccountId], api.Users(Sys, nd.Id).Value!);
        Assert.True(api.KickAll(Sys, nd.Id).Ok);
        Assert.Empty(api.Users(Sys, nd.Id).Value!);
        Assert.True(api.Delete(Sys, nd.Id).Ok);
        Assert.Equal(ResultCode.NotFound, api.Delete(Sys, nd.Id).Code);
    }

    /// <summary>Runs job like a script on the npc-events actor: any wait on a map actor throws (review I1).</summary>
    private T OnScriptActor<T>(Func<T> job)
    {
        var actor = new RoServer.Core.World.MapActor("npc-events", _t.World.Clock);
        T r = default!;
        actor.Post(() => r = job());
        actor.Pump();
        return r;
    }

    private void Settle()
    {
        var m = _t.World.Map("prontera")!;
        OnMap.Run(m, () => 0); // the posted jobs ran
    }

    [Fact]
    public async Task ScriptsUseRoomsAndTeamsWithoutWaitingOnTheMap()
    {
        var nd = Guide();
        var room = _t.Api.WaitingRoom;
        var bg = _t.Api.Battleground;
        Assert.True(OnScriptActor(() => room.Create(Sys, nd.Id, "Arena"u8.ToArray(), 5, "", 3, 0, 1, 275)).Ok);
        Assert.Equal(0, OnScriptActor(() => room.State(Sys, nd.Id)).Value!.Users); // the room is there at once
        Settle();
        var a = _t.AddPlayer("ScriptA", x: 151, y: 180);
        var b = _t.AddPlayer("ScriptB", x: 152, y: 180);
        Assert.True(JoinRoom(a, nd));
        Assert.True(JoinRoom(b, nd));
        Assert.True(_t.Api.World.SetMapFlag(Sys, "prontera", 51, 1).Ok);
        var team = OnScriptActor(() => bg.FromWaitingRoom(Sys, nd.Id, "prontera", 150, 150, "", ""));
        Assert.Equal([a.Id, b.Id], team.Value!.Joined);
        var mob = OnScriptActor(() => bg.SpawnMonster(Sys, team.Value.BgId, "prontera", 160, 180, "Barricade", 1002, ""));
        Assert.NotEqual(0, mob.Value);
        // Flavius: setunitdata UMOB_DMGIMMUNE right after bg_monster, before the posted spawn ran (batch 12 found it failed)
        Assert.True(OnScriptActor(() => _t.Api.Unit.SetData(Sys, mob.Value, RoServer.Core.Units.ScriptUnits.UmobDmgImmune, 1, null)).Ok);
        Assert.True(OnScriptActor(() => bg.SetMonsterTeam(Sys, mob.Value, team.Value.BgId)).Ok);
        Assert.Equal([a.AccountId], OnScriptActor(() => room.WarpUsers(Sys, nd.Id, "izlude", 128, 114, 1)).Value!);
        Assert.True(OnScriptActor(() => room.KickAll(Sys, nd.Id)).Ok);
        Assert.True(OnScriptActor(() => room.Delete(Sys, nd.Id)).Ok);
        Assert.Equal(ResultCode.NotFound, OnScriptActor(() => room.State(Sys, nd.Id)).Code);
        Settle();
        var m = _t.World.Map("prontera")!;
        Assert.Equal(team.Value.BgId, await m.Actor.Ask(() => m.Find(mob.Value) is Mob md ? RoServer.Core.Battle.Battlegrounds.BgIdOf(md) : -1));
        Assert.True(await m.Actor.Ask(() => m.Find(mob.Value) is Mob md && md.ImmuneAttack));
        Assert.Null(await m.Actor.Ask(() => ChatRooms.OfNpc(m, nd)));
    }

    /// <summary>
    /// SetData looks for the monster on the maps and among the spawns still posted. The spawn ends between the two looks
    /// here (962, R9-3): the ids are hashed when the pending spawns are read, and that is when the map gets to run.
    /// </summary>
    [Fact]
    public void ASpawnThatEndsWhileSetDataLooksForItIsFound()
    {
        var hook = new HashHook();
        typeof(Core.Api.GameApiFacade).GetField("<PendingSpawns>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_t.Api, new ConcurrentDictionary<int, Core.World.MapInstance>(hook));
        var m = _t.World.Map("prontera")!;
        using ManualResetEventSlim held = new(), spawned = new();
        m.Actor.Post(() => held.Wait(TimeSpan.FromSeconds(30)));
        var mob = OnScriptActor(() => _t.Api.Battleground.SpawnMonster(Sys, 0, "prontera", 160, 180, "Barricade", 1002, "")).Value;
        m.Actor.Post(spawned.Set);
        hook.OnRead = () => { held.Set(); Assert.True(spawned.Wait(TimeSpan.FromSeconds(30))); };
        var set = OnScriptActor(() => _t.Api.Unit.SetData(Sys, mob, ScriptUnits.UmobDmgImmune, 1, null));
        Assert.Null(hook.OnRead); // the spawn did end in the middle of it
        Assert.Equal(ResultCode.Ok, set.Code);
        Assert.True(OnMap.Run(m, () => m.Find(mob) is Mob { ImmuneAttack: true }));
    }

    /// <summary>Runs OnRead once, on the thread that armed it, when a key is hashed.</summary>
    private sealed class HashHook : IEqualityComparer<int>
    {
        private Action? _onRead;
        private int _thread;
        public Action? OnRead
        {
            get => _onRead;
            set => (_onRead, _thread) = (value, Environment.CurrentManagedThreadId);
        }

        public bool Equals(int x, int y) => x == y;

        public int GetHashCode(int id)
        {
            if (Environment.CurrentManagedThreadId == _thread && Interlocked.Exchange(ref _onRead, null) is { } run) run();
            return id;
        }
    }

    [Fact]
    public void BattlegroundJoinNeedsTheMapflag()
    {
        var api = _t.Api.Battleground;
        var p = _t.AddPlayer("BgOne");
        var id = api.Create(Sys, "-", 0, 0, "", "").Value;
        Assert.NotEqual(0, id);
        Assert.Equal(0, api.Create(Sys, "nowhere_map", 1, 1, "", "").Value); // Invalid Map
        Assert.Equal(ResultCode.InvalidArgument, api.Join(Sys, id, p.CharId, "prontera", 156, 191).Code);
        Assert.True(_t.Api.World.SetMapFlag(Sys, "prontera", 51, 1).Ok); // MF_BATTLEGROUND
        Assert.True(api.Join(Sys, id, p.CharId, "prontera", 156, 191).Value);
        Assert.Equal(id, api.TeamOf(Sys, p.CharId).Value);
        Assert.Equal([p.AccountId], api.Members(Sys, id).Value!);
        Assert.True(api.Leave(Sys, p.CharId, false).Ok);
        Assert.Equal(0, api.TeamOf(Sys, p.CharId).Value);
        Assert.True(api.Destroy(Sys, id).Ok);
        Assert.Equal(ResultCode.NotFound, api.Members(Sys, id).Code);
    }

    [Fact]
    public void BattlegroundInfoReadsTheDatabase()
    {
        var info = _t.Api.Battleground.Info(Sys, "Tierra Gorge");
        Assert.True(info.Ok);
        Assert.Equal((1, 6, 15, 80), (info.Value!.Id, info.Value.RequiredPlayers, info.Value.MaxPlayers, info.Value.MinLevel));
        Assert.Contains("bat_a01", info.Value.Maps);
        Assert.Equal(ResultCode.NotFound, _t.Api.Battleground.Info(Sys, "No Such Battle").Code);
        Assert.True(_t.Api.Battleground.Reserve(Sys, "bat_a01", true, false).Value);
        Assert.False(_t.Api.Battleground.Reserve(Sys, "prontera", true, false).Value);
    }

    [Fact]
    public void DuelCommandsRunForTheGm()
    {
        var a = _t.AddPlayer("DuelA");
        var b = _t.AddPlayer("DuelB");
        var gm = new CallContext(Caller.Gm(a.AccountId, 99), a.CharId);
        var r = _t.Api.Duel.Command(gm, DuelCommand.Duel, "DuelB", "@duel");
        Assert.True(r.Ok);
        Assert.True(r.Value!.Ok);
        var did = _t.Api.Duel.DuelOf(Sys, a.CharId).Value;
        Assert.NotEqual(0, did);
        var accept = _t.Api.Duel.Command(new CallContext(Caller.Gm(b.AccountId, 99), b.CharId), DuelCommand.Accept, "", "@accept");
        Assert.True(accept.Value!.Ok);
        Assert.Equal(did, _t.Api.Duel.DuelOf(Sys, b.CharId).Value);
        Assert.Equal(ResultCode.NotPermitted, _t.Api.Duel.Command(new CallContext(Caller.Npc(1), a.CharId), DuelCommand.Leave, "", "@leave").Code);
    }
}
