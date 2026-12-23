// Trading between players on two maps: a group with @trade (trade.cpp:79-84, 142-149 drop the distance and the
// same-map checks; map_id2sd finds the partner on any map) or the @trade command (atcommand.cpp:7755-7775).
// Ported from rathena (commit 1c33058), GPL-3.0: src/map/trade.cpp (whole file), src/map/clif.cpp:4713-4867, 12492-12575,
// src/map/unit.cpp:3640-3642.
//
// Each map is one actor and no actor waits for another (MapActor.cs, Architecture test CrossActorWaitRules), so the
// trade is split: every step runs on the actor of the player it reads or changes and posts the rest to the partner's
// actor (OnOwner). A TradeLink, shared by both TradeStates, ties the messages to one trade; a message for a link the
// player no longer has is dropped. While a player waits for an answer (TradeState.InFlight) or the commit runs, the
// player's next trade packets wait in TradeState.Waiting and run afterwards in order (Defer, Drain), so each player's
// own steps run one at a time as in rathena. Every packet a client gets is the one rathena sends, in the same order for
// that client; only the order between the two clients can differ, which neither client can see.
//
// Commit (trade_tradecommit, trade.cpp:597-686), I = the player whose press found both pressed (sd), P = the partner (tsd):
//  1. on I's actor: impossible_trade_check(I); I's deal, zeny, inventory, weight and slots are copied (Side) and posted to P.
//  2. on P's actor: impossible_trade_check(P), trade_check on both, then P's side is changed for real with its packets
//     parked (PartnerApply): I's items are added to P, P's items go only where the copy of I's inventory takes them
//     (SimAdd, the pc_additem checks), so a full or overweight receiver keeps the giver's item as in rathena. P's state
//     is captured for the database (IEconomyStore.Capture) and posted back.
//  3. on I's actor: I must be exactly as copied in step 1, else the trade is cancelled for both (only an autoloot or a
//     timer in between can change it). I's side is changed and both players are written in ONE transaction
//     (EconomyCommit.Run with P's snapshot). This job decides: Committed or Aborted.
//  4. on P's actor: the parked packets and ZC_EXEC_EXCHANGE_ITEM go out, or P's change is taken back (Undo) and P gets
//     the cancel packets.
// Leaving the map (warp, logout, disconnect) calls Left. Before step 3 starts it aborts the commit; P's change, if any,
// is taken back on P's actor at once. While step 3 runs (Deciding) P keeps the change and follows the outcome:
// Finish on P's new map, or, after a logout, SettleAway from MapServer.LeaveAsync before the logout save. Until P is
// settled no save of P is taken (Unsettled: autosave skips P, the map change save waits, EconomyCommit refuses), so the
// database never holds P's side without I's.
//
// Different from rathena (05-rathena-diff §7.2): when I's inventory changed between steps 1 and 3 the trade is cancelled
// for both instead of going on; the partner's group level and guild id are read from its object on the other actor.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>One trade between players on two map actors; both TradeStates point at it (Trade.Remote.cs).</summary>
internal sealed class TradeLink(int requester, int target)
{
    internal const int Open = 0, Committing = 1, PartnerApplied = 2, Deciding = 3, Committed = 4, Aborted = 5;

    private int _state, _pressed, _initiator, _partnerDone;

    internal int Requester { get; } = requester;
    internal int Target { get; } = target;
    internal int State => Volatile.Read(ref _state);
    /// <summary>The account id whose trade press started the commit (sd of trade_tradecommit); 0 before.</summary>
    internal int Initiator => Volatile.Read(ref _initiator);
    /// <summary>The partner's side once step 2 changed it; written before State leaves Committing.</summary>
    internal PartnerApply? Applied { get; set; }
    /// <summary>true committed, false aborted; completed after the partner's Finish is posted.</summary>
    internal TaskCompletionSource<bool> Outcome { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal bool Move(int from, int to) => Interlocked.CompareExchange(ref _state, to, from) == from;

    /// <summary>sd->state.deal_locked = 2 and tsd->state.deal_locked &lt; 2 (trade.cpp:612-615): true once, for the second press.</summary>
    internal bool Press(int aid)
    {
        var bit = aid == Requester ? 1 : 2;
        if ((Interlocked.Or(ref _pressed, bit) | bit) != 3) return false;
        if (Interlocked.CompareExchange(ref _initiator, aid, 0) != 0) return false;
        return Move(Open, Committing);
    }

    /// <summary>Ends a commit that did not reach step 3; false when it is deciding or decided.</summary>
    internal bool TryAbort()
    {
        while (true)
        {
            var s = State;
            if (s is not (Committing or PartnerApplied)) return false;
            if (Move(s, Aborted))
            {
                Outcome.TrySetResult(false);
                return true;
            }
        }
    }

    internal bool IsPartner(int aid) => Initiator != 0 && aid != Initiator;

    /// <summary>The partner's side was settled (finished, taken back or cancelled); true for the one caller that did it.</summary>
    internal bool TrySettlePartner() => Interlocked.CompareExchange(ref _partnerDone, 1, 0) == 0;

    internal bool PartnerSettled => Volatile.Read(ref _partnerDone) != 0;

    /// <summary>The player's own trade packets wait: the commit runs, or (the partner) its change is not settled yet.</summary>
    internal bool Blocks(int aid) => State switch
    {
        Committing or PartnerApplied or Deciding => true,
        Committed or Aborted => aid != Initiator && !PartnerSettled,
        _ => false,
    };
}

/// <summary>A player's side as step 1 or 2 copied it: the deal, zeny and what the inventory checks read.</summary>
internal sealed record TradeSide(int AccountId, (int Index, int Amount)[] Deal, int DealZeny, List<InventoryItem> Inventory,
    int Zeny, int Weight, int MaxWeight, int Slots)
{
    internal InventoryItem? At(int index) => Inventory.FirstOrDefault(i => i.Index == index);
}

/// <summary>Step 2's change of the partner: what to send on commit and what Undo takes back.</summary>
internal sealed class PartnerApply
{
    internal List<(InventoryItem Slot, int Amount)> Added { get; } = [];
    internal List<(InventoryItem Before, int Amount)> Removed { get; } = [];
    internal int ZenyGot { get; set; }
    internal int ZenyPaid { get; set; }
    internal List<IPacket> Parked { get; set; } = [];
    internal IEconomySnapshot? Snapshot { get; set; }
    /// <summary>Per deal slot: the partner took the initiator's item / the initiator takes the partner's item.</summary>
    internal bool[] TookFromInitiator { get; } = new bool[10];
    internal bool[] GivesToInitiator { get; } = new bool[10];
    /// <summary>The partner's deal items as they were before step 2 took them.</summary>
    internal InventoryItem?[] PartnerItems { get; } = new InventoryItem?[10];
    internal (int Index, int Amount)[] PartnerDeal { get; set; } = [];
    internal int PartnerDealZeny { get; set; }
}

public static partial class Trade
{
    // ---------------------------------------------------------------- plumbing

    /// <summary>The online player with this account id when it is on (or loading) another map than this one.</summary>
    private static Player? Elsewhere(MapInstance map, int aid) =>
        map.World?.OnlineByAccount(aid) is { } p && (p.Map ?? p.PendingMap) is { } at && at != map ? p : null;

    /// <summary>
    /// Runs job on the actor that owns p (its map, or the map it is loading), following p when it moved before the job
    /// ran. False when p has no map (logged out): nothing was posted. gone runs on the last actor tried when p left
    /// before the job could run.
    /// </summary>
    private static bool OnOwner(Player p, Action<MapInstance> job, Action? gone = null)
    {
        var m = p.Map ?? p.PendingMap;
        if (m is null) return false;
        m.Actor.Post(() =>
        {
            var now = p.Map ?? p.PendingMap;
            if (now == m) job(m);
            else if (now is null || !OnOwner(p, job, gone)) gone?.Invoke();
        });
        return true;
    }

    private static bool Blocked(Player p)
    {
        var s = TradeState.Of(p);
        return s.InFlight is not null || (s.Link is { } l && l.Blocks(p.AccountId));
    }

    /// <summary>The player's trade packet waits behind its cross-map step that is still out (never for a trade on one map).</summary>
    private static bool Defer(Player p, Action<MapInstance> again)
    {
        if (!Blocked(p)) return false;
        TradeState.Of(p).Waiting.Enqueue(again);
        return true;
    }

    /// <summary>Runs the trade packets that waited, in order, until one waits again.</summary>
    private static void Drain(MapInstance map, Player p)
    {
        var s = TradeState.Of(p);
        while (!Blocked(p) && s.Waiting.TryDequeue(out var next)) next(map);
    }

    /// <summary>The answer to InFlight arrived: false when it is stale (the player left or the trade ended meanwhile).</summary>
    private static bool Answered(Player p, object token)
    {
        var s = TradeState.Of(p);
        if (s.InFlight != token) return false;
        s.InFlight = null;
        return true;
    }

    private static Player? Online(MapInstance map, int aid) => aid == 0 ? null : map.World?.OnlineByAccount(aid);

    /// <summary>CancelPrevious for a partner on another map: previous_sd->trade_partner = {0,0}; clif_tradecancelled.</summary>
    private static void ClearFarPartner(MapInstance map, int aid, TradeLink old)
    {
        if (Online(map, aid) is not { } prev) return;
        OnOwner(prev, _ =>
        {
            var ps = TradeState.Of(prev);
            if (ps.Link != old) return;
            ps.ClearPartner();
            Cancelled(prev);
        });
    }

    // ---------------------------------------------------------------- request (trade_traderequest)

    private enum Verdict { Gone, Failed, Busy, GmLevel, TooFar, Ok }

    /// <summary>trade_traderequest (trade.cpp:31-91) for a target on another map: the target's checks run on its actor.</summary>
    private static void RequestFar(MapInstance map, Player sd, Player target)
    {
        var s = TradeState.Of(sd);
        var link = new TradeLink(sd.AccountId, target.AccountId);
        s.InFlight = link;
        var name = Encoding.Latin1.GetBytes(sd.Character.Name);
        if (name.Length > 23) name = name[..23]; // safestrncpy(name, NAME_LENGTH)
        var canGive = map.Data is not { } gd || sd.CanGiveItems(gd.Groups);
        var afar = MayTradeFromAfar(map, sd);
        var (aid, lv) = (sd.AccountId, sd.Character.BaseLevel);

        void Reply(Verdict v, int targetLv)
        {
            void Run(MapInstance ma)
            {
                if (!Answered(sd, link))
                {
                    if (v == Verdict.Ok) UnRequest(target, link); // the requester left meanwhile: its leaving cancels (unit.cpp:3641)
                    return;
                }
                switch (v)
                {
                    case Verdict.Gone:
                        Response(sd, TradeAck.CharNotExist);
                        break;
                    case Verdict.Failed: // Trade fails if you are using an NPC; or a guild, party or adoption invite
                        Response(sd, TradeAck.Failed);
                        break;
                    default:
                        CancelPrevious(ma, sd); // trade.cpp:57-65, before the target's partner check
                        if (v == Verdict.Busy) Response(sd, TradeAck.Failed); // person is in another trade
                        else if (v == Verdict.GmLevel)
                        {
                            Cart.Display(sd, "Your GM level doesn't authorize you to perform this action."); // msg_txt 246
                            Response(sd, TradeAck.Failed);
                        }
                        else if (v == Verdict.TooFar) Response(sd, TradeAck.TooFar);
                        else
                        {
                            s.PartnerId = target.AccountId;
                            s.PartnerLv = targetLv;
                            s.Link = link;
                        }
                        break;
                }
                Drain(ma, sd);
            }
            if (!OnOwner(sd, Run, () => { if (v == Verdict.Ok) UnRequest(target, link); }) && v == Verdict.Ok) UnRequest(target, link);
        }

        var posted = OnOwner(target, mb =>
        {
            var ts = TradeState.Of(target);
            Verdict v;
            if (NpcBusy(mb, target)) v = Verdict.Failed; // trade.cpp:45-48
            else if (mb.World?.Data.Battle.Get("invite_request_check", 1) == 0
                     && (target.GuildState.InviteGuild > 0 || Social.SocialState.Of(target).PartyInvite > 0 || Social.FamilyState.Of(target).AdoptInvite != 0))
                v = Verdict.Failed; // trade.cpp:50-55
            else if (ts.PartnerId != 0) v = Verdict.Busy; // trade.cpp:67-70
            else if (!canGive || (mb.Data is { } d && !target.CanGiveItems(d.Groups))) v = Verdict.GmLevel; // trade.cpp:72-76
            else if (!afar) v = Verdict.TooFar; // sd->m != target_sd->m (trade.cpp:79-84)
            else
            {
                ts.PartnerId = aid;
                ts.PartnerLv = lv;
                ts.Link = link;
                target.Send(new ZcReqExchangeItem2 { RequesterName = name, TargetId = (uint)aid, TargetLv = (ushort)lv }); // clif_traderequest
                v = Verdict.Ok;
            }
            Reply(v, target.Character.BaseLevel);
        }, () => Reply(Verdict.Gone, 0));
        if (!posted) Reply(Verdict.Gone, 0);
    }

    /// <summary>The requester is gone after the target got the request: the target's partner is cleared and its window closed.</summary>
    private static void UnRequest(Player target, TradeLink link) => OnOwner(target, mb => CancelSide(mb, target, link, resetBound: false));

    /// <summary>
    /// @trade &lt;name&gt; (atcommand.cpp:7755-7775): trade_traderequest(sd, pl_sd) without clif_parse_TradeRequest's checks.
    /// Runs on sd's map actor.
    /// </summary>
    public static void RequestByCommand(MapInstance map, Player sd, Player target)
    {
        if (Defer(sd, m => RequestByCommand(m, sd, target))) return;
        if (target != sd && Elsewhere(map, target.AccountId) == target)
        {
            RequestFar(map, sd, target);
            return;
        }
        TradeRequest(map, sd, target == sd ? sd : map.Find(target.AccountId) as Player);
    }

    // ---------------------------------------------------------------- answer (trade_tradeack)

    private enum AckResult { Gone, Failed, Cancel, None, TooFar, FailedBoth, Accept }

    /// <summary>trade_tradeack (trade.cpp:106-174) with the requester on another map: its checks run on its actor.</summary>
    private static void AckFar(MapInstance map, Player sd, int type, TradeLink link)
    {
        var s = TradeState.Of(sd);
        if (Online(map, s.PartnerId) is not { } tsd)
        {
            Response(sd, TradeAck.CharNotExist);
            s.ClearPartner();
            return;
        }
        s.InFlight = link;
        var busy = CannotStart(map, sd);
        var afar = MayTradeFromAfar(map, sd);
        var aid = sd.AccountId;

        void Reply(AckResult r)
        {
            void Undo() { if (r == AckResult.Accept) OnOwner(tsd, mb => CancelSide(mb, tsd, link, resetBound: false)); } // sd left meanwhile
            if (!OnOwner(sd, ma => Answer(ma, r), Undo)) Undo();
        }

        void Answer(MapInstance ma, AckResult r)
        {
            if (!Answered(sd, link))
            {
                if (r == AckResult.Accept) OnOwner(tsd, mb => CancelSide(mb, tsd, link, resetBound: false)); // sd left meanwhile
                return;
            }
            switch (r)
            {
                case AckResult.Gone:
                    Response(sd, TradeAck.CharNotExist);
                    s.ClearPartner();
                    break;
                case AckResult.Failed: // Already trading or wrong partner.
                    Response(sd, TradeAck.Failed);
                    s.ClearPartner();
                    break;
                case AckResult.Cancel:
                    Response(sd, TradeAck.Cancel);
                    s.DealLocked = 0;
                    s.ClearPartner();
                    break;
                case AckResult.TooFar:
                    Response(sd, TradeAck.TooFar);
                    s.ClearPartner();
                    break;
                case AckResult.FailedBoth:
                    Response(sd, TradeAck.Failed);
                    s.DealLocked = 0;
                    s.ClearPartner();
                    break;
                case AckResult.Accept:
                    s.Trading = true;
                    s.ClearDeal();
                    Response(sd, TradeAck.Accept);
                    break;
            }
            Drain(ma, sd);
        }

        var posted = OnOwner(tsd, mb =>
        {
            var ts = TradeState.Of(tsd);
            if (ts.Trading || ts.PartnerId != aid || ts.Link != link) Reply(AckResult.Failed); // trade.cpp:123-127
            else if (type == 4) // Cancel
            {
                Response(tsd, TradeAck.Cancel);
                ts.DealLocked = 0;
                ts.ClearPartner();
                Reply(AckResult.Cancel);
            }
            else if (type != 3) Reply(AckResult.None); // If client didn't send accept, it's a broken packet?
            else if (!afar) // trade.cpp:141-149
            {
                ts.ClearPartner();
                Reply(AckResult.TooFar);
            }
            else if (busy || CannotStart(mb, tsd)) // trade.cpp:152-162
            {
                Response(tsd, TradeAck.Failed);
                ts.DealLocked = 0;
                ts.ClearPartner();
                Reply(AckResult.FailedBoth);
            }
            else
            {
                ts.Trading = true;
                ts.ClearDeal();
                Response(tsd, TradeAck.Accept);
                Reply(AckResult.Accept);
            }
        }, () => Reply(AckResult.Gone));
        if (!posted)
        {
            s.InFlight = null;
            Response(sd, TradeAck.CharNotExist);
            s.ClearPartner();
        }
    }

    // ---------------------------------------------------------------- deal (trade_tradeadditem, trade_tradeaddzeny, trade_tradeok)

    /// <summary>
    /// trade_tradeadditem (trade.cpp:357-460) with the partner on another map: this player's checks here, the
    /// partner's (pc_checkadditem, pc_inventoryblank, weight) on its actor, which also sends clif_tradeadditem.
    /// </summary>
    private static void AddItemFar(MapInstance map, GameData data, Player sd, int index, short amount, TradeLink link)
    {
        var s = TradeState.Of(sd);
        if (Online(map, s.PartnerId) is not { } target)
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
        // the partner's group level, char id and guild id are read on this actor (only ints; 05-rathena-diff §7.2)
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

        // the partner's checks use the amount asked (trade.cpp:425-441); the exploit cut after them (444-448) only reads this side
        var tradeWeight = id.Weight * amount;
        var final = amount;
        if (s.Items[tradeI].Index == index && s.Items[tradeI].Amount > 0 && s.Items[tradeI].Amount + amount > item.Amount)
            final = (short)(item.Amount - s.Items[tradeI].Amount); // packet deal exploit check
        var finalWeight = id.Weight * final;
        var (dealWeight, dealSpace, copy) = (s.Weight, s.InventorySpace, item.Clone());
        var token = new object();
        s.InFlight = token;

        void Reply(ExItemAdd? r) => OnOwner(sd, ma =>
        {
            if (!Answered(sd, token)) return;
            if (r is null) Cancel(ma, sd); // the partner is gone: trade_tradecancel(sd)
            else if (r != ExItemAdd.Succeed) ItemOk(sd, index, r.Value);
            else if (s.Link == link)
            {
                if (s.Items[tradeI].Index == index && s.Items[tradeI].Amount > 0) s.Items[tradeI].Amount += final; // readjusted
                else s.Items[tradeI] = (index, final);
                s.Weight += finalWeight;
                s.InventorySpace++; // trade_count_stackable: yes
                ItemOk(sd, index, ExItemAdd.Succeed); // Return the index as it was received
            }
            Drain(ma, sd);
        });

        var posted = OnOwner(target, mb =>
        {
            if (TradeState.Of(target).Link != link)
            {
                Reply(ExItemAdd.Succeed); // the partner cancelled meanwhile; its cancel reaches this player next
                return;
            }
            ExItemAdd r;
            if (CheckAddItem(target, id, amount) == CheckAdd.OverAmount) r = ExItemAdd.FailedEachItemOvercount;
            else if (InventoryBlank(target) < dealSpace + 1) r = ExItemAdd.FailedOvercount; // trade_count_stackable: yes
            else if (target.Status.Weight + dealWeight + tradeWeight > target.Status.MaxWeight) r = ExItemAdd.FailedOverweight;
            else
            {
                r = ExItemAdd.Succeed;
                target.Send(AddedPacket(copy, id, final)); // clif_tradeadditem
            }
            Reply(r);
        }, () => Reply(null));
        if (!posted)
        {
            s.InFlight = null;
            Cancel(map, sd);
        }
    }

    /// <summary>trade_tradeaddzeny (trade.cpp:469-491): the partner's MAX_ZENY check and clif_tradeadditem run on its actor.</summary>
    private static void AddZenyFar(MapInstance map, Player sd, int amount, TradeLink link)
    {
        var s = TradeState.Of(sd);
        if (Online(map, s.PartnerId) is not { } target || amount < 0 || amount > sd.Character.Zeny)
        {
            Cancel(map, sd); // no partner, or invalid values, no appropriate packet for it => abort
            return;
        }
        var token = new object();
        s.InFlight = token;

        void Reply(bool ok) => OnOwner(sd, ma =>
        {
            if (!Answered(sd, token)) return;
            if (!ok) Cancel(ma, sd);
            else if (s.Link == link) s.Zeny = amount;
            Drain(ma, sd);
        });

        var posted = OnOwner(target, _ =>
        {
            if (TradeState.Of(target).Link != link)
            {
                Reply(true); // cancelled meanwhile; the cancel reaches this player next
                return;
            }
            if (amount > int.MaxValue - target.Character.Zeny)
            {
                Reply(false);
                return;
            }
            target.Send(new ZcAddExchangeItem3 { Amount = amount }); // clif_tradeadditem(sd, target_sd, 0, amount)
            Reply(true);
        }, () => Reply(false));
        if (!posted)
        {
            s.InFlight = null;
            Cancel(map, sd);
        }
    }

    /// <summary>trade_tradeok (trade.cpp:497-514): clif_tradedeal_lock(target, true) goes out on the partner's actor.</summary>
    private static void OkFar(MapInstance map, Player sd, TradeLink link)
    {
        var s = TradeState.Of(sd);
        if (Online(map, s.PartnerId) is not { } target)
        {
            Cancel(map, sd);
            return;
        }
        s.DealLocked = 1;
        ItemOk(sd, -2, ExItemAdd.Succeed);
        sd.Send(new ZcConcludeExchangeItem { Who = 0 });
        OnOwner(target, _ =>
        {
            if (TradeState.Of(target).Link == link) target.Send(new ZcConcludeExchangeItem { Who = 1 });
        });
    }

    // ---------------------------------------------------------------- cancel (trade_tradecancel)

    /// <summary>trade_tradecancel (trade.cpp:520-584) with the partner on another map: each side is cancelled on its actor.</summary>
    private static void CancelFar(MapInstance map, Player sd, TradeLink link)
    {
        var partner = Online(map, TradeState.Of(sd).PartnerId);
        CancelSide(map, sd, link, resetBound: true); // sd->state.isBoundTrading = 0: only the player who cancels (trade.cpp:528)
        if (partner is not null) OnOwner(partner, mb => CancelSide(mb, partner, link, resetBound: false));
    }

    /// <summary>
    /// One side of trade_tradecancel: before the trade started the partner is cleared and the window closed
    /// (trade.cpp:530-538), after it the deal is given back (GiveBack: clif_additem, SP_ZENY, clif_tradecancelled).
    /// </summary>
    private static void CancelSide(MapInstance map, Player p, TradeLink link, bool resetBound)
    {
        var ps = TradeState.Of(p);
        if (ps.Link != link) return;
        if (resetBound) ps.BoundTrading = 0;
        if (!ps.Trading)
        {
            ps.ClearPartner();
            Cancelled(p);
        }
        else GiveBack(map, p);
        Drain(map, p);
    }

    // ---------------------------------------------------------------- commit (trade_tradecommit)

    private static TradeSide SideOf(Player p, TradeState s) => new(p.AccountId, ((int, int)[])s.Items.Clone(), s.Zeny,
        p.Inventory.Select(i => i.Clone()).ToList(), p.Character.Zeny, p.Status.Weight, p.Status.MaxWeight, p.Character.InventorySlots);

    /// <summary>Step 1 on the pressing player's actor (trade.cpp:597-630).</summary>
    private static void CommitFar(MapInstance map, GameData data, Player sd, TradeLink link)
    {
        var s = TradeState.Of(sd);
        if (Online(map, s.PartnerId) is not { } tsd)
        {
            Cancel(map, sd);
            return;
        }
        s.DealLocked = 2;
        if (!link.Press(sd.AccountId)) return; // Not yet time for trading.
        if (ImpossibleTradeCheck(sd) != 0) // check exploit (trade more items that you have)
        {
            AbortBoth(map, sd, link, resetBound: true);
            return;
        }
        var side = SideOf(sd, s);
        var posted = OnOwner(tsd, mb => CommitAtPartner(mb, tsd, link, side), () => OnOwner(sd, ma => AbortBoth(ma, sd, link, resetBound: true)));
        if (!posted) AbortBoth(map, sd, link, resetBound: true);
    }

    /// <summary>
    /// Ends a commit before step 3 from the initiator's actor: trade_tradecancel(sd) here (resetBound for sd), and the
    /// partner's side is taken back and cancelled on its actor.
    /// </summary>
    private static void AbortBoth(MapInstance map, Player initiator, TradeLink link, bool resetBound)
    {
        if (!link.TryAbort() && link.State != TradeLink.Aborted) return;
        var partner = Online(map, TradeState.Of(initiator).PartnerId);
        CancelSide(map, initiator, link, resetBound);
        if (partner is not null) OnOwner(partner, mb => PartnerAbort(mb, partner, link, resetBound: false));
    }

    /// <summary>Step 2 on the partner's actor (trade.cpp:624-676 for this side).</summary>
    private static void CommitAtPartner(MapInstance map, Player tsd, TradeLink link, TradeSide i)
    {
        var ts = TradeState.Of(tsd);
        if (ts.Link != link || link.State != TradeLink.Committing)
        {
            if (ts.Link != link) link.TryAbort(); // this side was cancelled first; its cancel reaches the initiator
            return;
        }
        if (map.Data is not { } data) return;
        var initiator = Online(map, i.AccountId);
        void CancelBoth(bool partnerCancels)
        {
            if (!link.TryAbort()) return;
            link.TrySettlePartner();
            CancelSide(map, tsd, link, resetBound: partnerCancels);
            if (initiator is not null) OnOwner(initiator, ma => CancelSide(ma, initiator, link, resetBound: !partnerCancels));
        }
        if (ImpossibleTradeCheck(tsd) != 0) // trade_tradecancel(tsd)
        {
            CancelBoth(partnerCancels: true);
            return;
        }
        if (!TradeCheck(data, i.DealZeny, i.Zeny, i.Deal, i.Inventory, ts.Zeny, tsd.Character.Zeny, ts.Items, tsd.Inventory)) // trade_tradecancel(sd)
        {
            CancelBoth(partnerCancels: false);
            return;
        }
        var a = ApplyPartner(data, tsd, ts, i);
        if (a is null)
        {
            CancelBoth(partnerCancels: false);
            return;
        }
        a.Snapshot = map.World?.Economy?.Capture(tsd);
        link.Applied = a;
        if (!link.Move(TradeLink.Committing, TradeLink.PartnerApplied)) return; // the initiator left meanwhile: its PartnerAbort is on the way
        if (initiator is null || !OnOwner(initiator, ma => CommitAtInitiator(ma, initiator, link, i, a)))
            if (link.TryAbort()) PartnerAbort(map, tsd, link, resetBound: false); // the initiator is gone (its Left aborted already)
    }

    /// <summary>
    /// The partner's half of the exchange loop (trade.cpp:633-665), changed for real with its packets parked: the
    /// initiator's items are added here; this side's items go where pc_additem on the copy of the initiator's inventory
    /// (SimAdd) takes them, else clif_additem shows them back. Null when an add threw (nothing changed then).
    /// </summary>
    private static PartnerApply? ApplyPartner(GameData data, Player tsd, TradeState ts, TradeSide i)
    {
        var a = new PartnerApply { PartnerDeal = ((int, int)[])ts.Items.Clone(), PartnerDealZeny = ts.Zeny };
        var sim = i.Inventory.Select(x => x.Clone()).ToList();
        var simWeight = i.Weight;
        tsd.HeldPackets = [];
        try
        {
            for (var k = 0; k < 10; k++)
            {
                var (n, amount) = i.Deal[k];
                if (amount > 0 && i.At(n) is { } give)
                {
                    a.TookFromInitiator[k] = InventoryOps.Add(tsd, data, give, amount, out var slot) == AddItemResult.Success;
                    if (a.TookFromInitiator[k])
                    {
                        a.Added.Add((slot!, amount));
                        SimDelete(data, sim, ref simWeight, n, amount); // pc_delitem(sd, n, amount, 1, 6)
                    }
                }
                var (rn, ramount) = ts.Items[k];
                if (ramount == 0) continue;
                var it = tsd.Inventory.FirstOrDefault(x => x.Index == rn);
                if (it is null || data.Items.Get(it.NameId) is not { } d) continue;
                a.PartnerItems[k] = it.Clone();
                a.GivesToInitiator[k] = SimAdd(data, sim, ref simWeight, i.MaxWeight, i.Slots, it, ramount);
                if (a.GivesToInitiator[k])
                {
                    a.Removed.Add((it.Clone(), ramount));
                    InventoryOps.Delete(tsd, data, rn, ramount, reason: 6, notify: false); // pc_delitem(tsd, n, amount, 1, 6)
                }
                else tsd.Send(InventoryOps.PickupAck(it, d, ramount, 0)); // clif_additem(tsd, n, amount, 0)
            }
            if (i.DealZeny != 0) // pc_getzeny(tsd, sd->deal.zeny)
            {
                var before = tsd.Character.Zeny;
                Status.Experience.GetZeny(tsd, i.DealZeny);
                a.ZenyGot = tsd.Character.Zeny - before;
            }
            if (ts.Zeny != 0) // pc_payzeny(tsd, tsd->deal.zeny)
            {
                var before = tsd.Character.Zeny;
                Status.Experience.PayZeny(tsd, ts.Zeny);
                a.ZenyPaid = before - tsd.Character.Zeny;
            }
        }
        catch (Exception e)
        {
            tsd.HeldPackets = null;
            Undo(data, tsd, a);
            Console.Error.WriteLine($"trade: {tsd.Character.Name}: cross-map exchange failed, taken back: {e.Message}");
            return null;
        }
        a.Parked = tsd.HeldPackets!;
        tsd.HeldPackets = null;
        return a;
    }

    /// <summary>pc_delitem on the copy of an inventory.</summary>
    private static void SimDelete(GameData data, List<InventoryItem> inv, ref int weight, int index, int amount)
    {
        var it = inv.FirstOrDefault(x => x.Index == index);
        if (it is null || it.Amount < amount || data.Items.Get(it.NameId) is not { } d) return;
        it.Amount -= amount;
        weight -= d.Weight * amount;
        if (it.Amount <= 0) inv.Remove(it);
    }

    /// <summary>InventoryOps.Add (pc_additem) on the copy of an inventory: true when the real one will take the item.</summary>
    private static bool SimAdd(GameData data, List<InventoryItem> inv, ref int weight, int maxWeight, int slots, InventoryItem item, int amount)
    {
        if (item.NameId == 0 || amount <= 0 || amount > InventoryOps.MaxAmount) return false;
        if (data.Items.Get(item.NameId) is not { } d || InventoryOps.OverStack(d.StackInventory, d, amount)) return false;
        var w = d.Weight * amount;
        if (weight + w > maxWeight) return false;
        InventoryItem? slot = null;
        if (InventoryOps.IsStackable(d) && item.ExpireTime is null)
        {
            slot = inv.FirstOrDefault(i => i.NameId == item.NameId && i.Bound == item.Bound && i.ExpireTime is null
                                           && i.UniqueId == item.UniqueId && i.Cards.AsSpan().SequenceEqual(item.Cards));
            if (slot is not null)
            {
                if (amount > InventoryOps.MaxAmount - slot.Amount || InventoryOps.OverStack(d.StackInventory, d, amount, slot.Amount)) return false;
                if (slot.Index >= slots) return false;
                slot.Amount += amount;
            }
        }
        if (slot is null)
        {
            var used = inv.Select(i => i.Index).ToHashSet();
            var index = -1;
            for (var k = 0; k < InventoryOps.MaxInventory; k++) if (!used.Contains(k)) { index = k; break; }
            if (index < 0 || index >= slots) return false;
            var copy = item.Clone();
            copy.Index = index;
            copy.Amount = amount;
            inv.Add(copy);
        }
        weight += w;
        return true;
    }

    private sealed class TradeAddFailed : Exception;

    /// <summary>
    /// Step 3 on the initiator's actor: this side of the exchange and the one write for both (trade.cpp:633-686). It
    /// decides the commit; nothing else changes the link while it runs.
    /// </summary>
    private static void CommitAtInitiator(MapInstance map, Player sd, TradeLink link, TradeSide was, PartnerApply a)
    {
        var s = TradeState.Of(sd);
        if (s.Link != link) return; // left or cancelled: Left aborted and told the partner
        if (!link.Move(TradeLink.PartnerApplied, TradeLink.Deciding)) return; // the partner left: its cancel is on the way
        var partner = Online(map, s.PartnerId);
        bool committed;
        try
        {
            committed = map.Data is { } data && s.Trading && s.DealLocked == 2 && Unchanged(sd, s, was) && Exchange(map, data, sd, s, a);
        }
        catch (Exception e) // a bug: the change was put back (EconomyCommit.Run); the outcome must still be known
        {
            Console.Error.WriteLine($"trade: {sd.Character.Name}: cross-map commit failed: {e.Message}");
            committed = false;
        }
        if (committed)
        {
            s.DealLocked = 0;
            s.ClearPartner();
            s.Trading = false;
            s.BoundTrading = 0; // trade.cpp:671
            s.ClearDeal();
            sd.Send(new ZcExecExchangeItem { Result = 0 }); // clif_tradecompleted(sd)
            link.Move(TradeLink.Deciding, TradeLink.Committed);
            if (partner is not null) OnOwner(partner, mb => FinishPartner(mb, partner, link));
            link.Outcome.TrySetResult(true);
        }
        else
        {
            // the write failed or this side changed: nothing changed here, the partner takes its side back (as Trade.Commit)
            link.Move(TradeLink.Deciding, TradeLink.Aborted);
            CancelSide(map, sd, link, resetBound: true);
            if (partner is not null) OnOwner(partner, mb => PartnerAbort(mb, partner, link, resetBound: false));
            link.Outcome.TrySetResult(false);
        }
        Drain(map, sd);
    }

    /// <summary>The initiator is as step 1 copied it: inventory, weight, slots, zeny and deal (05-rathena-diff §7.2 otherwise).</summary>
    private static bool Unchanged(Player sd, TradeState s, TradeSide was)
    {
        if (sd.Character.Zeny != was.Zeny || s.Zeny != was.DealZeny || sd.Status.Weight != was.Weight
            || sd.Status.MaxWeight != was.MaxWeight || sd.Character.InventorySlots != was.Slots) return false;
        if (!s.Items.AsSpan().SequenceEqual(was.Deal) || sd.Inventory.Count != was.Inventory.Count) return false;
        for (var k = 0; k < was.Inventory.Count; k++)
        {
            var (x, y) = (sd.Inventory[k], was.Inventory[k]);
            if (x.Index != y.Index || x.Amount != y.Amount || x.Equip != y.Equip || !SameItem(x, y)) return false;
        }
        return true;
    }

    private static bool SameItem(InventoryItem a, InventoryItem b) =>
        a.NameId == b.NameId && a.Identify == b.Identify && a.Refine == b.Refine && a.Attribute == b.Attribute
        && a.Cards.AsSpan().SequenceEqual(b.Cards) && a.Bound == b.Bound && a.UniqueId == b.UniqueId && a.ExpireTime == b.ExpireTime
        && a.EnchantGrade == b.EnchantGrade && a.Options.Length == b.Options.Length
        && a.Options.Zip(b.Options).All(o => o.First.Id == o.Second.Id && o.First.Value == o.Second.Value && o.First.Param == o.Second.Param);

    /// <summary>This side of the exchange loop and the zeny, written with the partner's snapshot in one transaction.</summary>
    private static bool Exchange(MapInstance map, GameData data, Player sd, TradeState s, PartnerApply a)
    {
        IReadOnlyList<IEconomySnapshot> captured = a.Snapshot is { } snap ? [snap] : [];
        try
        {
            return EconomyCommit.Run(map.World?.Economy, [sd], captured, () =>
            {
                for (var k = 0; k < 10; k++)
                {
                    var (n, amount) = s.Items[k];
                    if (amount > 0)
                    {
                        if (a.TookFromInitiator[k]) InventoryOps.Delete(sd, data, n, amount, reason: 6, notify: false); // pc_delitem(sd, n, amount, 1, 6)
                        else if (sd.Inventory.FirstOrDefault(x => x.Index == n) is { } it && data.Items.Get(it.NameId) is { } d)
                            sd.Send(InventoryOps.PickupAck(it, d, amount, 0)); // clif_additem(sd, n, amount, 0)
                    }
                    var (_, ramount) = a.PartnerDeal[k];
                    if (ramount > 0 && a.GivesToInitiator[k] && a.PartnerItems[k] is { } give
                        && InventoryOps.Add(sd, data, give, ramount) != AddItemResult.Success)
                        throw new TradeAddFailed(); // step 2's copy said it fits: Unchanged makes this unreachable
                }
                if (s.Zeny != 0) Status.Experience.PayZeny(sd, s.Zeny); // pc_payzeny(sd, sd->deal.zeny)
                if (a.PartnerDealZeny != 0) Status.Experience.GetZeny(sd, a.PartnerDealZeny); // pc_getzeny(sd, tsd->deal.zeny)
                return true;
            });
        }
        catch (TradeAddFailed)
        {
            return false; // EconomyCommit.Run put this side back before it threw
        }
    }

    /// <summary>Step 4, committed: the parked packets and clif_tradecompleted(tsd) (trade.cpp:673-680).</summary>
    private static void FinishPartner(MapInstance map, Player tsd, TradeLink link)
    {
        var ts = TradeState.Of(tsd);
        if (ts.Link != link || link.Applied is not { } a || !link.TrySettlePartner()) return;
        foreach (var packet in a.Parked) tsd.Send(packet);
        a.Parked = [];
        ts.DealLocked = 0;
        ts.ClearPartner();
        ts.Trading = false;
        ts.BoundTrading = 0; // trade.cpp:676
        ts.ClearDeal();
        tsd.Send(new ZcExecExchangeItem { Result = 0 }); // clif_tradecompleted(tsd)
        a.Snapshot?.Apply();
        Drain(map, tsd);
    }

    /// <summary>Step 4, aborted: the partner's change is taken back (its parked packets never went out) and the trade cancelled.</summary>
    private static void PartnerAbort(MapInstance map, Player tsd, TradeLink link, bool resetBound)
    {
        var ts = TradeState.Of(tsd);
        if (ts.Link != link) return;
        if (link.TrySettlePartner() && link.Applied is { } a && map.Data is { } data) Undo(data, tsd, a);
        CancelSide(map, tsd, link, resetBound);
    }

    /// <summary>Takes back step 2's change of the partner: what it got goes, what it gave comes back, zeny too.</summary>
    private static void Undo(GameData data, Player p, PartnerApply a)
    {
        for (var k = a.Added.Count - 1; k >= 0; k--)
        {
            var (slot, amount) = a.Added[k];
            if (!p.Inventory.Contains(slot)) continue;
            slot.Amount -= Math.Min(amount, slot.Amount);
            if (slot.Amount <= 0) p.Inventory.Remove(slot);
        }
        for (var k = a.Removed.Count - 1; k >= 0; k--)
        {
            var (before, amount) = a.Removed[k];
            var cur = p.Inventory.FirstOrDefault(x => x.Index == before.Index);
            if (cur is not null && SameItem(cur, before)) cur.Amount += amount;
            else
            {
                var back = before.Clone();
                back.Amount = amount;
                if (cur is not null) back.Index = InventoryOps.FreeIndex(p); // the index was taken meanwhile
                if (before.Amount == amount) back.Equip = 0; // pc_delitem unequipped it when the whole stack went
                p.Inventory.Add(back);
            }
        }
        p.Character.Zeny += a.ZenyPaid - a.ZenyGot;
        a.Added.Clear();
        a.Removed.Clear();
        (a.ZenyGot, a.ZenyPaid) = (0, 0);
        a.Parked = [];
        p.Status.Weight = InventoryOps.Weight(p, data.Items);
        Status.WeightStatus.Resync(p);
    }

    // ---------------------------------------------------------------- leaving and saving

    /// <summary>
    /// unit_remove_map_: trade_tradecancel when a partner is set (unit.cpp:3641-3642), for a trade on one map or two.
    /// A commit before step 3 is aborted (the partner's change taken back); while step 3 decides, the partner keeps its
    /// change and follows the outcome (FinishPartner on its next map, SettleAway after a logout).
    /// </summary>
    internal static void Left(MapInstance map, Player p)
    {
        var s = TradeState.Of(p);
        s.InFlight = null; // an answer that arrives later is stale (Answered)
        s.Waiting.Clear();
        if (s.Link is not { } link)
        {
            if (s.PartnerId != 0) Cancel(map, p);
            return;
        }
        while (true)
        {
            var state = link.State;
            switch (state)
            {
                case TradeLink.Open:
                    CancelFar(map, p, link);
                    return;
                case TradeLink.Committing or TradeLink.PartnerApplied:
                    if (!link.TryAbort()) continue; // moved on; look again
                    if (link.IsPartner(p.AccountId))
                    {
                        var initiator = Online(map, s.PartnerId);
                        PartnerAbort(map, p, link, resetBound: true);
                        if (initiator is not null) OnOwner(initiator, ma => CancelSide(ma, initiator, link, resetBound: false));
                    }
                    else AbortBoth(map, p, link, resetBound: true);
                    return;
                case TradeLink.Deciding:
                    return; // only the partner sees this: the decision runs on the initiator's actor
                case TradeLink.Committed:
                    if (link.IsPartner(p.AccountId)) FinishPartner(map, p, link);
                    return;
                default: // Aborted
                    if (link.IsPartner(p.AccountId)) PartnerAbort(map, p, link, resetBound: false);
                    else CancelSide(map, p, link, resetBound: false);
                    return;
            }
        }
    }

    /// <summary>
    /// The outcome a partner's changed but not yet settled side waits for (true committed), or null when there is none.
    /// No save of the player may be taken meanwhile: MapServer's autosave skips it, the map change save and the logout
    /// save wait for it; EconomyCommit.Run and GuildStorage.Commit refuse it.
    /// </summary>
    public static Task<bool>? Unsettled(Player p) =>
        TradeState.Of(p).Link is { } l && l.Applied is not null && l.IsPartner(p.AccountId) && !l.PartnerSettled ? l.Outcome.Task : null;

    /// <summary>
    /// Runs job on the map's actor once no cross-map trade of p waits for its outcome there: at once, or after the trade's
    /// own step (its post was queued before the outcome is told). A player who left the map meanwhile is not waited for;
    /// the job looks at that. closed: the map's queue takes no more jobs. Call on the map's actor.
    /// </summary>
    internal static void WhenSettled(MapInstance map, Player p, Action job, Action? closed = null)
    {
        if (Unsettled(p) is not { } outcome || (p.Map ?? p.PendingMap) != map)
        {
            job();
            return;
        }
        outcome.ContinueWith(_ =>
        {
            try { map.Actor.Post(() => WhenSettled(map, p, job, closed)); }
            catch (InvalidOperationException) { closed?.Invoke(); }
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// After a logout in the middle of a commit (MapServer.LeaveAsync, the player off every map and the outcome known):
    /// the partner's side is settled here. True when it settled one: the logout save must be taken again (aborted: the
    /// change was taken back; committed: the items the trade wrote now carry their row ids, SaveSnapshot.Apply).
    /// </summary>
    public static bool SettleAway(Player p, GameData data, bool committed)
    {
        var s = TradeState.Of(p);
        if (s.Link is not { } link || link.Applied is not { } a || !link.TrySettlePartner()) return false;
        if (!committed) Undo(data, p, a);
        else a.Snapshot?.Apply();
        a.Parked = [];
        s.DealLocked = 0;
        s.ClearPartner();
        s.Trading = false;
        s.BoundTrading = 0;
        s.ClearDeal();
        return true;
    }
}
