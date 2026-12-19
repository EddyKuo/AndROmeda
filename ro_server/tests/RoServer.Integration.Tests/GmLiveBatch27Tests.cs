// Fixes from the 2026-12-16 live comparison against rathena (acceptance batch 27) that need the whole server: GM
// commands typed in chat. Expected answers come from rathena src/map/atcommand.cpp (commit 1c33058), GPL-3.0.
using System.Buffers.Binary;
using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class GmLiveBatch27Tests(ServerFixture f)
{
    private static readonly CallContext System = new(Caller.System);

    private static async Task<List<string>> ChatLinesAsync(TestClient c) =>
        [.. (await c.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0'))];

    // ACMD_FUNC(save) (atcommand.cpp:954-972): pc_setsavepoint at the GM's cell, msg 6. Live batch 27: rathena answered
    // "Your save point has been changed.", ro_server msg 81 and "@save failed." (Movement.SetSavePoint refused GM callers),
    // so the next @load went to the old save point.
    [Fact]
    public async Task SaveSetsTheSavePointForAGmInChat()
    {
        var user = await f.NewAccountWithCharAsync("izlude", 128, 114, 99);
        var c = new TestClient(f);
        await using var _ = c;
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        var cid = (int)c.CharList!.Characters[0].Gid;
        await c.SayAsync("@save");
        Assert.Equal(["Your save point has been changed."], await ChatLinesAsync(c));
        await c.SayAsync("@warp prontera 156 191");
        Assert.Equal(["Warped."], await ChatLinesAsync(c));
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.DrainAsync(0.5);
        await c.SayAsync("@load");
        Assert.Equal(["Warping to save point."], await ChatLinesAsync(c));
        Assert.Equal(new MapPosition("izlude", 128, 114), f.Server.Api.Player.Get(System, cid).Value!.Position);
    }

    // ACMD_FUNC(pvpon) (atcommand.cpp:1880-1893): map_setmapflag (map property, ranking) before clif_displaymessage. Live
    // batch 27: ro_server answered "PvP: On." before the ZC_MAPPROPERTY_R2 lines (the side effects were posted to the map).
    [Fact]
    public async Task PvpOnSendsTheMapPropertyBeforeTheMessage()
    {
        var user = await f.NewAccountWithCharAsync("prt_fild02", 150, 150, 99);
        var c = new TestClient(f);
        await using var _ = c;
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        try
        {
            await c.SayAsync("@pvpon");
            var ids = (await c.Map.DrainAsync(1)).Select(b => BinaryPrimitives.ReadUInt16LittleEndian(b)).ToList();
            var property = ids.IndexOf(ZcMappropertyR2.PacketId);
            Assert.True(property >= 0, "no ZC_MAPPROPERTY_R2");
            Assert.True(property < ids.IndexOf(ZcNotifyPlayerchat.PacketId), "PvP: On. came before the map property");
        }
        finally
        {
            await c.SayAsync("@pvpoff");
            await c.Map.DrainAsync(0.5);
        }
    }
}
