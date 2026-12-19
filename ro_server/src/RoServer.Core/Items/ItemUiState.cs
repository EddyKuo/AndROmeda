// Per-player state of the item windows (rathena map_session_data::state.item_enchant_index, enchantgrade_open,
// laphine_synthesis, laphine_upgrade, roulette_open, and sd->roulette). Kept beside the Player like StorageState so
// Units/Player.cs does not grow; each window adds its fields in its own partial file (ItemUiState.*.cs).
using System.Runtime.CompilerServices;
using RoServer.Core.Units;

namespace RoServer.Core.Items;

public sealed partial class ItemUiState
{
    private static readonly ConditionalWeakTable<Player, ItemUiState> States = new();

    public static ItemUiState Of(Player p) => States.GetValue(p, _ => new ItemUiState());

    /// <summary>
    /// pc_setpos closes every item window (upstream/rathena/src/map/pc.cpp:6959-6964, commit 1c33058, GPL-3.0):
    /// laphine_synthesis, laphine_upgrade, roulette_open, enchantgrade_open, item_reform, item_enchant_index.
    /// </summary>
    public static void CloseAll(Player p)
    {
        if (!States.TryGetValue(p, out var s)) return;
        s.LaphineSynthesis = 0;
        s.LaphineUpgrade = 0;
        s.LaphineSynthesisFromItem = false;
        s.LaphineUpgradeFromItem = false;
        s.RouletteOpen = false;
        s.EnchantGradeOpen = false;
        s.ItemReform = 0;
        s.ItemReformFromIndex = -1;
        s.ItemEnchantIndex = 0;
    }
}
