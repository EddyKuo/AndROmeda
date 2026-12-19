// The Game API inside the running server: events from the map server,
// autosave, and GM commands going through the API.
using System.Buffers.Binary;
using System.Text;
using RoServer.GameApi;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class ApiWiringTests(ServerFixture f)
{
    [Fact] // M1-9
    public async Task LoginMapLoadedAndLogoutEvents()
    {
        var user = await f.NewAccountWithCharAsync();
        var name = "C" + user[1..];
        var got = new List<GameEvent>();
        void Add(GameEvent e) { lock (got) if (e is PlayerLogin l && l.Name == name || e is PlayerLogout o && o.Name == name || e is PlayerMapLoaded) got.Add(e); }
        using var sub = f.Server.Api.Events.Subscribe<GameEvent>(Add);
        int charId;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            charId = (int)c.CharList!.Characters[0].Gid;
            await c.SayAsync("x"); // make sure LoadEnd has run on the map queue
            await c.Map!.ExpectAsync(ZcNotifyPlayerchat.PacketId);
            await c.Map.SendAsync(new CzReqDisconnect { Type = 0 });
            await c.Map.ExpectAsync(ZcAckReqDisconnect.PacketId);
        }
        bool HasLogout() { lock (got) return got.OfType<PlayerLogout>().Any(); }
        await TestWait.Until(() => HasLogout());
        List<GameEvent> mine;
        lock (got) mine = got.Where(e => e switch { PlayerLogin l => l.CharId == charId, PlayerLogout l => l.CharId == charId, PlayerMapLoaded m => m.CharId == charId, _ => false }).ToList();
        Assert.Equal([typeof(PlayerLogin), typeof(PlayerMapLoaded), typeof(PlayerLogout)], mine.Select(e => e.GetType()));
        Assert.Equal(new PlayerMapLoaded(charId, "prontera", 156, 191) { Seq = mine[1].Seq }, mine[1]);
        Assert.True(mine[0].Seq < mine[1].Seq && mine[1].Seq < mine[2].Seq);
    }

    [Fact] // §3.2 #8: autosave writes the position while the player stays online
    public async Task AutosaveWritesPositionWithoutLoggingOut()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 150, 180);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.SendAsync(new CzRequestMove2 { Dest = new Pos(152, 180, 0) });
        await c.Map.ExpectAsync(ZcNotifyPlayermove.PacketId);
        var live = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(async () => await live.Map!.Actor.Ask(() => (live.X, live.Y) == (152, 180) && !live.IsWalking)); // 2 cells at 150 ms
        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        var row = await f.Server.Chars.GetAsync((int)c.CharList!.Characters[0].Gid);
        Assert.Equal(("prontera", (short)152, (short)180), (row!.LastMap, row.LastX, row.LastY));
        // A second save must not duplicate items (new items got their DbId back).
        await f.Server.Map.SaveAllAsync();
        var items = await f.Server.Players.CountItemsAsync(row.CharId);
        Assert.Equal(3, items);
    }

    [Fact]
    public async Task GmWhereAndKickGoThroughTheApi()
    {
        var gmUser = await f.NewAccountWithCharAsync(group: 99);
        var victimUser = await f.NewAccountWithCharAsync("prontera", 160, 180);
        await using var gm = new TestClient(f);
        await gm.EnterMapAsync(gmUser);
        await using var victim = new TestClient(f);
        await victim.EnterMapAsync(victimUser);

        string Text(byte[] p) => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0');
        await gm.SayAsync($"@where {victim.Name}");
        Assert.Equal($"{victim.Name} prontera 160 180", Text(await gm.Map!.ExpectAsync(ZcNotifyPlayerchat.PacketId)));
        await gm.SayAsync($"@kick {victim.Name}"); // ACMD_FUNC(kick): clif_GM_kick, no line for the GM
        await Assert.ThrowsAnyAsync<Exception>(async () => { while (await victim.Map!.NextAsync(TimeSpan.FromSeconds(5)) is not null) { } throw new EndOfStreamException(); });
        await gm.SayAsync("@nonsense");
        Assert.Equal("@nonsense is Unknown Command.", Text(await gm.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId)));
    }
}
