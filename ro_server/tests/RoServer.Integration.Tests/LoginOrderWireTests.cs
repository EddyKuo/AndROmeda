// The order of clif_parse_LoadEndAck at login (upstream/rathena/src/map/clif.cpp:10747-11182, commit 1c33058):
// clif_getareachar (10847), then the connect_new part with npc_script_event(NPCE_LOGIN) (10974-10976), then the changemap
// part from clif_partyinvitationstate (11014-11019). Live batches 27, 31, 32 and 44 found ro_server sent ZC_PARTY_CONFIG
// and ZC_CONFIG_NOTIFY before the units around, and the login event's ZC_CLOSE_DIALOG after ZC_REPUTE_INFO (order46).
// Live batch 46 (item 208): map_addblock .. clif_getareachar (10807-10847) come before the connect_new part (the skill
// list, 10965) and, on a warp, before the stats the client "loses" (10990-11003); ro_server sent both ahead of the units.
using System.Buffers.Binary;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class LoginOrderWireTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact]
    public async Task PartyConfigFollowsTheUnitsAroundAndTheLoginEvent()
    {
        // prontera 156,191: NPCs in sight, so clif_getareachar sends ZC_NOTIFY_STANDENTRY
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var seen = c.Map!.Received.Concat(await c.Map.DrainAsync(1.0)).Select(Id).ToList();
        var party = seen.IndexOf(ZcPartyConfig.PacketId);
        Assert.True(party >= 0);
        Assert.Equal(ZcConfigNotify.PacketId, seen[party + 1]);
        Assert.True(seen.IndexOf(ZcNotifyStandentry.PacketId) is >= 0 and var entry && entry < party, "units around before ZC_PARTY_CONFIG");
        // the login event (an OnPCLoginEvent that ends after a dialog sends clif_scriptclose) closes before the changemap part
        var close = seen.IndexOf(ZcCloseDialog.PacketId);
        Assert.True(close >= 0 && close < party, "ZC_CLOSE_DIALOG of the login event before ZC_PARTY_CONFIG");
        Assert.True(party < seen.IndexOf(ZcReputeInfo.PacketId));
    }

    [Fact]
    public async Task TheUnitsAroundComeBeforeTheSkillListAtLoginAndBeforeTheStatsOnAWarp()
    {
        var user = await f.NewAccountWithCharAsync(group: 99);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var seen = c.Map!.Received.Concat(await c.Map.DrainAsync(1.0)).Select(Id).ToList();
        var entry = seen.IndexOf(ZcNotifyStandentry.PacketId);
        Assert.True(entry >= 0);
        Assert.True(entry < seen.IndexOf(ZcSkillinfoList.PacketId), "units around before ZC_SKILLINFO_LIST at login");
        Assert.True(entry > seen.IndexOf(ZcMappropertyR2.PacketId), "after the map property");
        // a warp onto the same map: clif_getareachar, then clif_updatestatus(SP_STR..SP_LUK) (ZC_COUPLESTATUS)
        await c.SayAsync("@warp prontera 156 191");
        await c.Map.DrainAsync(0.5);
        await c.Map.SendAsync(new CzNotifyActorinit());
        var warp = (await c.Map.DrainAsync(1.0)).Select(Id).ToList();
        var again = warp.IndexOf(ZcNotifyStandentry.PacketId);
        Assert.True(again >= 0);
        Assert.True(again < warp.IndexOf(ZcCouplestatus.PacketId), "units around before the stats on a warp");
    }
}
