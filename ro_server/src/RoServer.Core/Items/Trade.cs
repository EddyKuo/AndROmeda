// Player to player trading.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/trade.cpp (whole file): trade_traderequest, trade_tradeack, impossible_trade_check,
//    trade_check, trade_tradeadditem, trade_tradeaddzeny, trade_tradeok, trade_tradecancel, trade_tradecommit
//  - src/map/clif.cpp:4713-4867 clif_traderequest, clif_traderesponse, clif_tradeadditem,
//    clif_tradeitemok, clif_tradedeal_lock, clif_tradecancelled, clif_tradecompleted;
//    12492-12575 clif_parse_TradeRequest/TradeAck/TradeAddItem/TradeOk/TradeCancel/TradeCommit
//  - src/map/unit.cpp:3640-3641 (leaving the map cancels the trade)
//
// Both players on the same map (a trade only starts within TRADE_DISTANCE and leaving the map
// cancels it): the map actor owns the whole trade. The commit changes both players and writes
// both in one database transaction (Items/EconomyCommit.cs); if the write fails, nothing changed and
// both players get ZC_CANCEL_EXCHANGE_ITEM. rathena saves each side afterwards (CHARSAVE_TRADE).
// Players on two maps (a group with @trade, trade.cpp:79-84, 142-149): Items/Trade.Remote.cs, one TradeLink
// shared by both TradeStates; a same-map trade never has one, so this file's code runs as before.
//
// item_db Trade restrictions (NoTrade, TradePartner for a married partner) use the groups.yml level of both
// players, and pc_can_give_items / pc_can_give_bounded_items their permissions (Data/PlayerGroupDb.cs).
// @noask (clif_parse_TradeRequest, clif.cpp:12502-12506) and sd->state.isBoundTrading (trade.cpp:410-411, 528, 671,
// 676: TradeState.BoundTrading, read by guild_trade_bound_cancel in Social/GuildService.Members.cs) since local batch 30.
// The target's mail_writing busy reply (clif.cpp:12508-12513) since local batch 31; party_trade_bound_cancel reads
// BoundTrading in Social/PartyService.cs since the same batch. The party/guild/adoption invite check with
// invite_request_check off (trade.cpp:50-55) and basic_skill_check (clif.cpp:12516-12519) since live batch 38.
// The "trade" command lifts the distance and the same-map checks (MayTradeFromAfar, Trade.Remote.cs).
// Left out: MF_NOTRADE map flag, vending/buying store states,
// hack reports and bans of impossible_trade_check (the trade is cancelled), logging.
using System.Runtime.CompilerServices;
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Items;

/// <summary>e_ack_trade_response (clif.hpp).</summary>
public enum TradeAck : byte { TooFar = 0, CharNotExist = 1, Failed = 2, Accept = 3, Cancel = 4, Busy = 5 }

/// <summary>e_exitem_add_result (clif.hpp:732).</summary>
public enum ExItemAdd : byte { Succeed = 0, FailedOverweight = 1, FailedClosed = 2, FailedOvercount = 3, FailedEachItemOvercount = 4 }

/// <summary>sd->trade_partner, sd->deal, sd->state.trading / deal_locked.</summary>
public sealed class TradeState
{
    private static readonly ConditionalWeakTable<Player, TradeState> States = new();

    public static TradeState Of(Player p) => States.GetValue(p, _ => new TradeState());

    /// <summary>trade_partner.id: the partner's account id (0 none).</summary>
    public int PartnerId { get; set; }
    public int PartnerLv { get; set; }
    public bool Trading { get; set; }
    /// <summary>0 open, 1 OK pressed, 2 trade pressed.</summary>
    public int DealLocked { get; set; }
    /// <summary>deal.item[10]: server inventory index and amount.</summary>
    public (int Index, int Amount)[] Items { get; } = new (int, int)[10];
    public int Zeny { get; set; }
    public int Weight { get; set; }
    public int InventorySpace { get; set; }
    /// <summary>
    /// state.isBoundTrading: bit 1 &lt;&lt; e_bound_type for each bound item put in the trade (trade.cpp:410-411). Cleared
    /// by trade_tradecancel for the player who cancels only (trade.cpp:528) and for both by trade_tradecommit (671, 676).
    /// </summary>
    public int BoundTrading { get; set; }

    /// <summary>The cross-map trade both players share (Trade.Remote.cs); null on one map.</summary>
    internal TradeLink? Link { get; set; }
    /// <summary>The cross-map step this player waits an answer for (Trade.Remote.cs); its next trade packets wait in Waiting.</summary>
    internal object? InFlight { get; set; }
    internal Queue<Action<MapInstance>> Waiting { get; } = new();

    internal void ClearPartner() { PartnerId = 0; PartnerLv = 0; Link = null; }

    internal void ClearDeal()
    {
        Array.Clear(Items);
        Zeny = 0;
        Weight = 0;
        InventorySpace = 0;
    }
}

public static partial class Trade
{
    public const int TradeDistance = 2; // trade.cpp TRADE_DISTANCE

    /// <summary>pc_istrading without npc_id/vending/buyingstore (callers check those).</summary>
    public static bool IsTrading(Player p) => TradeState.Of(p).Trading;

    private static Player? Partner(MapInstance map, Player p) =>
        TradeState.Of(p).PartnerId is var id and not 0 ? map.Find(id) as Player : null;

    private static bool NpcBusy(MapInstance map, Player p) => map.World?.NpcScripts?.IsBusy(p.CharId) == true;

    /// <summary>
    /// "Check if you can start trade" (trade.cpp:152-154): npc_id, vending, buyingstore or storage_flag, which is also set
    /// (2) while the guild storage is open (storage.cpp:607). Code review R8-3: only the account storage was looked at.
    /// </summary>
    private static bool CannotStart(MapInstance map, Player p) =>
        NpcBusy(map, p) || Vending.IsOpen(p) || BuyingStoreState.Of(p).Open || StorageState.Of(p).Open || GuildStorage.IsOpen(p);

    /// <summary>clif_traderesponse.</summary>
    private static void Response(Player p, TradeAck result)
    {
        var t = TradeState.Of(p);
        p.Send(new ZcAckExchangeItem2 { Result = (byte)result, TargetId = (uint)t.PartnerId, TargetLv = (ushort)t.PartnerLv });
    }

    private static void Cancelled(Player p) => p.Send(new ZcCancelExchangeItem());

    /// <summary>clif_tradeitemok: index is the server index (-2 sends 0).</summary>
    private static void ItemOk(Player p, int index, ExItemAdd result) =>
        p.Send(new ZcAckAddExchangeItem { Index = (ushort)(index + 2), Result = (byte)result });

    /// <summary>clif_parse_TradeRequest + trade_traderequest. aid is the account id the client sent.</summary>
    public static void Request(MapInstance map, Player sd, int aid)
    {
        if (Defer(sd, m => Request(m, sd, aid))) return; // a cross-map step of this player is still out (Trade.Remote.cs)
        // clif_parse_TradeRequest (clif.cpp:12498-12499): pc_cant_act drops the request, but a chat room does not
        // ("You can trade while in a chatroom.")
        if (Social.SocialState.Of(sd).ChatId == 0 && Units.NpcClick.CantAct(map, sd)) return;
        // clif_parse_TradeRequest: map_id2sd finds the target on any map; @noask [LuzZza]
        if (map.World is { } w && w.OnlineByAccount(aid) is { } asked)
        {
            if (asked.NoAsk)
            {
                Social.NoAsk.Sub(w.Data.Messages, sd, asked, Social.NoAsk.Trade); // Autorejected trade request from %s.
                return;
            }
            if (MailState.Of(asked).Writing) // clif.cpp:12508-12513 (local batch 31)
            {
                Response(sd, TradeAck.Busy); // Fake trading
                return;
            }
        }
        // clif.cpp:12516-12519 (live batch 38): basic_skill_check needs NV_BASIC 1 or SU_BASIC_SKILL;
        // clif_skill_fail(sd, 1) is USESKILL_FAIL_LEVEL, btype 0
        if (map.World?.Data.Battle.Get("basic_skill_check", 1) != 0
            && sd.Skills.GetValueOrDefault(NvBasic) < 1 && sd.Skills.GetValueOrDefault(SuBasicSkill) < 1)
        {
            sd.Send(new ZcAckTouseskill { SkillId = NvBasic, Btype = 0, ItemId = 0, Flag = 0, Cause = 0 });
            return;
        }
        var target = map.Find(aid) as Player; // map_id2sd: on this map, or below on another one
        if (target is null && Elsewhere(map, aid) is { } far && far != sd)
        {
            RequestFar(map, sd, far); // Trade.Remote.cs
            return;
        }
        TradeRequest(map, sd, target);
    }

    /// <summary>trade_traderequest for a target on this map (or none).</summary>
    private static void TradeRequest(MapInstance map, Player sd, Player? target)
    {
        if (target is null || target == sd)
        {
            Response(sd, TradeAck.CharNotExist);
            return;
        }
        if (NpcBusy(map, target)) // Trade fails if you are using an NPC.
        {
            Response(sd, TradeAck.Failed);
            return;
        }
        // trade.cpp:50-55 (live batch 38): with invite_request_check off, a pending guild, party or adoption invite of
        // the target fails the request (the guild field is read without the guild lock, as PartyService.Invite does)
        if (map.World?.Data.Battle.Get("invite_request_check", 1) == 0
            && (target.GuildState.InviteGuild > 0 || Social.SocialState.Of(target).PartyInvite > 0 || Social.FamilyState.Of(target).AdoptInvite != 0))
        {
            Response(sd, TradeAck.Failed);
            return;
        }
        var s = TradeState.Of(sd);
        CancelPrevious(map, sd);
        var ts = TradeState.Of(target);
        if (ts.PartnerId != 0) // person is in another trade
        {
            Response(sd, TradeAck.Failed);
            return;
        }
        if (map.Data is { } gd && (!sd.CanGiveItems(gd.Groups) || !target.CanGiveItems(gd.Groups))) // check if both GMs are allowed to trade
        {
            Cart.Display(sd, "Your GM level doesn't authorize you to perform this action."); // msg_txt 246
            Response(sd, TradeAck.Failed); // GM is not allowed to trade
            return;
        }
        // Players can not request trade from far away, unless they are allowed to use @trade (trade.cpp:79-84)
        if (!MayTradeFromAfar(map, sd) && !Battle.Combat.CheckDistance(sd, target, TradeDistance))
        {
            Response(sd, TradeAck.TooFar);
            return;
        }
        ts.PartnerId = sd.AccountId;
        ts.PartnerLv = sd.Character.BaseLevel;
        s.PartnerId = target.AccountId;
        s.PartnerLv = target.Character.BaseLevel;
        // clif_traderequest
        var name = Encoding.Latin1.GetBytes(sd.Character.Name);
        if (name.Length > 23) name = name[..23]; // safestrncpy(name, NAME_LENGTH)
        target.Send(new ZcReqExchangeItem2 { RequesterName = name, TargetId = (uint)ts.PartnerId, TargetLv = (ushort)ts.PartnerLv });
    }

    /// <summary>
    /// trade.cpp:57-65: if a character tries to trade to another one then cancel the previous one. map_id2sd finds the
    /// previous partner on any map (Trade.Remote.cs posts it there).
    /// </summary>
    private static void CancelPrevious(MapInstance map, Player sd)
    {
        var s = TradeState.Of(sd);
        if (s.PartnerId == 0) return;
        if (s.Link is { } old) ClearFarPartner(map, s.PartnerId, old);
        else if (Partner(map, sd) is { } previous)
        {
            TradeState.Of(previous).ClearPartner();
            Cancelled(previous);
        }
        s.ClearPartner();
        Cancelled(sd);
    }

    /// <summary>
    /// pc_can_use_command(sd, "trade", COMMAND_ATCOMMAND) (trade.cpp:80, 144): a group with @trade (groups.yml: Admin's
    /// all_commands) may trade at any distance and with a player on another map (Trade.Remote.cs).
    /// </summary>
    // Ported from rathena src/map/trade.cpp:79-84, 142-149 (commit 1c33058), GPL-3.0
    private static bool MayTradeFromAfar(MapInstance map, Player sd) =>
        map.Data is { Groups.Loaded: true } d && d.Groups.CanUseCommand(sd.GroupId, "trade", charCommand: false);

    /// <summary>trade_tradeack: 3 accept, 4 cancel.</summary>
    public static void Ack(MapInstance map, Player sd, int type)
    {
        if (Defer(sd, m => Ack(m, sd, type))) return;
        var s = TradeState.Of(sd);
        if (s.Trading || s.PartnerId == 0) return; // Already trading or no partner set.
        if (s.Link is { } link)
        {
            AckFar(map, sd, type, link); // Trade.Remote.cs
            return;
        }
        if (Partner(map, sd) is not { } tsd)
        {
            Response(sd, TradeAck.CharNotExist);
            s.ClearPartner();
            return;
        }
        var ts = TradeState.Of(tsd);
        if (ts.Trading || ts.PartnerId != sd.AccountId)
        {
            Response(sd, TradeAck.Failed);
            s.ClearPartner();
            return; // Already trading or wrong partner.
        }
        if (type == 4) // Cancel
        {
            Response(tsd, TradeAck.Cancel);
            Response(sd, TradeAck.Cancel);
            s.DealLocked = 0;
            s.ClearPartner();
            ts.DealLocked = 0;
            ts.ClearPartner();
            return;
        }
        if (type != 3) return; // If client didn't send accept, it's a broken packet?
        if (!MayTradeFromAfar(map, sd) && !Battle.Combat.CheckDistance(sd, tsd, TradeDistance)) // trade.cpp:142-149
        {
            Response(sd, TradeAck.TooFar);
            s.ClearPartner();
            ts.ClearPartner();
            return;
        }
        if (CannotStart(map, sd) || CannotStart(map, tsd))
        {
            Response(sd, TradeAck.Failed);
            Response(tsd, TradeAck.Failed);
            s.DealLocked = 0;
            s.ClearPartner();
            ts.DealLocked = 0;
            ts.ClearPartner();
            return;
        }
        s.Trading = true;
        ts.Trading = true;
        s.ClearDeal();
        ts.ClearDeal();
        Response(tsd, (TradeAck)type);
        Response(sd, (TradeAck)type);
    }

    /// <summary>clif_parse_TradeAddItem: client index 0 is zeny, otherwise an inventory item.</summary>
    public static void AddItemPacket(MapInstance map, Player sd, int clientIndex, int amount)
    {
        if (clientIndex == 0) AddZeny(map, sd, amount);
        else AddItem(map, sd, clientIndex - 2, (short)amount);
    }

    /// <summary>itemdb_canpartnertrade: itemdb_isrestricted with itemdb_canpartnertrade_sub (itemdb.cpp:3287-3289, 3315-3333).</summary>
    private static bool PartnerAllowed(InventoryItem it, ItemDb db, int groupLevel)
    {
        bool Ok(ItemData? d) => d is not null && ((d.Trade & ItemTrade.TradePartner) != 0 || groupLevel >= d.TradeOverride);
        var data = db.Get(it.NameId);
        if (!Ok(data)) return false;
        if (data!.Slots == 0 || it.Cards[0] is 0x00FF or 0x00FE or 0x0100) return true; // itemdb_isspecial
        for (var i = 0; i < data.Slots && i < it.Cards.Length; i++)
            if (it.Cards[i] != 0 && !Ok(db.Get(it.Cards[i]))) return false;
        return true;
    }

    /// <summary>trade_tradeadditem.</summary>
    public static void AddItem(MapInstance map, Player sd, int index, short amount)
    {
        if (Defer(sd, m => AddItem(m, sd, index, amount))) return;
        if (map.Data is not { } data) return;
        var s = TradeState.Of(sd);
        if (!s.Trading || s.DealLocked > 0) return; // Can't add stuff.
        if (s.Link is { } link)
        {
            AddItemFar(map, data, sd, index, amount, link); // Trade.Remote.cs
            return;
        }
        if (Partner(map, sd) is not { } target)
        {
            Cancel(map, sd);
            return;
        }
        if (amount == 0) // just send an ack, the item won't display on the trade window.
        {
            ItemOk(sd, -2, ExItemAdd.Succeed);
            return;
        }
        if (index < 0 || index >= InventoryOps.MaxInventory) return;
        var item = sd.Inventory.FirstOrDefault(i => i.Index == index);
        if (item is null || amount < 0 || amount > item.Amount) return;
        if (data.Items.Get(item.NameId) is not { } id) return;
        int srcLv = data.Groups.Level(sd.GroupId), dstLv = data.Groups.Level(target.GroupId);
        if (!ItemViews.Allowed(item, data.Items, ItemTrade.NoTrade, Math.Max(srcLv, dstLv)) // Can't trade
            && (sd.Character.PartnerId != target.CharId || sd.Character.PartnerId is null or 0
                || !PartnerAllowed(item, data.Items, Math.Max(srcLv, dstLv)))) // Can't partner-trade
        {
            Cart.Display(sd, "This item cannot be traded."); // msg_txt 260
            ItemOk(sd, index, ExItemAdd.FailedClosed);
            return;
        }
        if (item.Cards[0] == 0x0100 && item.Attribute == 1) return; // itemdb_ishatched_egg (CARD0_PET)
        if (item.ExpireTime is not null) // Rental System
        {
            Cart.Display(sd, "This item cannot be traded."); // msg_txt 260
            ItemOk(sd, index, ExItemAdd.FailedClosed);
            return;
        }
        // Item Bound: BOUND_ACCOUNT (1), BOUND_GUILD (2) to another guild, BOUND_PARTY (3), BOUND_CHAR (4)
        if ((item.Bound == 1 || item.Bound > 2 || (item.Bound == 2 && sd.Character.GuildId != target.Character.GuildId))
            && !sd.CanGiveBoundedItems(data.Groups))
        {
            Cart.Display(sd, "This bounded item cannot be traded to that character."); // msg_txt 293
            ItemOk(sd, index, ExItemAdd.FailedClosed);
            return;
        }
        if (item.EquipSwitch != 0) return; // MSI_SWAP_EQUIPITEM_UNREGISTER_FIRST
        if (item.Bound != 0) s.BoundTrading |= 1 << item.Bound; // trade.cpp:410-411
        if (item.Equip != 0) return; // the client does not offer worn items

        var tradeI = Array.FindIndex(s.Items, d => d.Index == index && d.Amount > 0 || d.Amount == 0);
        if (tradeI < 0) return; // No space left

        var addItem = CheckAddItem(target, id, amount);
        if (addItem == CheckAdd.OverAmount)
        {
            ItemOk(sd, index, ExItemAdd.FailedEachItemOvercount);
            return;
        }
        const bool countStackable = true; // conf/battle/items.conf trade_count_stackable: yes
        if (countStackable && InventoryBlank(target) < s.InventorySpace + 1)
        {
            ItemOk(sd, index, ExItemAdd.FailedOvercount);
            return;
        }
        var tradeWeight = id.Weight * amount;
        if (target.Status.Weight + s.Weight + tradeWeight > target.Status.MaxWeight) // the player was over weighted.
        {
            ItemOk(sd, index, ExItemAdd.FailedOverweight);
            return;
        }
        if (s.Items[tradeI].Index == index && s.Items[tradeI].Amount > 0) // The same item as before is being readjusted.
        {
            if (s.Items[tradeI].Amount + amount > item.Amount) // packet deal exploit check
            {
                amount = (short)(item.Amount - s.Items[tradeI].Amount);
                tradeWeight = id.Weight * amount;
            }
            s.Items[tradeI].Amount += amount;
        }
        else
            s.Items[tradeI] = (index, amount);
        s.Weight += tradeWeight;
        if (countStackable) s.InventorySpace++;
        ItemOk(sd, index, ExItemAdd.Succeed); // Return the index as it was received
        target.Send(AddedPacket(item, id, amount));
    }

    /// <summary>trade_tradeaddzeny.</summary>
    public static void AddZeny(MapInstance map, Player sd, int amount)
    {
        if (Defer(sd, m => AddZeny(m, sd, amount))) return;
        var s = TradeState.Of(sd);
        if (!s.Trading || s.DealLocked > 0) return; // Can't add stuff.
        if (s.Link is { } link)
        {
            AddZenyFar(map, sd, amount, link); // Trade.Remote.cs
            return;
        }
        if (Partner(map, sd) is not { } target)
        {
            Cancel(map, sd);
            return;
        }
        if (amount < 0 || amount > sd.Character.Zeny || amount > int.MaxValue - target.Character.Zeny)
        {
            Cancel(map, sd); // invalid values, no appropriate packet for it => abort
            return;
        }
        s.Zeny = amount;
        target.Send(new ZcAddExchangeItem3 { Amount = amount }); // clif_tradeadditem(sd, target_sd, 0, amount)
    }

    /// <summary>trade_tradeok: the player pressed OK.</summary>
    public static void Ok(MapInstance map, Player sd)
    {
        if (Defer(sd, m => Ok(m, sd))) return;
        var s = TradeState.Of(sd);
        if (s.DealLocked != 0 || !s.Trading) return;
        if (s.Link is { } link)
        {
            OkFar(map, sd, link); // Trade.Remote.cs
            return;
        }
        if (Partner(map, sd) is not { } target)
        {
            Cancel(map, sd);
            return;
        }
        s.DealLocked = 1;
        ItemOk(sd, -2, ExItemAdd.Succeed);
        sd.Send(new ZcConcludeExchangeItem { Who = 0 });
        target.Send(new ZcConcludeExchangeItem { Who = 1 });
    }

    /// <summary>trade_tradecancel: both players get the trade window closed and their items shown again.</summary>
    public static void Cancel(MapInstance map, Player sd)
    {
        if (Defer(sd, m => Cancel(m, sd))) return;
        var s = TradeState.Of(sd);
        if (s.Link is { } link)
        {
            CancelFar(map, sd, link); // Trade.Remote.cs
            return;
        }
        var target = Partner(map, sd);
        s.BoundTrading = 0; // trade.cpp:528 (only the player who cancels)
        if (!s.Trading) // Not trade accepted
        {
            if (target is not null)
            {
                TradeState.Of(target).ClearPartner();
                Cancelled(target);
            }
            s.ClearPartner();
            Cancelled(sd);
            return;
        }
        GiveBack(map, sd);
        if (target is null) return;
        GiveBack(map, target);
    }

    private static void GiveBack(MapInstance map, Player p)
    {
        var s = TradeState.Of(p);
        for (var i = 0; i < s.Items.Length; i++) // give items back (only virtual)
        {
            if (s.Items[i].Amount == 0) continue;
            var it = p.Inventory.FirstOrDefault(x => x.Index == s.Items[i].Index);
            if (it is not null && map.Data?.Items.Get(it.NameId) is { } d) p.Send(InventoryOps.PickupAck(it, d, s.Items[i].Amount, 0));
            s.Items[i] = (0, 0);
        }
        if (s.Zeny != 0)
        {
            EconomyCommit.ResendZeny(p);
            s.Zeny = 0;
        }
        s.DealLocked = 0;
        s.Trading = false;
        s.ClearPartner();
        s.ClearDeal();
        Cancelled(p);
    }

    /// <summary>trade_tradecommit: the player pressed Trade; the exchange runs when both did.</summary>
    public static void Commit(MapInstance map, Player sd)
    {
        if (Defer(sd, m => Commit(m, sd))) return;
        if (map.Data is not { } data) return;
        var s = TradeState.Of(sd);
        if (!s.Trading || s.DealLocked == 0) return; // Locked should be 1 (pressed ok) before you can press trade.
        if (s.Link is { } link)
        {
            CommitFar(map, data, sd, link); // Trade.Remote.cs
            return;
        }
        if (Partner(map, sd) is not { } tsd)
        {
            Cancel(map, sd);
            return;
        }
        s.DealLocked = 2;
        var ts = TradeState.Of(tsd);
        if (ts.DealLocked < 2) return; // Not yet time for trading.
        if (ImpossibleTradeCheck(sd) != 0)
        {
            Cancel(map, sd);
            return;
        }
        if (ImpossibleTradeCheck(tsd) != 0)
        {
            Cancel(map, tsd);
            return;
        }
        if (!TradeCheck(data, sd, tsd)) // check the both players
        {
            Cancel(map, sd);
            return;
        }

        var deal1 = ((int, int)[])s.Items.Clone();
        var deal2 = ((int, int)[])ts.Items.Clone();
        var zeny1 = s.Zeny;
        var zeny2 = ts.Zeny;
        var ok = EconomyCommit.Run(map.World?.Economy, [sd, tsd], () =>
        {
            for (var i = 0; i < 10; i++)
            {
                Move(data, sd, tsd, s, i);
                Move(data, tsd, sd, ts, i);
            }
            if (s.Zeny != 0)
            {
                Status.Experience.PayZeny(sd, s.Zeny);
                Status.Experience.GetZeny(tsd, s.Zeny);
                s.Zeny = 0;
            }
            if (ts.Zeny != 0)
            {
                Status.Experience.PayZeny(tsd, ts.Zeny);
                Status.Experience.GetZeny(sd, ts.Zeny);
                ts.Zeny = 0;
            }
            foreach (var st in new[] { s, ts })
            {
                st.DealLocked = 0;
                st.ClearPartner();
                st.Trading = false;
                st.BoundTrading = 0; // trade.cpp:671, 676
                st.ClearDeal();
            }
            sd.Send(new ZcExecExchangeItem { Result = 0 });
            tsd.Send(new ZcExecExchangeItem { Result = 0 });
            return true;
        });
        if (ok) return;

        // The database write failed: nothing changed. Put the deal back and cancel it for both players.
        s.Trading = ts.Trading = true;
        s.PartnerId = tsd.AccountId;
        ts.PartnerId = sd.AccountId;
        deal1.CopyTo(s.Items, 0);
        deal2.CopyTo(ts.Items, 0);
        s.Zeny = zeny1;
        ts.Zeny = zeny2;
        Cancel(map, sd);
    }

    private static void Move(GameData data, Player from, Player to, TradeState fs, int i)
    {
        if (fs.Items[i].Amount == 0) return;
        var n = fs.Items[i].Index;
        var amount = fs.Items[i].Amount;
        var it = from.Inventory.FirstOrDefault(x => x.Index == n);
        var flag = it is null ? AddItemResult.Invalid : InventoryOps.Add(to, data, it, amount);
        if (flag == AddItemResult.Success)
            InventoryOps.Delete(from, data, n, amount, reason: 6, notify: false); // pc_delitem(sd, n, amount, 1, 6)
        else if (it is not null && data.Items.Get(it.NameId) is { } d)
            from.Send(InventoryOps.PickupAck(it, d, amount, 0)); // clif_additem(sd, n, amount, 0)
        fs.Items[i] = (0, 0);
    }

    /// <summary>impossible_trade_check: 0 fine, nonzero a hack (more zeny or items than the player has).</summary>
    private static int ImpossibleTradeCheck(Player sd)
    {
        var s = TradeState.Of(sd);
        if (s.Zeny > sd.Character.Zeny) return -1; // ZENY_HACKER
        // worn items are not tradable (ammo is)
        var left = sd.Inventory.Where(i => i.Equip == 0 || (i.Equip & (uint)EquipPos.Ammo) != 0).ToDictionary(i => i.Index, i => i.Amount);
        foreach (var (index, amount) in s.Items)
        {
            if (amount == 0) continue;
            if (left.GetValueOrDefault(index) < amount) return 1; // if more than the player have -> hack
            left[index] -= amount;
        }
        return 0;
    }

    /// <summary>trade_check: both inventories can take what they get (slots, stacks, zeny).</summary>
    private static bool TradeCheck(GameData data, Player sd, Player tsd)
    {
        var s = TradeState.Of(sd);
        var ts = TradeState.Of(tsd);
        return TradeCheck(data, s.Zeny, sd.Character.Zeny, s.Items, sd.Inventory, ts.Zeny, tsd.Character.Zeny, ts.Items, tsd.Inventory);
    }

    /// <summary>trade_check on the deals, zeny and inventories of both sides (a copy of one, Trade.Remote.cs).</summary>
    private static bool TradeCheck(GameData data, int dealZeny1, int zeny1, (int Index, int Amount)[] deal1, IEnumerable<InventoryItem> inventory1,
        int dealZeny2, int zeny2, (int Index, int Amount)[] deal2, IEnumerable<InventoryItem> inventory2)
    {
        if (dealZeny1 > zeny1 || zeny2 > int.MaxValue - dealZeny1) return false;
        if (dealZeny2 > zeny2 || zeny1 > int.MaxValue - dealZeny2) return false;
        var inv1 = Simulate(inventory1);
        var inv2 = Simulate(inventory2);
        for (var i = 0; i < 10; i++)
        {
            if (!SimMove(data, inv1, inv2, deal1[i])) return false;
            if (!SimMove(data, inv2, inv1, deal2[i])) return false;
        }
        return true;
    }

    private sealed class SimItem
    {
        public int NameId;
        public int Amount;
        public int[] Cards = [];
    }

    private static SimItem?[] Simulate(IEnumerable<InventoryItem> inventory)
    {
        var a = new SimItem?[InventoryOps.MaxInventory];
        foreach (var it in inventory)
            if (it.Index >= 0 && it.Index < a.Length) a[it.Index] = new SimItem { NameId = it.NameId, Amount = it.Amount, Cards = it.Cards };
        return a;
    }

    private static bool SimMove(GameData data, SimItem?[] from, SimItem?[] to, (int Index, int Amount) deal)
    {
        var (n, amount) = deal;
        if (amount == 0) return true;
        var src = from[n];
        if (src is null || amount > src.Amount) return false; // Quantity Exploit?
        var i = to.Length;
        if (data.Items.Get(src.NameId) is { } d && InventoryOps.IsStackable(d)) // Stackable item.
        {
            for (i = 0; i < to.Length; i++)
                if (to[i] is { } t && t.NameId == src.NameId && t.Cards.AsSpan().SequenceEqual(src.Cards))
                {
                    if (t.Amount + amount > InventoryOps.MaxAmount) return false;
                    t.Amount += amount;
                    src.Amount -= amount;
                    break;
                }
        }
        if (i == to.Length) // look for an empty slot.
        {
            for (i = 0; i < to.Length && to[i] is { NameId: not 0 }; i++) { }
            if (i == to.Length) return false;
            to[i] = new SimItem { NameId = src.NameId, Amount = amount, Cards = src.Cards };
            src.Amount -= amount;
        }
        return true;
    }

    private enum CheckAdd { Exist, New, OverAmount }

    /// <summary>pc_checkadditem.</summary>
    private static CheckAdd CheckAddItem(Player p, ItemData d, int amount)
    {
        if (amount > InventoryOps.MaxAmount) return CheckAdd.OverAmount;
        if (!InventoryOps.IsStackable(d)) return CheckAdd.New;
        if (InventoryOps.OverStack(d.StackInventory, d, amount)) return CheckAdd.OverAmount; // pc.cpp:5744-5745
        foreach (var it in p.Inventory)
        {
            // FIXME (rathena): This does not consider the checked item's cards
            if (it.NameId != d.Id) continue;
            if (amount > InventoryOps.MaxAmount - it.Amount || InventoryOps.OverStack(d.StackInventory, d, amount, it.Amount)) return CheckAdd.OverAmount; // pc.cpp:5753
            if (it.Index >= p.Character.InventorySlots) return CheckAdd.OverAmount;
            return CheckAdd.Exist;
        }
        return CheckAdd.New;
    }

    /// <summary>pc_inventoryblank: free slots within inventory_slots.</summary>
    private static int InventoryBlank(Player p)
    {
        var used = p.Inventory.Count(i => i.Index < p.Character.InventorySlots);
        return p.Character.InventorySlots - used;
    }

    /// <summary>clif_tradeadditem for an item.</summary>
    private static ZcAddExchangeItem3 AddedPacket(InventoryItem it, ItemData d, int amount) => new()
    {
        ItemId = (uint)it.NameId, ItemType = (byte)d.LoadedType, Amount = amount, // ItemType: inventory_data->type (clif.cpp:4781)
        Identified = (byte)(it.Identify ? 1 : 0), Damaged = (byte)it.Attribute, Refine = it.Refine,
        Slot = Storage.Slot(it), OptionData = Storage.Options(it),
        Location = (uint)d.Locations, Look = (ushort)d.View, Grade = it.EnchantGrade,
    };
}
