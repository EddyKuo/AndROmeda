// A player clicks a unit (CZ_CONTACTNPC).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/clif.cpp:12199-12252 clif_parse_NpcClicked
//  - src/map/npc.cpp:2147-2168 npc_checknear, 2211-2297 npc_click (NPCTYPE_BARTER: Economy/NpcBarter.cs; NPCTYPE_TOMB: Units/MvpTomb.cs)
//  - src/map/pc.hpp:1156-1164 pc_cant_act2: vending, buyingstore, prevend, trading, storage_flag, npc_shopid, the barter
//    windows and the item windows (laphine, roulette, enchantgrade, item_reform, item_enchant_index; live batch 43); opt1 but
//    OPT1_BURNING, refineui_open, stylist_open and inventory_expansion_confirmation (feat46); pc.hpp:1166-1168 pc_cant_act
//
// Left out: progress bars, mail writing, the Renewal "skill timer running" busy check, and item/point shops. MvP tombs: Units/MvpTomb.cs. A dynamic NPC answers its owner
// only and notes the click (npc.cpp:2227-2238).
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Units;

public static class NpcClick
{
    /// <summary>MSI_BUSY for PACKETVER outside 20130807..20130814 (src/map/clif.hpp:622).</summary>
    public const ushort MsiBusy = 1923;

    /// <summary>clif_parse_NpcClicked: npcId is the unit the client clicked.</summary>
    public static void Contact(MapInstance map, Player p, int unitId)
    {
        if (p.IsDead)
        {
            map.SendArea(p.X, p.Y, new ZcNotifyVanish { Gid = (uint)p.Id, Type = (byte)VanishType.Dead }); // clif_clearunit_area(*sd, CLR_DEAD)
            return;
        }
        var scripts = map.World?.NpcScripts;
        // pc_cant_act2(sd) || sd->npc_id || pc_hasprogress(sd, WIP_DISABLE_NPC): a shop window (npc_shopid, cleared by
        // CZ_NPC_TRADE_QUIT, a purchase or leaving the map), a dialog, a progress bar or the Warp Portal list is open
        if (CantAct2(p) || (scripts is not null && scripts.IsBusy(p.CharId)) || ScriptUnits.HasProgress(p))
        {
            p.Send(new ZcMsg { MsgId = MsiBusy }); // RENEWAL: clif_msg(*sd, MSI_BUSY)
            return;
        }
        ScriptUnits.ResetItemUse(p); // run_script: sd->npc_item_flag = st->npc_item_flag (the default)
        if (map.FindNpc(unitId) is { } nd)
        {
            Click(map, p, nd);
            return;
        }
        if (map.Find(unitId) is Mob or Player)
            Battle.Combat.ActionRequest(map, p, 7, unitId); // clif_parse_ActionRequest_sub(DMG_REPEAT)
    }

    /// <summary>OPT1_BURNING (status.hpp e_opt1): the one opt1 pc_cant_act2 lets through.</summary>
    private const int Opt1Burning = 7;

    /// <summary>
    /// pc_cant_act2 (pc.hpp:1156-1164). Live batch 43: a click with the enchant window still open gets MSI_BUSY on rathena.
    /// </summary>
    public static bool CantAct2(Player p)
    {
        var npc = NpcPlayerState.Of(p);
        var ui = Items.ItemUiState.Of(p);
        return Items.Vending.IsBusy(p) || (p.Sc.Opt1 != 0 && p.Sc.Opt1 != Opt1Burning)
            || Items.Trade.IsTrading(p) || Items.StorageState.Of(p).Open
            || Items.RefineState.Of(p).UiOpen || Items.Stylist.IsOpen(p) || Items.InventoryExpansion.Confirmation(p) != 0
            || npc.ShopId != 0 || npc.BarterOpen || npc.BarterExtendedOpen
            || ui.LaphineSynthesis != 0 || ui.LaphineUpgrade != 0 || ui.RouletteOpen || ui.EnchantGradeOpen
            || ui.ItemReform != 0 || ui.ItemEnchantIndex != 0;
    }

    /// <summary>pc_cant_act (pc.hpp:1166-1168): pc_cant_act2, a dialog (npc_id) or a chat room.</summary>
    public static bool CantAct(MapInstance map, Player p) =>
        map.World?.NpcScripts?.IsBusy(p.CharId) == true || Social.SocialState.Of(p).ChatId != 0 || CantAct2(p);

    /// <summary>npc_checknear: within AREA_SIZE + 1 cells on the same map; class-less NPCs from anywhere.</summary>
    public static bool CheckNear(Player p, Npc nd)
    {
        if (nd.Class < 0) return true; // Class-less npc, enable click from anywhere.
        return nd.Map == p.Map && nd.Map is not null
            && nd.X >= p.X - MapInstance.AreaSize - 1 && nd.X <= p.X + MapInstance.AreaSize + 1
            && nd.Y >= p.Y - MapInstance.AreaSize - 1 && nd.Y <= p.Y + MapInstance.AreaSize + 1;
    }

    /// <summary>npc_click: shop window or the NPC's script. False when nothing happened.</summary>
    public static bool Click(MapInstance map, Player p, Npc nd)
    {
        var scripts = map.World?.NpcScripts;
        if (scripts is not null && scripts.IsBusy(p.CharId)) return false; // npc_click: npc_id != 0
        if (!CheckNear(p, nd)) return false;
        if (nd.Class < 0 || (nd.Option & UnitOption.OptionHide) != 0) return false; // Hidden/Disabled npc.
        if (nd.HiddenFor(p)) return false; // npc_is_hidden_dynamicnpc (npc.cpp:2227-2229)
        if ((ScriptUnits.BlockOf(p) & ScriptUnits.PcBlockNpcClick) != 0) // npc.cpp:2231-2234 (live batch 47)
        {
            p.Send(new ZcMsg { MsgId = MsiBusy });
            return false;
        }
        if (nd.OwnerCharId != 0) nd.LastInteraction = map.Now; // npc.cpp:2236-2238
        switch (nd.Subtype)
        {
            case NpcSubtype.Shop when nd.Spawn.ShopType == NpcShopType.MarketShop:
                return Economy.NpcShops.OpenMarket(map, p, nd); // npc.cpp:2249-2267
            case NpcSubtype.Shop when nd.Spawn.ShopType != NpcShopType.Shop:
                Economy.NpcShops.ShowCashShop(map.World, p, nd); // clif_cashshop_show (npc.cpp:2244-2247)
                return true;
            case NpcSubtype.Shop:
                p.Send(new ZcSelectDealtype { NpcId = (uint)nd.Id }); // clif_npcbuysell
                return true;
            case NpcSubtype.Barter:
                if (map.Data is null) return false;
                NpcPlayerState.Of(p).ShopId = nd.Id; // npc.cpp:2275-2282
                Economy.NpcBarter.Open(p, nd, map.Data);
                return true;
            case NpcSubtype.Tomb:
                MvpTomb.Run(map, p, nd); // run_tomb (npc.cpp:2272-2273)
                return true;
            case NpcSubtype.Script:
                if (scripts is null) return false;
                scripts.Click(nd.Id, p.CharId); // run_script(nd->u.scr.script, 0, sd->id, nd->id)
                return true;
            default:
                return false;
        }
    }
}
