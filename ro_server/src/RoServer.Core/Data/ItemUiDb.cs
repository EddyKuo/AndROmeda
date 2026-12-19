// The databases behind the item windows of M5 (PRD §7 M5: enchant and reform, Laphine, roulette), loaded together
// so GameData gets one field: item_enchant.yml, enchantgrade.yml, item_reform.yml, laphine_synthesis.yml,
// laphine_upgrade.yml, the roulette table and the random option databases they share.
namespace RoServer.Core.Data;

public sealed class ItemUiDb
{
    public static ItemUiDb Empty { get; } = new();

    /// <summary>item_randomopt_db.yml and item_randomopt_group.yml (RandomOptionDb.cs).</summary>
    public RandomOptionDb RandomOptions { get; init; } = RandomOptionDb.Empty;
    /// <summary>item_enchant.yml (ItemEnchantDb.cs).</summary>
    public ItemEnchantDb Enchants { get; init; } = ItemEnchantDb.Empty;
    /// <summary>enchantgrade.yml (EnchantGradeDb.cs).</summary>
    public EnchantGradeDb EnchantGrades { get; init; } = EnchantGradeDb.Empty;
    /// <summary>item_reform.yml (ItemReformDb.cs).</summary>
    public ItemReformDb Reforms { get; init; } = ItemReformDb.Empty;
    /// <summary>laphine_synthesis.yml and laphine_upgrade.yml (LaphineDb.cs).</summary>
    public LaphineDb Laphine { get; init; } = LaphineDb.Empty;
    /// <summary>The roulette rewards (RouletteDb.cs).</summary>
    public RouletteDb Roulette { get; init; } = RouletteDb.Empty;

    /// <summary>options and groups: GameData's random option and item group databases (loaded here when not given).</summary>
    public static ItemUiDb Load(RathenaPaths paths, ItemDb items, RandomOptionDb? options = null, ItemGroupDb? groups = null)
    {
        options ??= RandomOptionDb.Load(paths);
        groups ??= ItemGroupDb.Load(paths, items, options);
        return new ItemUiDb
        {
            RandomOptions = options,
            Enchants = ItemEnchantDb.Load(paths, items),
            EnchantGrades = EnchantGradeDb.Load(paths, items),
            Reforms = ItemReformDb.Load(paths, items, options),
            Laphine = LaphineDb.Load(paths, items, options, groups),
            Roulette = RouletteDb.Load(paths, items),
        };
    }
}
