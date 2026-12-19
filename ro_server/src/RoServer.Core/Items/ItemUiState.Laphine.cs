// Laphine window state (rathena map_session_data::state.laphine_synthesis / laphine_upgrade, pc.hpp).
namespace RoServer.Core.Items;

public sealed partial class ItemUiState
{
    /// <summary>state.laphine_synthesis: the synthesis item whose window is open, 0 when closed.</summary>
    public int LaphineSynthesis { get; set; }
    /// <summary>state.laphine_upgrade: the upgrade item whose window is open, 0 when closed.</summary>
    public int LaphineUpgrade { get; set; }
    /// <summary>
    /// sd->itemid == state.laphine_*: the window was opened by using that item, so a successful synthesis or
    /// upgrade takes one of it. rathena compares sd->itemid when the request arrives; it is recorded at open here.
    /// </summary>
    public bool LaphineSynthesisFromItem { get; set; }
    public bool LaphineUpgradeFromItem { get; set; }
}
