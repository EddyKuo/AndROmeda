// ItemUi operations for the Laphine synthesis and upgrade windows (laphine_synthesis.yml, laphine_upgrade.yml;
// rathena laphine_synthesis, laphine_upgrade, clif_parse_laphine_*).
namespace RoServer.GameApi;

/// <summary>One stack handed to a Laphine synthesis: server inventory index and amount.</summary>
public sealed record LaphineMaterial(int Index, int Count);

/// <summary>The Laphine synthesis and upgrade windows.</summary>
public interface ILaphineApi
{
    /// <summary>
    /// laphine_synthesis: opens the synthesis window of <paramref name="itemId"/> (ZC_RANDOM_COMBINE_ITEM_UI_OPEN). itemId 0
    /// means the item the subject is using; InvalidArgument when there is none or it is not DelayConsume. Unavailable when a
    /// synthesis window is open already; NotFound when the item is not in laphine_synthesis.yml.
    /// </summary>
    ApiResult OpenLaphineSynthesis(CallContext ctx, int itemId);
    /// <summary>CZ_RANDOM_COMBINE_ITEM_UI_CLOSE.</summary>
    ApiResult CloseLaphineSynthesis(CallContext ctx);
    /// <summary>
    /// CZ_REQ_RANDOM_COMBINE_ITEM: gives the materials for the open synthesis <paramref name="itemId"/> and gets a random
    /// item of its reward group. Unavailable when that window is not open; InvalidArgument for the wrong number of stacks,
    /// a repeated or empty index, or a stack the synthesis does not take (LAPHINE_SYNTHESIS_ITEM); NotEnoughItems when a
    /// count is not the required amount or the stack is short (LAPHINE_SYNTHESIS_AMOUNT).
    /// </summary>
    ApiResult LaphineSynthesize(CallContext ctx, int itemId, IReadOnlyList<LaphineMaterial> materials);
    /// <summary>
    /// laphine_upgrade: opens the upgrade window of the item the subject is using (ZC_RANDOM_UPGRADE_ITEM_UI_OPEN).
    /// InvalidArgument when no DelayConsume item is in use; Unavailable when an upgrade window is open already; NotFound
    /// when the item is not in laphine_upgrade.yml.
    /// </summary>
    ApiResult OpenLaphineUpgrade(CallContext ctx);
    /// <summary>CZ_RANDOM_UPGRADE_ITEM_UI_CLOSE.</summary>
    ApiResult CloseLaphineUpgrade(CallContext ctx);
    /// <summary>
    /// CZ_REQ_RANDOM_UPGRADE_ITEM: upgrades the stack at <paramref name="index"/> with the open window's item
    /// <paramref name="itemId"/> (new random options and refine). Unavailable when that window is not open; InvalidArgument
    /// when the stack is not a target or fails a check; NotEnoughItems when the upgrade item is gone.
    /// </summary>
    ApiResult LaphineUpgrade(CallContext ctx, int itemId, int index);
}
