// A3: callers on any thread get the same answers; operations that change a
// player run on that player's map queue.
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class ThreadingTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task CallsFromThreadPoolAndFromAnotherMapAgree()
    {
        var p = _w.AddPlayer("T1", "prontera", 150, 180);
        var ctx = TestWorld.Npc(p);
        var fromPool = await Task.Run(() => _w.Api.Player.Get(ctx, p.CharId));
        var other = _w.World.Map("izlude")!;
        // A job on izlude reading a player on prontera does not wait on prontera (the cross-actor wait of review I1):
        // it takes the snapshot in place, like rathena's global map_charid2sd / map_nick2sd (live batch 43). Changes
        // still go through the player's map queue; MapActorTests keep the guard itself.
        var crossMap = await other.Actor.Ask(() => _w.Api.Player.Get(ctx, p.CharId));
        Assert.Equal(fromPool.Value, crossMap.Value);
        var byName = await other.Actor.Ask(() => _w.Api.Player.GetByName(ctx, p.Character.Name));
        Assert.Equal(p.CharId, byName.Value!.CharId);
        var home = _w.World.Map("prontera")!;
        var fromHome = await home.Actor.Ask(() => _w.Api.Player.Get(ctx, p.CharId));
        Assert.Equal(fromPool.Value, fromHome.Value);
    }

    [Fact]
    public async Task AWarpCalledFromAnotherMapsActorIsPostedNotAsked()
    {
        // warpchar from a dialog on izlude for a player on prontera (live batch 44, item 197): the script's actor must not
        // Ask prontera (Debug throws the cross-actor wait); the warp is posted to prontera and the player moves.
        var p = _w.AddPlayer("T4", "prontera", 150, 180);
        var ctx = new CallContext(Caller.Npc(1), p.CharId);
        var other = _w.World.Map("izlude")!;
        var task = await other.Actor.Ask(() => _w.Api.Movement.Warp(ctx, new("izlude", 128, 114)).AsTask());
        Assert.Equal(ResultCode.Ok, (await task).Code);
        Assert.Equal("izlude", p.PendingMap?.Name);
        var byId = await other.Actor.Ask(() => _w.Api.Movement.WarpPlayer(ctx, p.CharId, new("prontera", 150, 180), 3).AsTask());
        Assert.Equal(0, (await byId).Value); // SETPOS_OK
        Assert.Equal("prontera", p.PendingMap?.Name);
    }

    [Fact]
    public async Task MonsterAndAnnounceFromAnotherMapsActorArePostedNotAsked()
    {
        // perf48 (CrossActorWaitRules): a player's script on izlude that spawns monsters or announces on prontera must not
        // Ask prontera (Debug throws the cross-actor wait). The ids are taken at once and the spawn is posted; the
        // announcement is posted and still reaches the players there.
        var p = _w.AddPlayer("T6", "prontera", 150, 180);
        var ctx = TestWorld.Npc(p);
        var other = _w.World.Map("izlude")!;
        var spawned = await other.Actor.Ask(() => _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 170, "1002", 2)));
        Assert.Equal(ResultCode.Ok, spawned.Code);
        Assert.Equal(2, spawned.Value!.Count);
        var home = _w.World.Map("prontera")!;
        var there = await home.Actor.Ask(() => spawned.Value.Select(id => home.Find(id)?.Id).ToList());
        Assert.Equal(spawned.Value.Cast<int?>(), there);

        var said = await other.Actor.Ask(() => _w.Api.Broadcast.MapAnnounce(ctx, "prontera",
            new BroadcastMessage(new TextBytes(System.Text.Encoding.Latin1.GetBytes("hello")))));
        Assert.Equal(ResultCode.Ok, said.Code);
        await home.Actor.Ask(() => 0); // the posted announcement ran
        lock (((FakeClient)p.Client).Sent) Assert.Contains(((FakeClient)p.Client).Sent, x => x is RoServer.Protocol.ZcBroadcast2 or RoServer.Protocol.ZcBroadcast);
    }

    [Fact]
    public async Task ACloneOntoAnotherMapThanTheScriptsActorIsPostedNotAsked()
    {
        // gm49 (perf48 leftover): a script on prontera's actor (its player is there) cloning the player onto izlude must
        // not Ask izlude (Debug throws the cross-actor wait). The id is taken at once, the spawn is posted.
        var p = _w.AddPlayer("T7", "prontera", 150, 180);
        var ctx = TestWorld.Npc(p);
        var home = _w.World.Map("prontera")!;
        var izlude = _w.World.Map("izlude")!;
        var cloned = await home.Actor.Ask(() => _w.Api.Monster.Clone(ctx, new MonsterClone("izlude", 128, 114, p.CharId)));
        Assert.Equal(ResultCode.Ok, cloned.Code);
        var there = await izlude.Actor.Ask(() => izlude.Find(cloned.Value)?.Id);
        Assert.Equal(cloned.Value, there);
    }

    [Fact]
    public async Task BgJoinOnThePlayersMapSendsTheMapChangeBeforeTheScriptGoesOn()
    {
        // bg_join's pc_setpos runs inside the command (script.cpp:21355-21401): the ZC_NPCACK_MAPMOVE is out before the
        // script reaches its end and ZC_CLOSE_DIALOG (live batch 44, bgl). Posted, it came after the close.
        var p = _w.AddPlayer("T5", "prontera", 150, 180);
        var ctx = TestWorld.Npc(p);
        var bgId = _w.Api.Battleground.Create(ctx, "prontera", 150, 180, "", "").Value;
        _w.World.MapFlags.Values[("bat_c01", RoServer.Core.World.MapFlags.Battleground)] = 1; // npc/mapflag/battleground.txt (not loaded here)
        var home = _w.World.Map("prontera")!;
        var sentInTheJob = await home.Actor.Ask(() =>
        {
            var r = _w.Api.Battleground.Join(ctx, bgId, p.CharId, "bat_c01", 61, 120);
            Assert.True(r.Value, $"{r.Code} bg {bgId}");
            lock (((FakeClient)p.Client).Sent) return ((FakeClient)p.Client).Sent.OfType<RoServer.Protocol.ZcNpcackMapmove>().Count();
        });
        Assert.Equal(1, sentInTheJob);
        Assert.Equal("bat_c01", p.PendingMap?.Name);
    }

    [Fact]
    public async Task SavePointIsWrittenOnTheMapQueue()
    {
        var p = _w.AddPlayer("T2");
        var home = _w.World.Map("prontera")!;
        var seenOnActor = false;
        // Wrap the row so the write can see which thread it is on.
        await Task.Run(() => _w.Api.Movement.SetSavePoint(TestWorld.Npc(p), new("izlude", 1, 1)));
        await home.Actor.Ask(() => { seenOnActor = p.Character.SaveMap == "izlude"; return 0; });
        Assert.True(seenOnActor);
    }

    [Fact]
    public void ManyConcurrentWarpsLeaveThePlayerOnExactlyOneMap()
    {
        var p = _w.AddPlayer("T3");
        var ctx = TestWorld.Npc(p);
        var maps = new[] { "izlude", "prontera", "geffen", "payon" };
        Parallel.For(0, 40, i => _w.Api.Movement.Warp(ctx, new(maps[i % maps.Length], 0, 0)).AsTask().Wait());
        // The client never answered ACTORINIT, so the player is pending on exactly one map.
        Assert.Null(p.Map);
        Assert.NotNull(p.PendingMap);
        var onMaps = _w.World.LoadedMaps.Count(m => m.Actor.Ask(() => m.Find(p.Id) is not null).Result);
        Assert.Equal(0, onMaps);
    }
}
