// Stylist window packets (rathena clif_parse_stylist_buy clif.cpp:22957-23009, clif_parse_stylist_close
// clif.cpp:23011-23015): CZ_REQ_STYLE_CHANGE (0x0a46) and CZ_REQ_STYLE_CHANGE2 (0x0afc) both reach
// clif_parse_stylist_buy at PACKETVER 20260219; decoded here, run on the player's map queue (Items/Stylist.cs).
using RoServer.Bootstrap;
using RoServer.Core;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    static partial void RegisterStylist(MapPacketRouter r, GameWorld world) => r
        .OnMapActor(CzReqStyleChange.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzReqStyleChange.Decode(c.Bytes);
            var req = new StyleRequest(x.HeadPalette, x.HeadStyle, x.BodyPalette, x.TopAccessory, x.MidAccessory, x.BottomAccessory);
            return _ => Stylist.Buy(world, c.Player, req, world.WallClock.UnixSeconds());
        })
        .OnMapActor(CzReqStyleChange2.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzReqStyleChange2.Decode(c.Bytes);
            var req = new StyleRequest(x.HeadPalette, x.HeadStyle, x.BodyPalette, x.TopAccessory, x.MidAccessory, x.BottomAccessory, x.BodyStyle);
            return _ => Stylist.Buy(world, c.Player, req, world.WallClock.UnixSeconds());
        })
        .OnMapActor(CzReqStyleClose.PacketId, JobGuard.OnMap, c => _ => Stylist.Close(c.Player));
}
