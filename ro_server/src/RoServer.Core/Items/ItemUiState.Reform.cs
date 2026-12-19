// Item reform window state (rathena map_session_data::state.item_reform, pc.hpp).
namespace RoServer.Core.Items;

public sealed partial class ItemUiState
{
    /// <summary>state.item_reform: the reform item whose window is open, 0 when closed.</summary>
    public int ItemReform { get; set; }
    /// <summary>
    /// sd->itemindex when the window was opened by using the reform item (sd->itemid == state.item_reform),
    /// -1 otherwise; a successful reform deletes one from that index (clif_parse_item_reform_start).
    /// </summary>
    public int ItemReformFromIndex { get; set; } = -1;
}
