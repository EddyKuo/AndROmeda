// ItemUi operations for the item_enchant window (item_enchant.yml) and the enchant grade window (enchantgrade.yml):
// rathena script commands item_enchant and enchantgradeui open them; the operations below do what the window
// packets do (clif_parse_enchantwindow_*, clif_parse_enchantgrade_*), so content and MCP can drive them too.
// Index is the server inventory index (InventoryEntry.Index). All act on ctx.Subject.
using System.Text.Json.Serialization;

namespace RoServer.GameApi;

/// <summary>An enchant window request that ran: Success false is a lost roll (zeny and materials are spent).</summary>
public sealed record EnchantResult(bool Success, int EnchantItemId);

/// <summary>e_enchantgrade_result (rathena status.hpp:179-185) of a grade attempt that ran.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GradeEnchantStatus>))]
public enum GradeEnchantStatus { Success = 0, Failed = 1, Downgraded = 2, Broken = 3 }

/// <summary>A grade attempt: the item's grade and refine afterwards (0, 0 when it broke).</summary>
public sealed record GradeEnchantResult(GradeEnchantStatus Status, int Grade, int Refine);

/// <summary>The item_enchant window (item_enchant.yml) and the enchant grade window (enchantgrade.yml).</summary>
public interface IEnchantApi
{
    /// <summary>
    /// item_enchant: opens the enchant window of item_enchant.yml entry group (ZC_UI_OPEN_V3). NotFound for an unknown
    /// group; Overweight when the subject carries 70% or more of the maximum (the window is not opened).
    /// </summary>
    ApiResult OpenEnchant(CallContext ctx, long group);
    /// <summary>The item_enchant.yml id of the subject's open enchant window, 0 when none is open.</summary>
    ApiResult<long> OpenEnchantGroup(CallContext ctx);
    /// <summary>
    /// CZ_REQUEST_RANDOM_ENCHANT: a random enchant into the next free enchant slot. Unavailable when the window for group
    /// is not open or the item may not be enchanted; NotFound for an unknown item index; NotEnoughZeny / NotEnoughItems
    /// change nothing. Ok with Success false: the roll failed and the price was paid.
    /// </summary>
    ApiResult<EnchantResult> Enchant(CallContext ctx, long group, int index);
    /// <summary>CZ_REQUEST_PERFECT_ENCHANT: puts enchantItemId into the next free enchant slot. Results as Enchant.</summary>
    ApiResult<EnchantResult> PerfectEnchant(CallContext ctx, long group, int index, int enchantItemId);
    /// <summary>CZ_REQUEST_UPGRADE_ENCHANT: replaces the enchant in slot with its upgrade. Results as Enchant.</summary>
    ApiResult<EnchantResult> UpgradeEnchant(CallContext ctx, long group, int index, int slot);
    /// <summary>CZ_REQUEST_RESET_ENCHANT: removes every enchant. Results as Enchant.</summary>
    ApiResult<EnchantResult> ResetEnchant(CallContext ctx, long group, int index);
    /// <summary>CZ_CLOSE_UI_ENCHANT.</summary>
    ApiResult CloseEnchant(CallContext ctx);

    /// <summary>enchantgradeui: opens the enchant grade window (ZC_UI_OPEN OUT_UI_ENCHANTGRADE).</summary>
    ApiResult OpenEnchantGrade(CallContext ctx);
    /// <summary>
    /// CZ_GRADE_ENCHANT_REQUEST: tries to raise the grade of the item at index with material option (enchantgrade.yml
    /// Option) and blessingSteps catalyst steps (0 = no blessing). Unavailable when the window is not open or the item
    /// cannot be graded further / the option is unknown; NotFound for an unknown index; NotEnoughZeny / NotEnoughItems
    /// change nothing.
    /// </summary>
    ApiResult<GradeEnchantResult> GradeEnchant(CallContext ctx, int index, int option, int blessingSteps);
    /// <summary>CZ_GRADE_ENCHANT_CLOSE_UI.</summary>
    ApiResult CloseEnchantGrade(CallContext ctx);
}
