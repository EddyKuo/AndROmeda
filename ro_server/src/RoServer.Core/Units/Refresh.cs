// @refresh / @refreshall: the client's screen built again, "getting rid of any effects". Ported from rathena (commit
// 1c33058), GPL-3.0: src/map/clif.cpp:9839-9918 clif_refresh, 9810-9837 clif_refresh_storagewindow; src/map/atcommand.cpp
// 7951-7969 ACMD_FUNC(refresh) / ACMD_FUNC(refreshall).
// The steps reuse the map-load pieces (World/EnterSequence.cs, UnitMapLifecycle.ShowAreaTo), in clif_refresh's order.
// Not sent, as with a map load here: the equip switch list stays empty (equip switch is not ported) and no premium
// storage (storage_flag 3) exists. clif_refresh_clothcolor sends nothing for PACKETVER 20260219 (only before 20091103).
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class Refresh
{
    /// <summary>clif_refresh(sd). Call on the player's map queue with the player on the map.</summary>
    public static void Run(MapInstance map, Player sd)
    {
        if (map.Data is not { } data || sd.Map != map || !sd.OnMap) return;
        var world = map.World;
        sd.Send(new ZcNpcackMapmove { MapName = System.Text.Encoding.ASCII.GetBytes(map.ClientName + ".gat"), X = (ushort)sd.X, Y = (ushort)sd.Y }); // clif_changemap
        EnterSequence.SendInventory(sd, data.Items); // clif_inventorylist
        sd.Send(new ZcSendSwapEquipitemInfo()); // clif_equipswitch_list
        if (CartState.Of(sd).On) // pc_iscarton
        {
            Cart.SendList(sd, data);
            sd.Send(Cart.CountInfo(sd, data)); // clif_updatestatus(SP_CARTINFO)
        }
        WeightStatus.Par(sd, data); // SP_WEIGHT
        EnterSequence.Par(sd, Sp.MaxWeight, sd.Status.MaxWeight);
        EnterSequence.SendCoupleStats(sd, sd.Status); // SP_STR..SP_LUK
        EnterSequence.SendTraitStats(sd); // RENEWAL: SP_POW..SP_CRT
        Skills.SpiritCounters.Self(sd); // spirit spheres, Millennium Shield, charms, soul / servant / abyss balls (SELF)
        if (sd.Homun is { IsActive: true } hd) HomunculusPort.SendData(hd, HomunculusPort.StateAck); // clif_send_homdata(SP_ACK)
        if (sd.Merc is { } md)
        {
            MercenaryPort.SendInfo(sd, md, map.Now, map.Random); // clif_mercenary_info
            sd.Send(Skills.MercenarySkills.SkillBlock(md, data)); // clif_mercenary_skillblock
        }
        if (sd.Elem is { } ed) ElementalPort.SendInfo(sd, ed); // clif_elemental_info
        UnitMapLifecycle.ShowAreaTo(map, sd, map.Now, spiritBalls: true); // map_foreachinallrange(clif_getareachar, ...)
        Weather.Check(map, sd); // clif_weather_check
        if (Social.SocialState.Of(sd).ChatId != 0) Social.ChatRooms.Leave(sd); // chat_leavechat(sd, 0)
        if (Vending.IsOpen(sd)) sd.Send(Vending.MyItemList(sd, data)); // clif_openvending
        if (Sitting.IsSitting(sd)) Sitting.NotifySit(map, sd); // clif_sitting; "FIXME: just send to self, not area"
        if (sd.IsDead) sd.Send(new ZcNotifyVanish { Gid = (uint)sd.Id, Type = (byte)VanishType.Dead }); // clif_clearunit_single(CLR_DEAD)
        else
        {
            sd.Send(new ZcChangeDirection { SrcId = (uint)sd.Id, HeadDir = (ushort)sd.HeadDir, Dir = (byte)sd.Dir }); // clif_changed_dir(SELF)
            if (sd.Disguise != 0) sd.Send(new ZcChangeDirection { SrcId = Disguise.SelfId(sd), HeadDir = 0, Dir = (byte)sd.Dir });
        }
        ScDisplay.Seen(map, sd, sd); // clif_efst_status_change_sub(sd, sd, SELF)
        if (Trade.IsTrading(sd)) Trade.Cancel(map, sd); // Issue #2143: Cancel Trading State
        if (BuyingStoreState.Of(sd).Open) BuyingStore.Close(sd); // Cancel Buying/Selling State
        Mail.Clear(sd);
        sd.Send(new ZcNotifyActorinit()); // clif_loadConfirm (PACKETVER_MAIN_NUM >= 20190403)
        world?.Instances.LoadEnd(sd); // clif_instance_info
        if (sd.Disguise != 0) // refresh-da
        {
            var disguise = sd.Disguise;
            Disguise.Set(map, sd, 0, data);
            Disguise.Set(map, sd, disguise, data);
        }
        // clif_refresh_storagewindow
        Storage.Refresh(sd, data);
        if (world is not null) GuildStorage.Refresh(sd, world);
    }
}
