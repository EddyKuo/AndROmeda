// Refining: the refine window and the refine script commands. Ported from rathena
// src/map/clif.cpp:22520-22800 (clif_refineui_open, clif_parse_refineui_close, clif_refineui_info,
// clif_parse_refineui_add, clif_parse_refineui_refine), 6962-6977 (clif_refine),
// 25105-25124 (clif_broadcast_refine_result) and src/map/script.cpp:9383-9416 (getequipname),
// 9511-9530 (getequipisequiped), 9539-9561 (getequipisenableref), 9568-9587 (getequiprefinerycnt),
// 9684-9721 (getequippercentrefinery), 9728-9797 (successrefitem), 9802-9831 (failedrefitem),
// 9836-9876 (downrefitem), 26764-26784 (refineui) (commit 1c33058), GPL-3.0.
//
// Differences on purpose: a refine in the window (zeny, material, blessings, the item) is written
// in one transaction before the client hears of it (Market.Run).
// successrefitem gives the fame of one's own forged weapon refined to +10 (Social/Fame.cs).
// Left out: feature.refineui switch (on), item logs,
// broadcast_hide_name.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Items;

/// <summary>sd->state.refineui_open.</summary>
public sealed class RefineState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, RefineState> States = new();

    public static RefineState Of(Player p) => States.GetValue(p, _ => new RefineState());

    public bool UiOpen { get; set; }
}

/// <summary>rathena e_ack_itemrefining.</summary>
public enum RefineResult : ushort { Success = 0, Failure = 1, Downgrade = 2, Failure2 = 3 }

public static class Refine
{
    public const int BlacksmithBlessing = 6635; // ITEMID_BLACKSMITH_BLESSING
    private const uint EffectFailure = 2, EffectSuccess = 3; // NOTIFYEFFECT_REFINE_*

    /// <summary>equip_index_check + pc_checkequip(sd, equip_bitmask[slot]): the item worn at EQI slot, or null.</summary>
    public static InventoryItem? Worn(Player p, int equipSlot) => RandomOptions.Worn(p, equipSlot);

    /// <summary>getequipisenableref: worn, refineable and not a rental.</summary>
    public static bool CanRefine(Player p, GameData data, int equipSlot) =>
        Worn(p, equipSlot) is { } it && data.Items.Get(it.NameId) is { Refineable: true } && it.ExpireTime is null;

    /// <summary>getequippercentrefinery: the chance in percent of the next refine with normal (or enriched) materials.</summary>
    public static int Chance(Player p, GameData data, int equipSlot, bool enriched)
    {
        if (Worn(p, equipSlot) is not { NameId: > 0 } it || data.Items.Get(it.NameId) is not { } d) return 0;
        if (data.Refine.Next(d, it.Refine) is not { } info) return 0;
        var cost = info.Costs.FirstOrDefault(c => c.Type == (enriched ? RefineCostType.Enriched : RefineCostType.Normal));
        return cost is null ? 0 : cost.Rate / 100;
    }

    /// <summary>clif_refine.</summary>
    public static ZcAckItemrefining Ack(InventoryItem it, RefineResult result) =>
        new() { Result = (ushort)result, Index = (ushort)(it.Index + 2), Value = (ushort)it.Refine };

    /// <summary>successrefitem: +count (capped at MAX_REFINE) on the worn item. Returns the new refine, -1 when nothing is worn.</summary>
    public static int Success(Player p, GameData data, int equipSlot, int count = 1)
    {
        if (Worn(p, equipSlot) is not { } it || data.Items.Get(it.NameId) is not { } d) return -1;
        if (it.Refine >= GameConstants.MaxRefine) return GameConstants.MaxRefine;
        var ep = it.Equip;
        it.Refine = (byte)Math.Clamp(it.Refine + count, 0, GameConstants.MaxRefine);
        InventoryOps.Unequip(p, data, it, notify: true, recalc: false); // status calc will happen in pc_equipitem() below
        p.Send(Ack(it, RefineResult.Success));
        RandomOptions.Resend(p, d, it, 3); // clif_delitem(type 3) + clif_additem
        InventoryOps.Equip(p, data, it.Index, ep);
        Status.Experience.MiscEffect(p, EffectSuccess);
        if (d.Type == ItemType.Weapon) // script.cpp:9769-9771
            Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.EnchantSuccess, d.WeaponLevel, it.Refine);
        if (it.Refine == data.Battle.Get("blacksmith_fame_refine_threshold", 10) && d.Type == ItemType.Weapon) // script.cpp:9772-9788
            Social.Fame.RefinedOwnForge(p, data, it.Cards, d.WeaponLevel);
        return it.Refine;
    }

    /// <summary>failedrefitem: the worn item is lost. False when nothing is worn.</summary>
    public static bool Fail(Player p, GameData data, int equipSlot)
    {
        if (Worn(p, equipSlot) is not { } it) return false;
        it.Refine = 0;
        InventoryOps.Unequip(p, data, it); //recalculate bonus
        p.Send(Ack(it, RefineResult.Failure));
        InventoryOps.Delete(p, data, it.Index, 1, reason: 2);
        Status.Experience.MiscEffect(p, EffectFailure);
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.EnchantFail, 1); // script.cpp:9822
        return true;
    }

    /// <summary>downrefitem: -count on the worn item. Returns the new refine, -1 when nothing is worn.</summary>
    public static int Downgrade(Player p, GameData data, int equipSlot, int count = 1)
    {
        if (Worn(p, equipSlot) is not { } it || data.Items.Get(it.NameId) is not { } d) return -1;
        var ep = it.Equip;
        InventoryOps.Unequip(p, data, it, notify: true, recalc: false); // status calc will happen in pc_equipitem() below
        it.Refine = (byte)Math.Clamp(it.Refine - count, 0, GameConstants.MaxRefine);
        p.Send(Ack(it, RefineResult.Downgrade));
        RandomOptions.Resend(p, d, it, 3);
        InventoryOps.Equip(p, data, it.Index, ep);
        Status.Experience.MiscEffect(p, EffectFailure);
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.EnchantFail, it.Refine); // script.cpp:9871
        return it.Refine;
    }

    /// <summary>buildin_refineui / clif_refineui_open.</summary>
    public static void OpenUi(Player p)
    {
        var st = RefineState.Of(p);
        if (st.UiOpen) return;
        p.Send(new ZcOpenRefiningUi());
        st.UiOpen = true;
    }

    /// <summary>clif_parse_refineui_close.</summary>
    public static void CloseUi(Player p) => RefineState.Of(p).UiOpen = false;

    /// <summary>clif_parse_refineui_add: index is the client index.</summary>
    public static bool Select(Player p, GameData data, int index)
    {
        if (!RefineState.Of(p).UiOpen) return false; // Check if the refine UI is open
        var idx = index - 2;
        if (idx is < 0 or >= InventoryOps.MaxInventory) return false; // Check if the index is valid
        return SendInfo(p, data, idx);
    }

    /// <summary>clif_refineui_info: the materials for the next refine of the item at server index idx.</summary>
    public static bool SendInfo(Player p, GameData data, int idx)
    {
        if (p.Inventory.FirstOrDefault(i => i.Index == idx) is not { } item || data.Items.Get(item.NameId) is not { } id) return false;
        // Check if the item is identified / broken
        if (!item.Identify || item.Attribute != 0) return false;
        var packet = new ZcRefiningMaterialList { ItemIndex = (short)(idx + 2) };
        if (data.Refine.Next(id, item.Refine) is { } info)
        {
            packet.BlacksmithBlessing = (sbyte)info.BlessingAmount;
            foreach (var cost in info.Costs.OrderBy(c => c.Type))
            {
                packet.Req.Add(new ZcRefiningMaterialListSub
                {
                    ItemId = (uint)(data.Items.Get(cost.Material)?.Id ?? 0), Chance = (sbyte)(cost.Rate / 100), Zeny = cost.Price,
                });
            }
        }
        p.Send(packet);
        return true;
    }

    /// <summary>
    /// clif_parse_refineui_refine: index is the client index, material the item id, blessing whether Blacksmith Blessings
    /// protect the item. Returns the result, or null when the request was ignored.
    /// </summary>
    public static RefineResult? Request(GameWorld world, Player sd, int index, int material, bool blessing, IRandom rnd)
    {
        var data = world.Data;
        if (!RefineState.Of(sd).UiOpen) return null; // Check if the refine UI is open
        var idx = index - 2;
        if (idx is < 0 or >= InventoryOps.MaxInventory) return null;
        if (sd.Inventory.FirstOrDefault(i => i.Index == idx) is not { } item || data.Items.Get(item.NameId) is not { } id) return null;
        if (!item.Identify || item.Attribute != 0) return null;
        if (data.Refine.Next(id, item.Refine) is not { } info) return null; // No refine possible
        if (info.Costs.Count == 0) return null; // No possibilities were found
        // Check if the player has the selected material
        if (sd.Inventory.OrderBy(i => i.Index).FirstOrDefault(i => i.NameId == material && i.Amount > 0) is not { } mat) return null;
        InventoryItem? bless = null;
        var blessAmount = 0;
        if (blessing)
        {
            blessAmount = info.BlessingAmount;
            // Player tried to use blacksmith blessing on a refine level, where it is not available
            if (blessAmount == 0) return null;
            bless = sd.Inventory.OrderBy(i => i.Index).FirstOrDefault(i => i.NameId == BlacksmithBlessing && i.Amount > 0);
            if (bless is null || bless.Amount < blessAmount) return null;
        }
        var cost = info.Costs.FirstOrDefault(c => data.Items.Get(c.Material)?.Id == material);
        // The material was not in the list of possible materials
        if (cost is null) return null;
        // Try to pay for the refine
        if (sd.Character.Zeny < cost.Price)
        {
            sd.Send(new ZcPcPurchaseResult { Result = 1 }); // PURCHASE_FAIL_MONEY: "You do not have enough zeny."
            return null;
        }
        RefineResult result = RefineResult.Failure2;
        Action? broadcast = null; // sent to others only when the write went through
        var ok = Market.Run(world, [sd], new MarketWrites(), () =>
        {
            Status.Experience.PayZeny(sd, cost.Price);
            // Delete the required material
            if (!InventoryOps.Delete(sd, data, mat.Index, 1)) throw new InvalidOperationException("refine: material gone");
            // Delete the required blacksmith blessings
            if (blessAmount > 0 && !InventoryOps.Delete(sd, data, bless!.Index, blessAmount)) throw new InvalidOperationException("refine: blessing gone");
            // Try to refine the item
            if (cost.Rate >= rnd.Next(10000))
            {
                // Success
                item.Refine = (byte)Math.Clamp(item.Refine + 1, 0, GameConstants.MaxRefine);
                Status.Experience.MiscEffect(sd, EffectSuccess);
                sd.Send(Ack(item, RefineResult.Success));
                if (info.BroadcastSuccess)
                {
                    var (nameId, level) = (item.NameId, item.Refine);
                    broadcast = () => Broadcast(world, sd, nameId, level, true);
                }
                if (id.Type == ItemType.Weapon) // clif.cpp:22772-22774
                    Achievements.AchievementHooks.Update(sd, Achievements.AchievementGroup.EnchantSuccess, id.WeaponLevel, item.Refine);
                SendInfo(sd, data, idx);
                result = RefineResult.Success;
                return true;
            }
            // Failure
            if (info.BroadcastFailure)
            {
                var (nameId, level) = (item.NameId, item.Refine);
                broadcast = () => Broadcast(world, sd, nameId, level, false);
            }
            if (blessAmount > 0)
            { // Blacksmith blessings were used to prevent breaking and downgrading
                sd.Send(Ack(item, RefineResult.Failure2));
                SendInfo(sd, data, idx);
                result = RefineResult.Failure2;
            }
            else if (cost.BreakingRate > 0 && rnd.Next(10000) < cost.BreakingRate)
            { // Delete the item if it is breakable
                sd.Send(Ack(item, RefineResult.Failure));
                InventoryOps.Delete(sd, data, idx, 1, reason: 2);
                result = RefineResult.Failure;
            }
            else if (cost.DowngradeAmount > 0)
            { // Downgrade the item if necessary
                item.Refine = (byte)Math.Clamp(item.Refine - cost.DowngradeAmount, 0, GameConstants.MaxRefine);
                sd.Send(Ack(item, RefineResult.Downgrade));
                SendInfo(sd, data, idx);
                result = RefineResult.Downgrade;
            }
            else
            { // Only show failure, but dont do anything
                sd.Send(Ack(item, RefineResult.Failure2));
                SendInfo(sd, data, idx);
                result = RefineResult.Failure2;
            }
            Status.Experience.MiscEffect(sd, EffectFailure);
            Achievements.AchievementHooks.Update(sd, Achievements.AchievementGroup.EnchantFail, 1); // clif.cpp:22802
            return true;
        });
        if (!ok) return null;
        broadcast?.Invoke();
        return result;
    }

    /// <summary>clif_broadcast_refine_result to every client (ALL_CLIENT), each on its own map queue.</summary>
    public static void Broadcast(GameWorld world, Player sd, int itemId, int level, bool success)
    {
        var bytes = System.Text.Encoding.Latin1.GetBytes(sd.Character.Name);
        var name = bytes[..Math.Min(bytes.Length, 23)]; // a text field: at most NAME_LENGTH - 1 bytes
        var packet = new ZcBroadcastItemrefiningResult { Name = name, ItemId = (uint)itemId, RefineLevel = (sbyte)level, Status = (sbyte)(success ? 1 : 0) };
        foreach (var o in world.Online)
        {
            if (o == sd) o.Send(packet);
            else o.Map?.Actor.Post(() => o.Send(packet));
        }
    }
}
