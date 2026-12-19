// db/refine.yml (+ re/ and import/). Ported from rathena src/map/status.cpp
// RefineDatabase::parseBodyNode 133-260 and findCurrentLevelInfo 457-463
// (commit 1c33058), GPL-3.0. Bonus and RandomBonus feed the status calculation;
// BlacksmithBlessingAmount, Broadcast* and Chances (parseBodyNode 225-391) feed
// refining (Items/Refine.cs, findLevelInfo 415-455).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Data;

public sealed record RefineLevelInfo(int Bonus, int RandomBonus);

/// <summary>rathena e_refine_cost_type (status.hpp:79-84).</summary>
public enum RefineCostType { Normal = 0, HD = 1, Enriched = 2 }

/// <summary>s_refine_cost: Rate and BreakingRate out of 10000; Material is an AegisName ("" for none).</summary>
public sealed record RefineCost(RefineCostType Type, int Rate, int Price, string Material, int BreakingRate, int DowngradeAmount);

/// <summary>The refining part of s_refine_level_info for one refine level.</summary>
public sealed record RefineChances(int BlessingAmount, bool BroadcastSuccess, bool BroadcastFailure, IReadOnlyList<RefineCost> Costs);

public sealed class RefineDb
{
    // (group, item level, refine level - 1) -> info
    private readonly Dictionary<(string Group, int Level, int Refine), RefineLevelInfo> _info = new();
    private readonly Dictionary<(string Group, int Level, int Refine), RefineChances> _chances = new();

    /// <summary>status.hpp MAX_REFINE (RENEWAL).</summary>

    public static RefineDb Load(RathenaPaths paths)
    {
        var db = new RefineDb();
        foreach (var node in Bodies(paths, "db/refine.yml", "REFINE_DB"))
        {
            if (Str(node, "Group") is not { } group) continue;
            if (!node.Children.TryGetValue(new YamlScalarNode("Levels"), out var lv) || lv is not YamlSequenceNode levels) continue;
            foreach (var level in levels.Children.OfType<YamlMappingNode>())
            {
                var l = Int(level, "Level");
                if (!level.Children.TryGetValue(new YamlScalarNode("RefineLevels"), out var rl) || rl is not YamlSequenceNode refines) continue;
                foreach (var r in refines.Children.OfType<YamlMappingNode>())
                {
                    var key = (group, l, Int(r, "Level") - 1);
                    var old = db._info.GetValueOrDefault(key);
                    db._info[key] = new RefineLevelInfo(
                        Has(r, "Bonus") ? Int(r, "Bonus") : old?.Bonus ?? 0,
                        Has(r, "RandomBonus") ? Int(r, "RandomBonus") : old?.RandomBonus ?? 0);
                    var oldChances = db._chances.GetValueOrDefault(key);
                    var costs = (oldChances?.Costs ?? []).ToDictionary(c => c.Type);
                    if (r.Children.TryGetValue(new YamlScalarNode("Chances"), out var ch) && ch is YamlSequenceNode chances)
                        foreach (var c in chances.Children.OfType<YamlMappingNode>())
                        {
                            if (!Enum.TryParse<RefineCostType>(Str(c, "Type"), true, out var type)) continue;
                            var oc = costs.GetValueOrDefault(type);
                            costs[type] = new RefineCost(type,
                                Int(c, "Rate", oc?.Rate ?? 0), Int(c, "Price", oc?.Price ?? 0), Str(c, "Material") ?? oc?.Material ?? "",
                                Int(c, "BreakingRate", oc?.BreakingRate ?? 0), Int(c, "DowngradeAmount", oc?.DowngradeAmount ?? 0));
                        }
                    db._chances[key] = new RefineChances(
                        Int(r, "BlacksmithBlessingAmount", oldChances?.BlessingAmount ?? 0),
                        Bool(r, "BroadcastSuccess", oldChances?.BroadcastSuccess ?? false),
                        Bool(r, "BroadcastFailure", oldChances?.BroadcastFailure ?? false),
                        costs.Values.OrderBy(c => c.Type).ToList());
                }
            }
        }
        return db;
    }

    /// <summary>findCurrentLevelInfo: the info for the item's current refine, or null at +0.</summary>
    public RefineLevelInfo? Current(ItemData item, int refine)
    {
        if (refine <= 0) return null;
        var (group, level) = item.Type switch
        {
            ItemType.Weapon => ("Weapon", item.WeaponLevel),
            ItemType.Armor => ("Armor", item.ArmorLevel),
            ItemType.ShadowGear => ((item.Locations & EquipPos.ShadowWeapon) != 0 ? "Shadow_Weapon" : "Shadow_Armor", 1),
            _ => ("", 0),
        };
        return _info.GetValueOrDefault((group, level, refine - 1));
    }

    /// <summary>
    /// findLevelInfo (status.cpp:415-455): what refining the item from its current refine to the next costs; null when the
    /// item cannot be refined (not Refineable, at MAX_REFINE, or no entry).
    /// </summary>
    public RefineChances? Next(ItemData item, int refine)
    {
        if (!item.Refineable || refine >= MaxRefine) return null;
        var (group, level) = Group(item);
        return _chances.GetValueOrDefault((group, level, refine));
    }

    private static (string Group, int Level) Group(ItemData item) => item.Type switch
    {
        ItemType.Weapon => ("Weapon", item.WeaponLevel),
        ItemType.Armor => ("Armor", item.ArmorLevel),
        ItemType.ShadowGear => ((item.Locations & EquipPos.ShadowWeapon) != 0 ? "Shadow_Weapon" : "Shadow_Armor", 1),
        _ => ("", 0),
    };
}
