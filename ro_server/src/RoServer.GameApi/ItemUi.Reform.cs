// ItemUi operations for the item reform window (item_reform.yml; rathena item_reform, clif_parse_item_reform_*).
namespace RoServer.GameApi;

/// <summary>The item reform window (rathena script command item_reform, packets CZ_ITEM_REFORM / CZ_CLOSE_REFORM_UI).</summary>
public interface IItemReformApi
{
    /// <summary>
    /// item_reform: opens the reform window of reform item <paramref name="itemId"/> for the subject (ZC_OPEN_REFORM_UI).
    /// itemId 0 means the item the subject is using (an item script); InvalidArgument when there is none or it is not a
    /// DelayConsume item. NotFound when the item is not in item_reform.yml.
    /// </summary>
    ApiResult OpenReform(CallContext ctx, int itemId);
    /// <summary>CZ_CLOSE_REFORM_UI: closes the window (nothing happens when it is not open).</summary>
    ApiResult CloseReform(CallContext ctx);
    /// <summary>
    /// CZ_ITEM_REFORM: reforms the inventory stack at <paramref name="index"/> (server index, as InventoryEntry.Index) with
    /// the open window's reform item <paramref name="itemId"/>. Unavailable when that window is not open; InvalidArgument when
    /// the stack is not a base item of the reform or fails its checks (identified, not worn, refine range, cards, options);
    /// NotEnoughItems when materials are missing. On Ok the materials and, when a used item opened the window, that item
    /// are taken and the stack becomes the result item.
    /// </summary>
    ApiResult Reform(CallContext ctx, int itemId, int index);
}
