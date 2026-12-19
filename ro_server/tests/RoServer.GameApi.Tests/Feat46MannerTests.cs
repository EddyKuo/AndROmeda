// feat46: MANNER_NOROOM (SC_NOCHAT val1 & 0x10) refuses chat rooms, vending and buying stores without a reply. Expected
// values follow rathena (commit 1c33058), GPL-3.0: clif.cpp:12375-12377 (clif_parse_CreateChatRoom), clif.cpp:14229-14252
// (clif_parse_OpenVending), buyingstore.cpp:76-79 and 143-146; status.hpp:3069-3073 (manner_flags).
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed partial class Feat46Tests
{
    /// <summary>SC_NOCHAT as status_change_start gives it, with val1 set to the given MANNER_* bits (manner_system).</summary>
    private async Task Mute(Player p, int flags)
    {
        await Run(p, map => StatusChange.ScStart1(map, p, p, Sc.NoChat, 100, 0, 0));
        await Run(p, _ => p.Sc.Get(Sc.NoChat)!.Val1 = flags);
    }

    [Fact]
    public async Task MannerNoRoomRefusesAChatRoomWithoutAReply()
    {
        var p = _w.AddPlayer("NoRoomChat46");
        p.Skills[1] = 9; // NV_BASIC
        await Mute(p, Manner.NoChat | Manner.NoRoom);
        ClearSent(p);
        var room = await Run(p, map => ChatRooms.Create(map, p, 20, true, ""u8, "room"u8, _w.World.NewUnitId(), new BattleConfigView(true)));
        Assert.Null(room);
        Assert.Empty(Sent(p).OfType<ZcAckCreateChatroom>());

        // manner_system without MANNER_NOROOM (the default 15): the room opens
        await Run(p, _ => p.Sc.Get(Sc.NoChat)!.Val1 = 15);
        room = await Run(p, map => ChatRooms.Create(map, p, 20, true, ""u8, "room"u8, _w.World.NewUnitId(), new BattleConfigView(true)));
        Assert.NotNull(room);
        Assert.Contains(Sent(p), x => x is ZcAckCreateChatroom { Flag: 0 });
    }

    [Fact]
    public async Task MannerNoRoomRefusesVendingAndBuyingStoresWithoutAReply()
    {
        var p = _w.AddPlayer("NoRoomShop46");
        await Mute(p, Manner.NoRoom);
        VendingState.Of(p).Prevend = 5;
        ClearSent(p);
        var r = await Run(p, _ => Vending.HandleOpen(_w.World, p, "shop"u8.ToArray(), true, [(0, 1, 100)]));
        Assert.Equal(1, r);
        Assert.Empty(Sent(p));
        Assert.Equal(5, VendingState.Of(p).Prevend); // the window stays prepared, as in rathena

        Assert.Equal(2, await Run(p, _ => BuyingStore.Setup(_w.World, p, 5)));
        Assert.Empty(Sent(p).OfType<ZcOpenBuyingStore>());
        BuyingStoreState.Of(p).Slots = 5;
        p.Character.Zeny = 10_000;
        Assert.Equal(2, await Run(p, _ => BuyingStore.Create(_w.World, p, 1000, true, "buy"u8.ToArray(), [(501, 1, 10)])));
        Assert.Empty(Sent(p));
    }
}
