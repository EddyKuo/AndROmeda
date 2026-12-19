// A memorial dungeon over the wire: create, enter (the client loads the source map), the window after the map
// loads, destroy (back to the save point) and the Destroy button (CZ_MEMORIALDUNGEON_COMMAND).
using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class InstanceWireTests(ServerFixture f)
{
    private static string Text(byte[] b) => Encoding.Latin1.GetString(b).TrimEnd('\0');

    [Fact]
    public async Task EnterAndDestroyAMemorialDungeon()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.ExpectAsync(ZcConfigNotify.PacketId);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var api = f.Server.Api.Instance;
        var ctx = new CallContext(Caller.System, charId);

        var created = api.Create(ctx, "Endless Tower", InstanceMode.Char, 0);
        Assert.True(created.Ok, created.Code.ToString());
        var id = created.Value;
        var sub = ZcMemorialdungeonSubscriptionInfo.Decode(await c.Map.ExpectAsync(ZcMemorialdungeonSubscriptionInfo.PacketId));
        Assert.Equal("Endless Tower", Text(sub.MemorialDungeonName));
        var info = ZcMemorialdungeonInfo.Decode(await c.Map.ExpectAsync(ZcMemorialdungeonInfo.PacketId));
        Assert.Equal("Endless Tower", Text(info.MemorialDungeonName));
        // rathena instance_create: instance_addmap sends the status before the keep timer runs (instance.cpp:774,
        // keep_limit still 0, idle limit set), then instance_startkeeptimer sends it again with the keep limit (:426).
        Assert.Equal(0u, info.DestroyDate);
        Assert.True(info.EnterLimitDate > 0);
        var kept = ZcMemorialdungeonInfo.Decode(await c.Map.ExpectAsync(ZcMemorialdungeonInfo.PacketId));
        Assert.True(kept.DestroyDate > 0);

        Assert.Equal(InstanceEnterResult.Ok, api.Enter(ctx, "Endless Tower", -1, -1, id).Value);
        var move = ZcNpcackMapmove.Decode(await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId));
        Assert.Equal("1@tower.gat", Text(move.MapName)); // the client loads the source map
        Assert.Equal((50, 355), (move.X, move.Y));
        await c.Map.SendAsync(new CzNotifyActorinit());
        // clif_instance_info comes with clif_loadConfirm on CZ_BLOCKING_PLAY_CANCEL, not on LoadEnd (clif.cpp:19999-20016,
        // live batch 42)
        var loaded = await c.Map.DrainAsync(0.3);
        Assert.DoesNotContain(loaded, x => BitConverter.ToUInt16(x, 0) == ZcMemorialdungeonInfo.PacketId);
        await c.Map.SendAsync(new CzBlockingPlayCancel());
        await c.Map.ExpectAsync(ZcNotifyActorinit.PacketId);
        await c.Map.ExpectAsync(ZcMemorialdungeonInfo.PacketId);
        Assert.Equal(1, api.LiveInfo(ctx, id).Value!.Players);

        Assert.True(api.Destroy(ctx, id).Ok);
        // map_delinstancemap sends the player away before clif_instance_changestatus (instance.cpp:993-1024, live batch 38)
        var back = ZcNpcackMapmove.Decode(await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId));
        Assert.Equal(("prontera.gat", 156, 191), (Text(back.MapName), (int)back.X, (int)back.Y)); // the save point
        var notify = ZcMemorialdungeonNotify.Decode(await c.Map.ExpectAsync(ZcMemorialdungeonNotify.PacketId));
        Assert.Equal(3u, notify.Type); // INSTANCE_DESTROY_USER_REQUEST
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.DrainAsync(0.3);
        Assert.Equal(ResultCode.NotFound, api.LiveInfo(ctx, id).Code);

        // The Destroy button of the memorial dungeon window, outside the instance.
        var again = api.Create(ctx, "Endless Tower", InstanceMode.Char, 0);
        Assert.True(again.Ok, again.Code.ToString());
        await c.Map.ExpectAsync(ZcMemorialdungeonInfo.PacketId);
        await c.Map.SendAsync(new CzMemorialdungeonCommand { Command = 3 }); // COMMAND_MEMORIALDUNGEON_DESTROY_FORCE
        notify = ZcMemorialdungeonNotify.Decode(await c.Map.ExpectAsync(ZcMemorialdungeonNotify.PacketId));
        Assert.Equal(3u, notify.Type);
        Assert.Equal(ResultCode.NotFound, api.LiveInfo(ctx, again.Value).Code);
    }
}
