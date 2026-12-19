// The enchant window and enchant grade window state (rathena map_session_data::state.item_enchant_index,
// state.enchantgrade_open; pc.cpp:6963-6966 clears both on pc_setpos).
namespace RoServer.Core.Items;

public sealed partial class ItemUiState
{
    /// <summary>state.item_enchant_index: the item_enchant.yml id of the open enchant window, 0 when closed.</summary>
    public long ItemEnchantIndex { get; set; }

    /// <summary>state.enchantgrade_open.</summary>
    public bool EnchantGradeOpen { get; set; }
}
