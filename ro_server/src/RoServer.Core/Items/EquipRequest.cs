// Equip / unequip requests from the client, before pc_equipitem / pc_unequipitem.
// Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_parse_EquipItem 12111-12162, clif_parse_UnequipItem 12167-12193, clif_unequipall_reply / clif_parse_unequipall
// 22807-22843 (rules47a).
// pc_cant_act2 (unless the storage is open or an opt1 status runs) and the IDLE_USEITEM idle time (feat46).
// PCBLOCK_EQUIP is checked by the caller (Bootstrap MapServer.Routes.cs).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class EquipRequest
{
    /// <summary>clif.hpp:546.</summary>
    public const ushort MsiCanNotEquipItem = 372;
    /// <summary>color_table[COLOR_RED]: 0xFF0000 as BGR (clif.cpp:25858-25872).</summary>
    private const uint ColorRed = 0x0000FF;

    private static bool NpcBusy(MapInstance map, Player p) =>
        map.World?.NpcScripts?.IsBusy(p.CharId) == true && !ScriptUnits.ItemUseAllowed(p, map.World.Data); // sd->npc_id && !sd->npc_item_flag

    /// <summary>
    /// clif.cpp:12129-12132, 12176-12179: "You can equip/unequip stuff while storage is open/under status changes", else
    /// pc_cant_act2 drops the request.
    /// </summary>
    private static bool CantAct2(Player p) => !StorageState.Of(p).Open && p.Sc.Opt1 == 0 && NpcClick.CantAct2(p);

    /// <summary>clif_clearunit_area(CLR_DEAD): a dead player asking to (un)equip is shown dead again.</summary>
    private static void ResendDead(MapInstance map, Player p) =>
        map.SendArea(p.X, p.Y, new ZcNotifyVanish { Gid = (uint)p.Id, Type = (byte)VanishType.Dead });

    /// <summary>clif_parse_EquipItem (CZ_REQ_WEAR_EQUIP); <paramref name="index"/> is the server index.</summary>
    public static void Wear(MapInstance map, Player p, GameData data, int index, uint position)
    {
        if (p.IsDead) { ResendDead(map, p); return; }
        if (index < 0 || index >= InventoryOps.MaxInventory) return;
        if (NpcBusy(map, p)) // sd->npc_id && !sd->npc_item_flag (review I4)
        {
            p.Send(new ZcMsgColor { MsgId = MsiCanNotEquipItem, Color = ColorRed });
            return;
        }
        if (CantAct2(p)) return;
        if (p.Inventory.FirstOrDefault(i => i.Index == index) is not { } it) return;
        if (!it.Identify) // review I5
        {
            p.Send(new ZcReqWearEquipAck { Index = (ushort)(index + 2), WearLocation = 0, WItemSpriteNumber = 0, Result = (byte)EquipAck.Fail });
            return;
        }
        if (data.Items.Get(it.NameId) is not { } d) return;
        if (PetPort.TryEquipItem(map, p, index, data)) return; // IT_PETARMOR: pet_equipitem
        PlayerIdle.Touch(p, PlayerIdle.UseItem, data.Battle); // clif.cpp:12147-12148
        // The client does not send the position for ammo (review M5).
        InventoryOps.Equip(p, data, index, d.Type == ItemType.Ammo ? (uint)EquipPos.Ammo : position);
    }

    /// <summary>clif_parse_UnequipItem (CZ_REQ_TAKEOFF_EQUIP); <paramref name="index"/> is the server index.</summary>
    public static void TakeOff(MapInstance map, Player p, GameData data, int index)
    {
        if (p.IsDead) { ResendDead(map, p); return; }
        if (NpcBusy(map, p))
        {
            p.Send(new ZcMsgColor { MsgId = MsiCanNotEquipItem, Color = ColorRed });
            return;
        }
        if (CantAct2(p)) return;
        PlayerIdle.Touch(p, PlayerIdle.UseItem, data.Battle); // clif.cpp:12184-12185
        if (p.Inventory.FirstOrDefault(i => i.Index == index) is { } it) InventoryOps.UnequipRequest(p, data, it);
    }

    /// <summary>
    /// clif_parse_unequipall (CZ_REQ_TAKEOFF_EQUIP_ALL, PACKETVER_MAIN_NUM >= 20230906): pc_cant_act answers
    /// ZC_ACK_TAKEOFF_EQUIP_ALL 1; otherwise every EQI slot in the location mask, in EQI order, is taken off with
    /// pc_unequipitem(flag 1) and the answer is 0. Dead players, the NPC item flag and the idle time are not checked there.
    /// A slot whose item will not come off (sc.cant.unequip) gets its failed ack and the next slot with the same item tries
    /// again, as equip_index keeps it.
    /// </summary>
    // Ported from rathena src/map/clif.cpp:22807-22843 (commit 1c33058), GPL-3.0
    public static void TakeOffAll(MapInstance map, Player p, GameData data, uint location)
    {
        if (NpcClick.CantAct(map, p))
        {
            p.Send(new ZcAckTakeoffEquipAll { Result = 1 });
            return;
        }
        foreach (var slot in InventoryOps.EqiOrder) // for (i = 0; i < EQI_MAX; i++)
        {
            if ((location & (uint)slot) == 0) continue;
            if (p.Inventory.FirstOrDefault(i => (i.Equip & (uint)slot) != 0) is not { } it) continue; // sd->equip_index[i] >= 0
            InventoryOps.UnequipRequest(p, data, it);
        }
        p.Send(new ZcAckTakeoffEquipAll { Result = 0 });
    }
}
