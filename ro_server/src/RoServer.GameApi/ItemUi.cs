// ItemUi group (PRD §7 M5: enchant and reform, Laphine, roulette): the item windows rathena opens from scripts
// (item_enchant, enchantgradeui, item_reform, laphine_synthesis, laphine_upgrade, open_roulette) and what the
// windows do. One sub-interface per window family, each in its own ItemUi.*.cs file; RoServer.Core implements
// them (Core/Api/ItemUiApiService*.cs).
namespace RoServer.GameApi;

/// <summary>Item windows: enchant and enchant grade, reform, Laphine synthesis and upgrade, roulette, random options.</summary>
public interface IItemUiApi : IEnchantApi, IItemReformApi, ILaphineApi, IRouletteApi, IRandomOptionApi
{
}
