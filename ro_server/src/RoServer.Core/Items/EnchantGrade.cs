// The enchant grade window (script command enchantgradeui): raises an item's enchant grade with materials, zeny and
// an optional catalyst ("blessing"). Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_ui_open OUT_UI_ENCHANTGRADE 21965-21990, clif_enchantgrade_add 23916-23961, clif_parse_enchantgrade_add
// 23963-24017, clif_enchantgrade_result 24030-24041, clif_enchantgrade_announce 24043-24055,
// clif_parse_enchantgrade_start 24057-24241, clif_parse_enchantgrade_close 24243-24249; e_enchantgrade_result
// status.hpp:179-185.
// Differences on purpose: every check runs before anything changes, then items, zeny and the grade change are
// written in one transaction (EconomyCommit, PRD §3.2 #8); a failed write rolls back and sends nothing. A blessing
// whose catalyst amount comes to 0 (no steps, or a grade without a catalyst) is rejected with nothing changed: rathena
// finds no stack for item 0 or has pc_delitem refuse amount 0 and returns, maybe after deleting the other material.
// The fail announce goes out after the result (rathena: before), as it is only sent once the change is written.
// Left out: log_pick_pc (LOG_TYPE_ENCHANTGRADE); the protect item (unused after PACKETVER_RE 20200819).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>e_enchantgrade_result plus the silent rejections of clif_parse_enchantgrade_start.</summary>
public enum EnchantGradeOutcome
{
    Success = 0, Failed = 1, Downgraded = 2, Broken = 3,
    NotOpen = 10, InvalidItem, NotAllowed, NotEnoughZeny, NotEnoughItems, StoreFailed,
}

public readonly record struct EnchantGradeAttempt(EnchantGradeOutcome Outcome, int Grade, int Refine);

/// <summary>What the window shows for an item (ZC_GRADE_ENCHANT_MATERIAL_LIST); Level null when the item's level has no grades.</summary>
public sealed record EnchantGradeInfo(int Index, EnchantGradeLevel? Level, int SuccessChance);

public static class EnchantGrade
{
    /// <summary>out_ui_type OUT_UI_ENCHANTGRADE (clif.hpp:1423).</summary>
    public const sbyte OutUiEnchantGrade = 8;

    /// <summary>clif_ui_open(sd, OUT_UI_ENCHANTGRADE, 0): sets state.enchantgrade_open.</summary>
    public static void Open(Player p)
    {
        ItemUiState.Of(p).EnchantGradeOpen = true;
        p.Send(new ZcUiOpen { UiType = OutUiEnchantGrade, Data = 0 });
    }

    /// <summary>clif_parse_enchantgrade_close.</summary>
    public static void Close(Player p) => ItemUiState.Of(p).EnchantGradeOpen = false;

    /// <summary>clif_enchantgrade_add: the material list for index (server index), or the empty list (index -1).</summary>
    public static ZcGradeEnchantMaterialList MaterialList(InventoryItem? it, EnchantGradeLevel? level)
    {
        var pkt = new ZcGradeEnchantMaterialList { BlessingInfo = new GradeEnchantBlessing() };
        if (it is null || level is null)
        {
            pkt.Index = -1;
            return pkt;
        }
        pkt.Index = (short)(it.Index + 2);
        pkt.SuccessChance = level.Chances[Math.Min((int)it.Refine, EnchantGradeDb.MaxRefine)] / 100;
        pkt.BlessingInfo = new GradeEnchantBlessing
        {
            Id = level.CatalystItem, Amount = level.CatalystAmountPerStep, MaxBlessing = level.CatalystMaximumSteps,
            Bonus = level.CatalystChanceIncrease / 100,
        };
        foreach (var option in level.Options.Values)
            pkt.MaterialInfo.Add(new GradeEnchantMaterial
            {
                Nameid = option.Item, Amount = option.Amount, Price = option.Zeny,
                Downgrade = option.DowngradeAmount > 0 ? 1 : 0, Breakable = (sbyte)(option.BreakingRate > 0 ? 1 : 0),
            });
        return pkt;
    }

    /// <summary>clif_parse_enchantgrade_add: answers with the material list; null when rathena sends nothing.</summary>
    public static EnchantGradeInfo? Select(Player p, GameData data, int index)
    {
        if (!ItemUiState.Of(p).EnchantGradeOpen) return null;
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (index is < 0 or >= InventoryOps.MaxInventory || it is null || data.Items.Get(it.NameId) is not { } d) return null;
        var db = data.ItemUi.EnchantGrades;
        if (!db.Supports(d.Type) || !d.Gradable) return null;
        if (db.Levels(d) is not { } levels)
        {
            p.Send(MaterialList(null, null));
            return new EnchantGradeInfo(index, null, 0);
        }
        if (levels.GetValueOrDefault(it.EnchantGrade) is not { } level) return null;
        p.Send(MaterialList(it, level));
        return new EnchantGradeInfo(index, level, level.Chances[Math.Min((int)it.Refine, EnchantGradeDb.MaxRefine)]);
    }

    private static void SendResult(Player p, int index, int grade, EnchantGradeOutcome result) =>
        p.Send(new ZcGradeEnchantAck { Index = (short)(index + 2), Grade = (short)grade, Result = (int)result });

    private static ZcGradeEnchantBroadcastResult Announce(Player p, InventoryItem it, bool success) => new()
    {
        Name = System.Text.Encoding.Latin1.GetBytes(p.Character.Name), ItemId = (uint)it.NameId, Grade = it.EnchantGrade, Status = (sbyte)(success ? 1 : 0),
    };

    /// <summary>
    /// clif_parse_enchantgrade_start. index is the server index, materialIndex the option id, blessing the number of
    /// catalyst steps (used when blessingFlag). sendAll gets ZC_GRADE_ENCHANT_BROADCAST_RESULT (ALL_CLIENT).
    /// </summary>
    public static EnchantGradeAttempt Start(Player p, GameData data, IEconomyStore? store, IRandom rnd, int index, int materialIndex,
        bool blessingFlag, int blessing, Action<IPacket>? sendAll)
    {
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (!ItemUiState.Of(p).EnchantGradeOpen) return new(EnchantGradeOutcome.NotOpen, it?.EnchantGrade ?? 0, it?.Refine ?? 0);
        if (index is < 0 or >= InventoryOps.MaxInventory || it is null || data.Items.Get(it.NameId) is not { } d)
            return new(EnchantGradeOutcome.InvalidItem, 0, 0);
        var no = new EnchantGradeAttempt(EnchantGradeOutcome.NotAllowed, it.EnchantGrade, it.Refine);
        if (data.ItemUi.EnchantGrades.Next(d, it.EnchantGrade) is not { } level) return no;
        var refine = Math.Min((int)it.Refine, EnchantGradeDb.MaxRefine);
        var totalChance = level.Chances[refine];
        if (totalChance == 0) return no;
        if (level.Options.GetValueOrDefault(materialIndex) is not { } option) return no;
        if (p.Character.Zeny < option.Zeny) return new(EnchantGradeOutcome.NotEnoughZeny, it.EnchantGrade, it.Refine);

        var required = new Dictionary<InventoryItem, int>();
        bool Need(int item, int amount)
        {
            if (ItemEnchant.Search(p, item) is not { } stack || stack.Amount < amount) return false;
            required[stack] = amount;
            return true;
        }
        var steps = Math.Clamp(blessing, 0, level.CatalystMaximumSteps);
        if (blessingFlag)
        {
            if (level.CatalystItem == 0 || (level.CatalystItem != option.Item && level.CatalystAmountPerStep * steps <= 0)) return no;
            if (level.CatalystItem == option.Item)
            {
                if (!Need(level.CatalystItem, level.CatalystAmountPerStep * steps + option.Amount))
                    return new(EnchantGradeOutcome.NotEnoughItems, it.EnchantGrade, it.Refine);
            }
            else if (!Need(level.CatalystItem, level.CatalystAmountPerStep * steps) || !Need(option.Item, option.Amount))
                return new(EnchantGradeOutcome.NotEnoughItems, it.EnchantGrade, it.Refine);
            totalChance += steps * level.CatalystChanceIncrease;
        }
        else if (!Need(option.Item, option.Amount)) return new(EnchantGradeOutcome.NotEnoughItems, it.EnchantGrade, it.Refine);

        // The rolls, in rathena's order: success first, the break roll only after a failure.
        var success = rnd.Next(10000) < totalChance;
        var broken = !success && option.BreakingRate > 0 && rnd.Next(10000) < option.BreakingRate;
        var result = success ? EnchantGradeOutcome.Success : broken ? EnchantGradeOutcome.Broken
            : option.DowngradeAmount > 0 ? EnchantGradeOutcome.Downgraded : EnchantGradeOutcome.Failed;
        var announce = success ? level.AnnounceSuccess : level.AnnounceFail;
        ZcGradeEnchantBroadcastResult? failAnnounce = !success && announce ? Announce(p, it, false) : null;

        var ok = EconomyCommit.Run(store, [p], () =>
        {
            foreach (var (stack, amount) in required) InventoryOps.Delete(p, data, stack.Index, amount);
            Status.Experience.PayZeny(p, option.Zeny);
            switch (result)
            {
                case EnchantGradeOutcome.Success:
                    it.EnchantGrade = (byte)Math.Min(it.EnchantGrade + 1, EnchantGradeDb.MaxEnchantgrade);
                    it.Refine = 0; // on success the refine is reset
                    break;
                case EnchantGradeOutcome.Broken:
                    InventoryOps.Delete(p, data, index, 1);
                    break;
                case EnchantGradeOutcome.Downgraded:
                    it.Refine = (byte)Math.Clamp(it.Refine - option.DowngradeAmount, 0, EnchantGradeDb.MaxRefine);
                    break;
            }
            // clif_enchantgrade_result reads the slot after the change: a broken item's slot is empty (grade 0)
            SendResult(p, index, result == EnchantGradeOutcome.Broken ? 0 : it.EnchantGrade, result);
            return true;
        });
        if (!ok) return new(EnchantGradeOutcome.StoreFailed, it.EnchantGrade, it.Refine);
        if (failAnnounce is not null) sendAll?.Invoke(failAnnounce);
        if (success && announce) sendAll?.Invoke(Announce(p, it, true));
        return new(result, result == EnchantGradeOutcome.Broken ? 0 : it.EnchantGrade, result == EnchantGradeOutcome.Broken ? 0 : it.Refine);
    }
}
