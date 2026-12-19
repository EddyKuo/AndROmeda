// boss55 over real sockets: ro_server's map-wide boss marks (ZC_ROSERVER_BOSS_MARKS 0x7f00, Core/World/MapInstance.BossMarks.cs),
// on by default (ServerConfig.MinimapBossMarks) and absent when turned off, as rathena.
using System.Buffers.Binary;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection2.Name)]
public sealed class BossMarksWireTests(ServerFixture f)
{
    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private async Task<(TestClient Client, List<byte[]> Entered)> EnterAsync(int x, int y, int group)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var p = f.Server.World.OnlineByAccount((int)c.Aid)!;
        await TestWait.Until(() => p.OnMap);
        return (c, await c.Map!.DrainAsync(0.5));
    }

    private static List<ZcRoserverBossMarks> Marks(List<byte[]> packets) =>
        packets.Where(b => Id(b) == ZcRoserverBossMarks.PacketId).Select(b => ZcRoserverBossMarks.Decode(b)).ToList();

    [Fact]
    public async Task AnMvpSpawnedAnywhereOnTheMapIsMarkedForEveryPlayerAndRemovedWhenKilled()
    {
        Assert.True(f.Server.World.Data.MinimapBossMarks); // the server default
        var (gm, gmEntered) = await EnterAsync(156, 191, 99);
        await using var _gm = gm;
        Assert.Contains(Marks(gmEntered), m => m.Full == 1); // the whole list on entering, even when empty
        var (far, _) = await EnterAsync(156, 240, 0); // 49 cells north: out of sight of the GM and the monster
        await using var _far = far;

        await gm.SayAsync("@monster BAPHOMET 1");
        var spawned = Marks(await far.Map!.DrainAsync(1, l => Marks(l).Any(m => m.Marks.Any(e => e.MobClass == 1039))));
        var mark = spawned.SelectMany(m => m.Marks).First(e => e.MobClass == 1039);
        Assert.Equal(2, mark.BossType);
        Assert.True(Math.Abs(mark.Y - 191) < 20);

        await gm.SayAsync("@killmonster2");
        var gone = Marks(await far.Map.DrainAsync(1, l => Marks(l).Any(m => m.Marks.Any(e => e.Gid == mark.Gid && e.BossType == 0))));
        Assert.Contains(gone.SelectMany(m => m.Marks), e => e.Gid == mark.Gid && e.BossType == 0);

        // a warp on the same map is a map change for the client (ZC_NPCACK_MAPMOVE clears its marks): the list comes again
        await gm.SayAsync("@warp prontera 156 200");
        await gm.Map!.ExpectAsync(ZcNpcackMapmove.PacketId);
        await gm.Map.SendAsync(new CzNotifyActorinit());
        var again = Marks(await gm.Map.DrainAsync(1, l => Marks(l).Any(m => m.Full == 1)));
        Assert.Contains(again, m => m.Full == 1);
    }

    [Fact]
    public async Task OffSendsNoCustomPacket()
    {
        var data = f.Server.World.Data;
        data.MinimapBossMarks = false;
        try
        {
            var (gm, entered) = await EnterAsync(156, 191, 99);
            await using var _gm = gm;
            await gm.SayAsync("@monster BAPHOMET 1");
            var after = await gm.Map!.DrainAsync(1);
            await gm.SayAsync("@killmonster2");
            after.AddRange(await gm.Map.DrainAsync(0.5));
            Assert.Empty(Marks(entered));
            Assert.Empty(Marks(after));
        }
        finally { data.MinimapBossMarks = true; }
    }

    [Fact]
    public async Task TheConvexMirrorOnAMapWithoutABossMonsterSaysSo()
    {
        // Convex_Mirror (12214) "sc_start SC_BOSSMAPINFO,600000,0"; prontera has no boss_monster line, so
        // clif_bossmapinfo(BOSS_INFO_NOT) and the status fails (status.cpp:11234-11245)
        var (c, _) = await EnterAsync(156, 191, 0);
        await using var _c = c;
        var cid = (int)c.CharList!.Characters[0].Gid;
        await f.Server.Gm.RunAsync(RoServer.GameApi.Caller.Gm(1, 99), cid, "@item 12214 1");
        await c.Map!.DrainAsync(0.3);
        var p = f.Server.World.OnlineByAccount((int)c.Aid)!;
        var index = p.Inventory.First(i => i.NameId == 12214).Index;
        await c.Map.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
        var got = await c.Map.DrainAsync(2, l => l.Any(b => Id(b) == ZcBossInfo.PacketId));
        var info = ZcBossInfo.Decode(got.First(b => Id(b) == ZcBossInfo.PacketId));
        Assert.Equal(0, info.Type);
        Assert.False(p.Sc.Has(RoServer.Core.Status.Sc.BossMapInfo));
    }
}
