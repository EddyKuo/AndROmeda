// The "special item obtained" announcement of a monster's item (item_db Flags.DropAnnounce) and of an item group's
// Announced entry. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/intif.cpp:3268-3280 intif_broadcast_obtain_special_item (one server here: straight to clif)
//  - src/map/clif.cpp:21340-21346 clif_hide_name, 21365-21386 (ITEMOBTAIN_TYPE_BOXITEM) and 21388-21416
//    (ITEMOBTAIN_TYPE_MONSTER_ITEM) of clif_broadcast_obtain_special_item, both to ALL_CLIENT under 0x07fd with their own
//    layout (protocol/packets.yaml ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN and its layout_of _ITEM)
//  - the callers: src/map/mob.cpp:2602-2606 (autoloot), 3525-3526 (MVP items), src/map/pc.cpp:6260-6264 (picking up a
//    monster's drop); the first and the last skip it for a party with Even Share item distribution (party.item & 2);
//    src/map/itemdb.cpp:3104-3109 (pc_get_itemgroup_sub: an Announced entry that pc_additem took, Items/ItemGroupGiving.cs)
// Not needed: ITEMOBTAIN_TYPE_NPC, which nothing in rathena sends.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class SpecialItemBroadcast
{
    private const byte TypeBoxItem = 0, TypeMonsterItem = 1; // ITEMOBTAIN_TYPE_BOXITEM, _MONSTER_ITEM (clif.hpp:141-145)
    private const int NameLength = 24; // NAME_LENGTH

    /// <summary>
    /// The party check of the autoloot and pick-up callers: the item has DropAnnounce and the player's party (if any) does
    /// not share items evenly.
    /// </summary>
    public static bool Announces(MapInstance map, Player sd, ItemData item) =>
        item.DropAnnounce && (map.Social?.Parties.Of(sd) is not { } party || (party.Item & 2) == 0);

    /// <summary>clif_hide_name: the last min(broadcast_hide_name, length - 1) characters become '*'.</summary>
    public static byte[] HideName(byte[] name, int hide)
    {
        if (hide <= 0) return name;
        var copy = (byte[])name.Clone();
        var n = Math.Min(hide, copy.Length - 1);
        for (var i = copy.Length - n; i < copy.Length; i++) copy[i] = (byte)'*';
        return copy;
    }

    /// <summary>intif_broadcast_obtain_special_item(sd, nameid, mob_id, ITEMOBTAIN_TYPE_MONSTER_ITEM): to every client.</summary>
    public static void MonsterItem(GameWorld? world, GameData data, Player sd, int nameId, int mobId)
    {
        if (world is null) return;
        var name = ShownName(data, sd);
        var mob = System.Text.Encoding.Latin1.GetBytes(data.Mobs.Get(mobId)?.Name ?? "");
        if (mob.Length > NameLength - 1) mob = mob[..(NameLength - 1)];
        var packet = new ZcBroadcastingSpecialItemObtain
        {
            Type = TypeMonsterItem, ItemId = (uint)nameId, NameLen = NameLength, Name = name,
            MonsterNameLen = NameLength, MonsterName = mob,
        };
        ToAll(world, sd, packet);
    }

    /// <summary>
    /// intif_broadcast_obtain_special_item(sd, nameid, sd->itemid, ITEMOBTAIN_TYPE_BOXITEM): to every client, with the
    /// item the player used (<paramref name="boxId"/>) as the source. refineLevel is always 0 ("TODO: implement").
    /// </summary>
    public static void BoxItem(GameWorld? world, GameData data, Player sd, int nameId, int boxId)
    {
        if (world is null) return;
        ToAll(world, sd, new ZcBroadcastingSpecialItemObtainItem
        {
            Type = TypeBoxItem, ItemId = (uint)nameId, NameLen = NameLength, Name = ShownName(data, sd),
            BoxItemIdLen = 4, BoxItemId = (uint)boxId, RefineLevelLen = 4, RefineLevel = 0, // (int8)sizeof(...)
        });
    }

    /// <summary>The player's name after clif_hide_name and safestrncpy(name, ..., NAME_LENGTH).</summary>
    private static byte[] ShownName(GameData data, Player sd)
    {
        var name = HideName(System.Text.Encoding.Latin1.GetBytes(sd.Character.Name), data.Battle.Get("broadcast_hide_name", 2));
        return name.Length > NameLength - 1 ? name[..(NameLength - 1)] : name;
    }

    /// <summary>clif_send ALL_CLIENT: the player here, everyone else on their own map's actor.</summary>
    private static void ToAll(GameWorld world, Player sd, IPacket packet)
    {
        foreach (var o in world.Online)
        {
            if (o == sd) o.Send(packet);
            else o.Map?.Actor.Post(() => o.Send(packet));
        }
    }
}
