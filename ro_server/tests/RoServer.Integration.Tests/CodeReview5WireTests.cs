// Code review round 5 (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §2.4), R5-2: map_quit runs
// bg_team_leave(sd, true, true) whether or not the player is in the block list (map.cpp:2253-2254); with the queue
// system it moves the player to the entry point and starts the deserter status before the save
// (battleground.cpp:584-617). A battleground member who closed the client while loading a map (on no map yet, only
// PendingMap) skipped that here: the save kept the warp's destination, and the deserter status, started only after the
// save by GameWorld.RemoveOnline on a player already off every map, was lost.
using Dapper;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class CodeReview5WireTests(ServerFixture f)
{
    [Fact]
    public async Task QuittingWhileLoadingAMapStillLeavesTheBattlegroundWithTheEntryPointAndTheDeserterStatus()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var world = f.Server.World;
        int cid;
        int bgId;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            var live = world.OnlineByChar(cid)!;
            await TestWait.Until(() => live.OnMap);
            var map = live.Map!;
            // bg_team_join with is_queue: the entry point is where the player stands (prontera 156,191)
            bgId = await map.Actor.Ask(() =>
            {
                var t = world.Battlegrounds.Create("prontera", BattlegroundTeamInfo.Empty);
                Assert.True(world.Battlegrounds.Join(t, live, true));
                return t;
            });
            // a warp on the same map: off the block list, loading it again (PendingMap), still in the team
            Assert.True(await world.WarpAsync(live, "prontera", 150, 150));
            await c.Map!.ExpectAsync(ZcNpcackMapmove.PacketId);
            Assert.False(live.OnMap);
            Assert.Equal(bgId, Battlegrounds.BgIdOf(live));
        } // the client closes before CZ_NOTIFY_ACTORINIT
        await TestWait.Until(() => world.OnlineByChar(cid) is null);
        Assert.Null(world.OnlineByChar(cid));

        var row = await f.Server.Chars.GetAsync(cid);
        Assert.Equal(("prontera", (short)156, (short)191), (row!.LastMap, row.LastX, row.LastY)); // the entry point
        var deserter = world.Data.StatusChanges.IdOf("ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT");
        await using var db = await new Db(f.Config.Database).OpenAsync();
        var types = (await db.QueryAsync<short>("SELECT type FROM sc_data WHERE char_id = @cid", new { cid })).Select(t => (int)t).ToList();
        // battleground_db.find(bg_id): the team id stands for the battleground type, as in rathena
        if (world.Data.Battlegrounds.Get(bgId) is not null) Assert.Contains(deserter, types);
        else Assert.DoesNotContain(deserter, types);
    }
}
