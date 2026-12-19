// Packets of the item windows (M5): enchant, enchant grade, reform, Laphine, roulette, stylist, merge, inventory expansion. Each window
// family adds its routes to the map server's router in its own partial file (ItemUiPackets.*.cs) so the families do
// not edit the same list. Routes decode the packet and return the work for the player's map queue (rathena clif_parse_*
// run on the map thread).
using RoServer.Bootstrap;
using RoServer.Core.World;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    /// <summary>Adds the item window routes (MapServer.Routes.cs).</summary>
    public static void Register(MapPacketRouter r, GameWorld world)
    {
        RegisterEnchant(r, world);
        RegisterReform(r, world);
        RegisterLaphine(r, world);
        RegisterRoulette(r, world);
        RegisterStylist(r, world);
        RegisterMerge(r, world);
        RegisterInventoryExpansion(r);
    }

    static partial void RegisterEnchant(MapPacketRouter r, GameWorld world);
    static partial void RegisterReform(MapPacketRouter r, GameWorld world);
    static partial void RegisterLaphine(MapPacketRouter r, GameWorld world);
    static partial void RegisterRoulette(MapPacketRouter r, GameWorld world);
    static partial void RegisterStylist(MapPacketRouter r, GameWorld world);
    static partial void RegisterMerge(MapPacketRouter r, GameWorld world);
    static partial void RegisterInventoryExpansion(MapPacketRouter r);
}
