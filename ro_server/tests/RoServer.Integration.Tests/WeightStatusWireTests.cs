// Local batch 37 over real sockets: the login of live batch 36's ploff (rathena commit 1c33058). A character logs in
// with two party-bound stacks and no party: intif_parse_StorageReceived deletes them before status_calc_pc
// (src/map/intif.cpp:3489-3496), sd->weight goes below 0 as a uint32 (pc.cpp:6113), the first status_calc_weight starts
// SC_WEIGHT90 when the max weight appears (status.cpp:3693-3697) and the status_calc_weight of intif.cpp:3506 ends it
// before the real weight goes out (clif.cpp:3638-3640). The character and the players around its cell both get
// EFST_WEIGHTOVER90 on and off.
using System.Buffers.Binary;
using RoServer.Core.Items;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class WeightStatusWireTests(ServerFixture f)
{
    private const short EfstWeight90 = 36; // EFST_WEIGHTOVER90
    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    [Fact]
    public async Task PartyBoundItemsDeletedAtLoginSendTheNinetyIconOnThenOff()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 150, 196);
        int cid;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            var live = f.Server.World.OnlineByChar(cid)!;
            await TestWait.Until(() => live.OnMap);
            var map = live.Map!;
            await map.Actor.Ask(() =>
            {
                // BOUND_PARTY stacks (what @itembound 501 2 3 gives inside a party); the character never had a party
                Assert.Equal(AddItemResult.Success, InventoryOps.Add(live, map.Data!, new InventoryItem { NameId = 501, Identify = true, Bound = 3 }, 2));
                Assert.Equal(AddItemResult.Success, InventoryOps.Add(live, map.Data!, new InventoryItem { NameId = 502, Identify = true, Bound = 3 }, 1));
                return 0;
            });
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);
        Assert.Null(f.Server.World.OnlineByChar(cid));

        var watcherUser = await f.NewAccountWithCharAsync("prontera", 151, 196);
        await using var watcher = new TestClient(f);
        await watcher.EnterMapAsync(watcherUser);
        await watcher.Map!.DrainAsync(0.5);

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        var back = f.Server.World.OnlineByChar(cid)!;
        await TestWait.Until(() => back.OnMap);
        await again.Map!.DrainAsync(0.5);

        var got = again.Map.Received;
        int At(Func<byte[], bool> match, int from = 0) => got.FindIndex(from, b => match(b));
        var del1 = At(b => Id(b) == ZcDeleteItemFromBody.PacketId);
        var del2 = At(b => Id(b) == ZcDeleteItemFromBody.PacketId, del1 + 1);
        Assert.True(del1 >= 0 && del2 > del1);
        Assert.All(new[] { del1, del2 }, i => Assert.Equal(1, ZcDeleteItemFromBody.Decode(got[i]).DeleteType));
        var weights = got.Where(b => Id(b) == ZcParChange.PacketId).Select(b => ZcParChange.Decode(b)).Where(p => p.VarId == 24).Select(p => p.Count).ToList();
        Assert.Equal([-140, -240], weights.Take(2)); // the weight still pc_setnewpc's 0, less each stack
        var on = At(b => Id(b) == ZcMsgStateChange3.PacketId && ZcMsgStateChange3.Decode(b).Index == EfstWeight90);
        var off = At(b => Id(b) == ZcMsgStateChange.PacketId && ZcMsgStateChange.Decode(b) is { Index: EfstWeight90, State: 0 });
        var real = At(b => Id(b) == ZcParChange.PacketId && ZcParChange.Decode(b) is { VarId: 24, Count: > 0 });
        Assert.True(del2 < on && on < off && off < real, $"{del2} {on} {off} {real}");
        Assert.Equal(back.Status.Weight, ZcParChange.Decode(got[real]).Count);
        Assert.Equal(0, await back.Map!.Actor.Ask(() => Core.Status.WeightStatus.State(back)));

        // the area around the login cell hears both
        await watcher.Map.DrainAsync(1);
        var seen = watcher.Map.Received;
        var states = seen.Select(b => Id(b) == ZcMsgStateChange3.PacketId && ZcMsgStateChange3.Decode(b) is { Index: EfstWeight90 } s3 && s3.Aid == again.Aid ? 1
            : Id(b) == ZcMsgStateChange.PacketId && ZcMsgStateChange.Decode(b) is { Index: EfstWeight90 } s && s.Aid == again.Aid ? 0 : -1)
            .Where(x => x >= 0).ToList();
        Assert.Equal([1, 0], states);
    }
}
