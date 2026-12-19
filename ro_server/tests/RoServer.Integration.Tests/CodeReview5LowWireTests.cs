// Code review round 5 (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §2.4), the low findings that need
// the database. R5-6: PlayerStore.DrainAsync completed a save's task before it set the queue's Running back to false,
// so a logout continuation that ran Unload right away found the queue still running and kept the save state (and the
// script variables) for good. The test holds the save loop right after the task completed (AfterSaveDone) instead of
// hoping a continuation wins the race.
// R5-4: pc_setpos on a player still loading a map sends no ZC_NPCACK_MAPMOVE, it only tags the rewarp
// (pc.cpp:7115-7120); the next LoadEnd sends the map change to the last destination and returns before connect_new is
// cleared (clif.cpp:10761-10765, 11181). Needs a live compare against rAthena.
// R5-5: bg_team_leave's pc_setpos makes the entry point sd->m, x and y before the deserter status starts (and, on quit,
// before the statuses end); clif_send AREA for a player off the block list goes SELF and to the area there
// (clif.cpp:516-524). The icons went to the old map around the new coordinates.
using System.Buffers.Binary;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class CodeReview5LowWireTests(ServerFixture f)
{
    private sealed class NullClient : RoServer.Core.IClient
    {
        public void Send(RoServer.Protocol.IPacket packet) { }
        public void Disconnect() { }
    }

    [Fact]
    public async Task UnloadRightAfterTheLastSaveCompletedForgetsTheSaveState()
    {
        var user = "r" + Guid.NewGuid().ToString("N")[..10];
        var aid = await f.Server.Accounts.CreateAsync(user, "secret", 'M', f.Config.PasswordIterations);
        var cid = await f.Server.Chars.CreateAsync(new CharacterRow
        {
            AccountId = aid, CharNum = 0, Name = "R" + user[1..], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = "prontera", LastX = 156, LastY = 191, SaveMap = "prontera", SaveX = 156, SaveY = 191, Sex = "M",
        }, []);
        var db = new Db(f.Config.Database);
        var chars = new CharStore(db);
        var store = new PlayerStore(db, chars);
        var p = new Player(new NullClient(), aid, 0, (await chars.GetAsync(cid))!);
        await store.LoadAsync(p);

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.AfterSaveDone = () => release.Task; // the save loop stops right after it completed the task
        try
        {
            await store.SaveAsync(new SaveSnapshot(p));
            store.Unload(p.CharId); // what the logout continuation does
            Assert.False(store.Tracks(p.CharId)); // before R5-6 the queue was still Running here and everything stayed
        }
        finally { release.SetResult(); }
    }

    private static List<ushort> Ids(List<byte[]> got) => [.. got.Select(b => BinaryPrimitives.ReadUInt16LittleEndian(b))];

    [Fact]
    public async Task AWarpWhileLoadingAMapSendsOneMapChangeAtTheNextLoadEnd()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var world = f.Server.World;
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = world.OnlineByChar(cid)!;
        await TestWait.Until(() => live.OnMap);
        Assert.True(live.OnMap);

        Assert.True(await world.WarpAsync(live, "prontera", 150, 150));
        await c.Map!.ExpectAsync(ZcNpcackMapmove.PacketId);
        Assert.True(await world.WarpAsync(live, "prontera", 160, 165)); // still loading the first one
        Assert.DoesNotContain(ZcNpcackMapmove.PacketId, Ids(await c.Map.DrainAsync(0.5))); // before R5-4 a second one came now

        await c.Map.SendAsync(new CzNotifyActorinit()); // LoadEnd of the first warp: the rewarp
        var move = ZcNpcackMapmove.Decode(await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId));
        Assert.Equal((160, 165), (move.X, move.Y));
        Assert.False(live.OnMap);
        await c.Map.SendAsync(new CzNotifyActorinit());
        await TestWait.Until(() => live.OnMap);
        Assert.True(live.OnMap);
        Assert.Equal((160, 165), (live.X, live.Y));
    }

    // Live batch 44 (bgl): sent to another map and back while loading, the player's LoadEnd on the first map is still a
    // map change. pc_setpos set sd->state.changemap for both warps and the rewarp's LoadEnd returns before clearing it
    // (clif.cpp:10761-10765, 11182), so clif_pet_autofeed_status (CONFIG_PET_AUTOFEED) goes out (clif.cpp:11014-11019).
    [Fact]
    public async Task BackOnTheMapLeftWhileLoadingIsStillAMapChangeForThePetAutofeedConfig()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var world = f.Server.World;
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var live = world.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(() => live.OnMap);
        await c.Map!.DrainAsync(0.3);

        Assert.True(await world.WarpAsync(live, "izlude", 128, 114));
        await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        Assert.True(await world.WarpAsync(live, "prontera", 160, 165)); // still loading izlude
        await c.Map.SendAsync(new CzNotifyActorinit()); // the rewarp
        await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        await c.Map.SendAsync(new CzNotifyActorinit());
        await TestWait.Until(() => live.OnMap);
        var configs = (await c.Map.DrainAsync(0.5)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcConfig.PacketId)
            .Select(b => ZcConfig.Decode(b).ConfigType).ToList();
        Assert.Equal([2u, 1u, 3u, 5u], configs); // CONFIG_PET_AUTOFEED (pet_autofeed_always), CALL, HOMUNCULUS_AUTOFEED, DISABLE_SHOWCOSTUMES
    }

    // Live batch 44 (bgw): MAPTYPE_BATTLEFIELD is in the sd->state.changemap part of clif_parse_LoadEndAck, after
    // clif_reputation_list (clif.cpp:11041, 11070-11075); a warp to another cell of the battleground map sends none.
    [Fact]
    public async Task TheBattlefieldMapTypeFollowsTheReputationListOnlyOnAMapChange()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var world = f.Server.World;
        Assert.True(world.MapFlags.On("bat_c01", Core.World.MapFlags.Battleground)); // npc/mapflag/battleground.txt
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var live = world.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(() => live.OnMap);
        await c.Map!.DrainAsync(0.3);

        async Task<List<ushort>> WarpAndLoad(int x, int y)
        {
            Assert.True(await world.WarpAsync(live, "bat_c01", x, y));
            await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
            await c.Map.SendAsync(new CzNotifyActorinit());
            await TestWait.Until(() => live.OnMap);
            return Ids(await c.Map.DrainAsync(0.5));
        }
        var ids = await WarpAndLoad(61, 120);
        var repute = ids.IndexOf(ZcReputeInfo.PacketId);
        Assert.True(repute >= 0 && ids.IndexOf(ZcNotifyMapproperty2.PacketId) > repute, string.Join(",", ids.Select(i => i.ToString("x4"))));
        Assert.DoesNotContain(ZcNotifyMapproperty2.PacketId, await WarpAndLoad(62, 120)); // same map: no changemap
    }

    // Live batch 44 (bgw): bg_flee_penalty (20, battle.cpp:8662) cuts a player's FLEE on a battleground
    // (status_calc_flee, status.cpp:7614-7621), and LoadEnd refreshes it right after clif_reputation_list when the
    // previous or the new map has the penalty (clif.cpp:11049-11054).
    [Fact]
    public async Task TheBattlegroundFleePenaltyIsSentRightAfterTheReputationList()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var world = f.Server.World;
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var live = world.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(() => live.OnMap);
        await c.Map!.DrainAsync(0.3);
        var flee = live.Status.Flee;

        async Task<int> WarpAndLoad(string map, int x, int y)
        {
            Assert.True(await world.WarpAsync(live, map, x, y));
            await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
            await c.Map.SendAsync(new CzNotifyActorinit());
            await TestWait.Until(() => live.OnMap);
            var got = await c.Map.DrainAsync(0.5);
            var repute = got.FindIndex(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcReputeInfo.PacketId);
            Assert.True(repute >= 0);
            Assert.True(BinaryPrimitives.ReadUInt16LittleEndian(got[repute + 1]) == ZcParChange.PacketId, string.Join(",", got.Skip(repute).Select(b => BinaryPrimitives.ReadUInt16LittleEndian(b).ToString("x4"))));
            var next = ZcParChange.Decode(got[repute + 1]);
            Assert.Equal(50, next.VarId); // SP_FLEE1
            return next.Count;
        }
        Assert.Equal(flee - flee * 20 / 100, await WarpAndLoad("bat_c01", 61, 120));
        Assert.Equal(flee, await WarpAndLoad("prontera", 156, 191)); // leaving: sd->state.pmap is the battleground

        // out through the entry point (bgw): sd->state.pmap is not a battleground, so no refresh after the reputation
        // list, but status_calc_pc at the end of LoadEnd still sends the new FLEE (clif.cpp:11091); with nothing else
        // to send in between it also comes right after ZC_REPUTE_INFO, as rathena's did in bgw
        await WarpAndLoad("bat_c01", 61, 120);
        Assert.True(await world.WarpAsync(live, "prontera", 156, 191));
        await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        live.PrevMap = "izlude"; // what the entry point detour leaves in sd->state.pmap
        await c.Map.SendAsync(new CzNotifyActorinit());
        await TestWait.Until(() => live.OnMap);
        var got = await c.Map.DrainAsync(0.5);
        var repute = got.FindIndex(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcReputeInfo.PacketId);
        Assert.Contains(got.Skip(repute), b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcParChange.PacketId
            && ZcParChange.Decode(b) is { VarId: 50 } x && x.Count == flee);
    }

    [Fact]
    public async Task AWarpBeforeTheFirstLoadEndKeepsTheLoginPartForTheLoadEndAfterTheRewarp()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var world = f.Server.World;
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        await c.EnterCharAsync();
        var zone = await c.SelectAsync(0);
        c.Map = new TestConnection(PacketLengths.Load(f.LengthsFile));
        await c.Map.ConnectAsync(zone.Ip, zone.Port);
        await c.Map.SendAsync(new CzEnter2 { Aid = c.Aid, Gid = zone.Cid, AuthCode = c.Accept!.LoginId1, ClientTime = 0, Sex = c.Accept.Sex });
        await c.Map.ExpectAsync(ZcAcceptEnter.PacketId);
        await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        var live = world.OnlineByChar((int)zone.Cid)!;
        Assert.True(await world.WarpAsync(live, "prontera", 160, 165)); // loading the login map: only the rewarp tag
        Assert.DoesNotContain(ZcNpcackMapmove.PacketId, Ids(await c.Map.DrainAsync(0.5)));

        await c.Map.SendAsync(new CzNotifyActorinit());
        var move = ZcNpcackMapmove.Decode(await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId));
        Assert.Equal((160, 165), (move.X, move.Y));
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.ExpectAsync(ZcSkillinfoList.PacketId); // connect_new is still set: the login part of LoadEnd runs
        await TestWait.Until(() => live.OnMap);
        Assert.Equal((160, 165), (live.X, live.Y));
    }

    private async Task<(TestClient C, Player Live)> EnterAsync(int x, int y)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, y);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var live = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(() => live.OnMap);
        Assert.True(live.OnMap);
        return (c, live);
    }

    private static async Task<int> JoinQueueTeamAsync(GameWorld world, Player live)
    {
        var bgId = await live.Map!.Actor.Ask(() =>
        {
            var t = world.Battlegrounds.Create("prontera", BattlegroundTeamInfo.Empty);
            Assert.True(world.Battlegrounds.Join(t, live, true)); // the entry point: where the player stands
            return t;
        });
        Assert.NotNull(world.Data.Battlegrounds.Get(bgId)); // battleground_db.find(bg_id): the deserter status starts
        return bgId;
    }

    private static int DeserterIcon(GameWorld world) =>
        world.Data.StatusChanges.Get(world.Data.StatusChanges.IdOf("ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT"))!.Icon;

    private static async Task<bool> SeesAsync(TestConnection c, Func<byte[], bool> match, double seconds = 2)
    {
        foreach (var b in await c.DrainAsync(seconds)) if (match(b)) return true;
        return false;
    }

    [Fact]
    public async Task TheDeserterIconOfAWarpOutOfTheBattlegroundGoesToTheEntryPointArea()
    {
        var world = f.Server.World;
        var (a, live) = await EnterAsync(156, 191);
        var (b, _) = await EnterAsync(156, 186); // stands next to the entry point
        await using var _a = a;
        await using var _b = b;
        await JoinQueueTeamAsync(world, live);
        var izlude = world.Data.Maps["izlude"];
        var (tx, ty) = (from x in Enumerable.Range(20, izlude.Width - 40)
                        from y in Enumerable.Range(20, izlude.Height - 40)
                        where izlude.Walkable(x, y) && (Math.Abs(x - 156) > 30 || Math.Abs(y - 191) > 30)
                        select (x, y)).First();
        await b.Map!.DrainAsync(0.3);

        Assert.True(await world.WarpAsync(live, "izlude", tx, ty)); // leaves the team: first to the entry point
        var icon = DeserterIcon(world);
        // before R5-5 the icon went to the area of prontera around the izlude cell
        Assert.True(await SeesAsync(b.Map, p => BinaryPrimitives.ReadUInt16LittleEndian(p) == ZcMsgStateChange3.PacketId
            && ZcMsgStateChange3.Decode(p) is { State: 1 } s && s.Aid == (uint)live.Id && s.Index == icon));
    }

    [Fact]
    public async Task TheQuitIconsOfABattlegroundMemberGoToTheEntryPointArea()
    {
        var world = f.Server.World;
        var (a, live) = await EnterAsync(156, 191);
        var (b, _) = await EnterAsync(156, 186);
        await using var _b = b;
        await JoinQueueTeamAsync(world, live);
        var key = ("izlude", MapFlags.Battleground);
        Assert.False(world.MapFlags.Values.ContainsKey(key));
        world.MapFlags.Values[key] = 1; // a battleground map: the warp there keeps the team
        try
        {
            Assert.True(await world.WarpAsync(live, "izlude", 128, 114));
            await a.Map!.ExpectAsync(ZcNpcackMapmove.PacketId);
            await a.Map.SendAsync(new CzNotifyActorinit());
            await TestWait.Until(() => live.OnMap);
            Assert.True(live.OnMap);
            Assert.NotEqual(0, Battlegrounds.BgIdOf(live));
            var izlude = live.Map!;
            await izlude.Actor.Ask(() => StatusChange.Start(izlude, null, live, Sc.Blessing, 10000, 7, 0, 0, 0, 300_000, ScStart.NoAvoid));
            var blessing = world.Data.StatusChanges.Get(Sc.Blessing)!.Icon;
            await b.Map!.DrainAsync(0.3);

            await a.DisposeAsync(); // map_quit: bg_team_leave moves the player to the entry point first
            var got = await b.Map.DrainAsync(3);
            uint aid = (uint)live.Id;
            Assert.Contains(got, p => BinaryPrimitives.ReadUInt16LittleEndian(p) == ZcMsgStateChange3.PacketId
                && ZcMsgStateChange3.Decode(p) is { State: 1 } s && s.Aid == aid && s.Index == DeserterIcon(world));
            Assert.Contains(got, p => BinaryPrimitives.ReadUInt16LittleEndian(p) == ZcMsgStateChange.PacketId
                && ZcMsgStateChange.Decode(p) is { State: 0 } s && s.Aid == aid && s.Index == blessing);
        }
        finally { world.MapFlags.Values.TryRemove(key, out _); }
    }
}
