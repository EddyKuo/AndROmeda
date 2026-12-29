// The storage and a warp, as rathena has it (src/map/unit.cpp:3646-3655, commit 1c33058): unit_remove_map sets storage_flag
// to 0 without a packet, and clif_parse_MoveToKafra / MoveFromKafra / CloseKafra (clif.cpp:13638, 13661, 13728) drop what
// comes afterwards. A client that keeps its window open over the warp gets no answer at all; that was the "deaf session"
// of 2026-12-29 (a hero who opened the storage while it still walked, and walked on into the warp). The client has to
// close the window itself; the test holds the server to rathena's side of it.
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class StorageWarpTests
{
    [Fact]
    public void AWarpClosesTheStorageWithoutAPacketAndLaterRequestsAreDropped()
    {
        const int jellopy = 909;
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out var client);
        var item = env.Give(p, jellopy, 5);
        Assert.Equal(0, env.Run(() => Storage.Open(p, env.Data)));
        env.Run(() => Storage.Add(env.Map, p, item.Index + 2, 2));
        Assert.Equal(2, StorageState.Of(p).Items.Single().Amount);

        client.Clear();
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Run(() => env.Map.Add(p));
        Assert.False(StorageState.Of(p).Open);
        Assert.Empty(client.Of<ZcCloseStore>());

        client.Clear();
        env.Run(() => Storage.Add(env.Map, p, item.Index + 2, 1));
        env.Run(() => Storage.Get(env.Map, p, 1, 1));
        env.Run(() => Storage.Close(p));
        Assert.Empty(client.Sent);
        Assert.Equal((3, 2), (p.Inventory.Single(i => i.NameId == jellopy).Amount, StorageState.Of(p).Items.Single().Amount));

        Assert.Equal(0, env.Run(() => Storage.Open(p, env.Data))); // the way out: talk to the Kafra again
        env.Run(() => Storage.Add(env.Map, p, item.Index + 2, 1));
        Assert.Equal(3, StorageState.Of(p).Items.Single().Amount);
    }
}
