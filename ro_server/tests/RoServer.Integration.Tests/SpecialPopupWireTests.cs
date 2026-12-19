// clif_parse_blocking_playcancel (rathena src/map/clif.cpp:20015-20023, commit 1c33058): after clif_loadConfirm, a map
// with MF_SPECIALPOPUP > 0 sends ZC_SPECIALPOPUP with that number (clif_specialpopup, clif.cpp:25597-25606).
using System.Buffers.Binary;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class SpecialPopupWireTests(ServerFixture f)
{
    private const int MfSpecialPopup = 78; // e_mapflag (map.hpp:695)

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact]
    public void TheMapflagFileKeepsItsNumbers()
    {
        // npc/re/mapflag/specialpopup.txt (scripts_mapflags.conf): "tha_t07<TAB>mapflag<TAB>specialpopup<TAB>4"
        Assert.Equal(4, f.Server.World.MapFlags.Get("tha_t07", MfSpecialPopup));
        Assert.Equal(0, f.Server.World.MapFlags.Get("prontera", MfSpecialPopup));
    }

    [Fact]
    public async Task TheLoadConfirmIsFollowedByThePopupOfTheMap()
    {
        var system = new CallContext(Caller.System);
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.3);

        await c.Map.SendAsync(new CzBlockingPlayCancel()); // no flag: only the load confirm
        await c.Map.ExpectAsync(ZcNotifyActorinit.PacketId);
        await c.Map.DrainAsync(0.3);
        Assert.DoesNotContain(c.Map.Received, p => Id(p) == ZcSpecialpopup.PacketId);

        Assert.True(f.Server.Api.World.SetMapFlag(system, "prontera", MfSpecialPopup, 7).Ok);
        try
        {
            c.Map.Received.Clear();
            await c.Map.SendAsync(new CzBlockingPlayCancel());
            var popup = ZcSpecialpopup.Decode(await c.Map.ExpectAsync(ZcSpecialpopup.PacketId));
            Assert.Equal(7, popup.PpId);
            var ids = c.Map.Received.Select(Id).ToList();
            Assert.InRange(ids.IndexOf(ZcNotifyActorinit.PacketId), 0, ids.IndexOf(ZcSpecialpopup.PacketId) - 1);
        }
        finally { f.Server.Api.World.SetMapFlag(system, "prontera", MfSpecialPopup, 0); }
    }
}
