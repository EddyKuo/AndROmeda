// enchantgrade.yml (ENCHANTGRADE_DB): chances, materials and the refine bonus of the enchant grade window.
// Ported from rathena src/map/status.cpp (commit 1c33058), GPL-3.0: EnchantgradeDatabase::parseBodyNode 590-958,
// findCurrentLevelInfo 960-985, loadingFinished 987-1003; structs status.hpp:179-218; ENCHANTGRADE_* mmo.hpp:124-135.
// Left out: the invalidWarning messages.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_enchantgradeoption: one material choice of a grade. Rates are of 10000.</summary>
public sealed class EnchantGradeOption
{
    public int Id { get; init; }
    public int Item { get; set; }
    public int Amount { get; set; } = 1;
    public int Zeny { get; set; }
    public int BreakingRate { get; set; }
    public int DowngradeAmount { get; set; }
}

/// <summary>s_enchantgradelevel: going from Grade to Grade + 1.</summary>
public sealed class EnchantGradeLevel
{
    public int Grade { get; init; }
    /// <summary>chances[refine], rate of 10000.</summary>
    public int[] Chances { get; } = new int[EnchantGradeDb.MaxRefine + 1];
    /// <summary>Refine ATK/MATK bonus in percent for items of the next grade (status_calc_pc_sub).</summary>
    public int Bonus { get; set; }
    public bool AnnounceSuccess { get; set; } = true;
    public bool AnnounceFail { get; set; }
    public int CatalystItem { get; set; }
    public int CatalystAmountPerStep { get; set; }
    public int CatalystMaximumSteps { get; set; }
    /// <summary>Rate of 10000 per step.</summary>
    public int CatalystChanceIncrease { get; set; }
    public SortedDictionary<int, EnchantGradeOption> Options { get; } = new();
}

public sealed class EnchantGradeDb
{
    /// <summary>MAX_ENCHANTGRADE (ENCHANTGRADE_A), MAX_REFINE, MAX_WEAPON_LEVEL / MAX_ARMOR_LEVEL (Renewal).</summary>
    public const int MaxEnchantgrade = 4, MaxRefine = 20, MaxWeaponLevel = 5, MaxArmorLevel = 2, MaxAmount = 30000;

    /// <summary>ENCHANTGRADE_* names (mmo.hpp:124-130).</summary>
    public static readonly IReadOnlyDictionary<string, int> GradeNames = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["None"] = 0, ["D"] = 1, ["C"] = 2, ["B"] = 3, ["A"] = 4,
    };

    /// <summary>item type -> level -> grade -> level info.</summary>
    private readonly Dictionary<ItemType, SortedDictionary<int, SortedDictionary<int, EnchantGradeLevel>>> _types = new();

    public static EnchantGradeDb Empty { get; } = new();

    public bool Supports(ItemType type) => _types.ContainsKey(type);

    /// <summary>The levels of an item type and weapon/armor level; null when the type or level is not listed.</summary>
    public SortedDictionary<int, EnchantGradeLevel>? Levels(ItemData data)
    {
        if (!_types.TryGetValue(data.Type, out var levels)) return null;
        var level = data.Type == ItemType.Weapon ? data.WeaponLevel : data.Type == ItemType.Armor ? data.ArmorLevel : 0;
        return levels.GetValueOrDefault(level);
    }

    /// <summary>The step from grade to grade + 1 (clif_parse_enchantgrade_add / _start); null when there is none.</summary>
    public EnchantGradeLevel? Next(ItemData data, int grade) => Levels(data)?.GetValueOrDefault(grade);

    /// <summary>findCurrentLevelInfo: the level info of the grade the item has (grade - 1); null for grade 0.</summary>
    public EnchantGradeLevel? Current(ItemData data, int grade) => grade > 0 ? Levels(data)?.GetValueOrDefault(grade - 1) : null;

    public static EnchantGradeDb Load(RathenaPaths paths, ItemDb items)
    {
        var db = new EnchantGradeDb();
        foreach (var n in Bodies(paths, "db/enchantgrade.yml", "ENCHANTGRADE_DB")) db.Add(n, items);
        db.LoadingFinished();
        return db;
    }

    private static IEnumerable<YamlMappingNode> Seq(YamlMappingNode n, string key) =>
        n.Children.TryGetValue(new YamlScalarNode(key), out var v) && v is YamlSequenceNode s ? s.Children.OfType<YamlMappingNode>() : [];

    /// <summary>EnchantgradeDatabase::parseBodyNode: changes are kept up to where an invalid node stops it.</summary>
    private void Add(YamlMappingNode n, ItemDb items)
    {
        if (!Has(n, "Type") || !Has(n, "Levels")) return;
        var typeName = Str(n, "Type");
        ItemType type;
        int maxLevel;
        if (string.Equals(typeName, "Weapon", StringComparison.OrdinalIgnoreCase)) { type = ItemType.Weapon; maxLevel = MaxWeaponLevel; }
        else if (string.Equals(typeName, "Armor", StringComparison.OrdinalIgnoreCase)) { type = ItemType.Armor; maxLevel = MaxArmorLevel; }
        else return; // unknown or unsupported item type
        var exists = _types.TryGetValue(type, out var levels);
        levels ??= new SortedDictionary<int, SortedDictionary<int, EnchantGradeLevel>>();
        Parse(n, levels, maxLevel, items);
        if (!exists) _types[type] = levels; // rathena puts it only after a full parse; a partial entry is kept (it was created)
    }

    private static void Parse(YamlMappingNode n, SortedDictionary<int, SortedDictionary<int, EnchantGradeLevel>> levels, int maxLevel, ItemDb items)
    {
        foreach (var levelNode in Seq(n, "Levels"))
        {
            if (!Has(levelNode, "Level") || !Has(levelNode, "Grades")) return;
            var level = Int(levelNode, "Level");
            if (level < 1 || level > maxLevel) return;
            if (!levels.TryGetValue(level, out var grades)) levels[level] = grades = new SortedDictionary<int, EnchantGradeLevel>();
            foreach (var gradeNode in Seq(levelNode, "Grades"))
            {
                if (Str(gradeNode, "Grade") is not { } gradeName || !GradeNames.TryGetValue(gradeName, out var gradeValue)) return;
                if (gradeValue >= MaxEnchantgrade) return;
                var grade = grades.GetValueOrDefault(gradeValue);
                var gradeExists = grade is not null;
                if (!gradeExists && (!Has(gradeNode, "Chances") || !Has(gradeNode, "Options"))) return;
                grade ??= new EnchantGradeLevel { Grade = gradeValue };
                foreach (var chanceNode in Seq(gradeNode, "Chances"))
                {
                    var refine = Int(chanceNode, "Refine", -1);
                    if (refine is < 0 or > MaxRefine) return;
                    grade.Chances[refine] = Math.Clamp(Int(chanceNode, "Chance"), 0, 10000);
                }
                if (Has(gradeNode, "Bonus")) grade.Bonus = Int(gradeNode, "Bonus");
                else if (!gradeExists) grade.Bonus = 0;
                if (Has(gradeNode, "AnnounceSuccess")) grade.AnnounceSuccess = Bool(gradeNode, "AnnounceSuccess");
                else if (!gradeExists) grade.AnnounceSuccess = true;
                if (Has(gradeNode, "AnnounceFail")) grade.AnnounceFail = Bool(gradeNode, "AnnounceFail");
                else if (!gradeExists) grade.AnnounceFail = false;
                if (Has(gradeNode, "Announce")) grade.AnnounceSuccess = grade.AnnounceFail = Bool(gradeNode, "Announce");
                if (Map(gradeNode, "Catalyst") is { } cat)
                {
                    if (Str(cat, "Item") is { } catName)
                    {
                        if (items.Get(catName) is not { } catItem) return;
                        grade.CatalystItem = catItem.Id;
                    }
                    else if (!gradeExists) grade.CatalystItem = 0;
                    if (Has(cat, "AmountPerStep")) grade.CatalystAmountPerStep = Int(cat, "AmountPerStep");
                    else if (!gradeExists) grade.CatalystAmountPerStep = 0;
                    if (Has(cat, "MaximumSteps")) grade.CatalystMaximumSteps = Int(cat, "MaximumSteps");
                    else if (!gradeExists) grade.CatalystMaximumSteps = 0;
                    if (Has(cat, "ChanceIncrease")) grade.CatalystChanceIncrease = Math.Clamp(Int(cat, "ChanceIncrease"), 0, 10000);
                    else if (!gradeExists) grade.CatalystChanceIncrease = 0;
                }
                foreach (var optionNode in Seq(gradeNode, "Options"))
                {
                    var optionIndex = Int(optionNode, "Option", -1);
                    if (optionIndex < 0) return;
                    var option = grade.Options.GetValueOrDefault(optionIndex);
                    var optionExists = option is not null;
                    option ??= new EnchantGradeOption { Id = optionIndex };
                    if (Has(optionNode, "Amount"))
                    {
                        var amount = Math.Min(Int(optionNode, "Amount"), MaxAmount);
                        if (amount == 0)
                        {
                            if (grade.Options.Remove(optionIndex)) continue;
                            return; // trying to remove an invalid option
                        }
                        option.Amount = amount;
                    }
                    else if (!optionExists) option.Amount = 1;
                    if (Str(optionNode, "Item") is { } itemName)
                    {
                        if (items.Get(itemName) is not { } item) return;
                        option.Item = item.Id;
                    }
                    else if (!optionExists) option.Item = 0;
                    if (Has(optionNode, "Zeny")) option.Zeny = Int(optionNode, "Zeny");
                    else if (!optionExists) option.Zeny = 0;
                    if (Has(optionNode, "BreakingRate")) option.BreakingRate = Math.Clamp(Int(optionNode, "BreakingRate"), 0, 10000);
                    else if (!optionExists) option.BreakingRate = 0;
                    if (Has(optionNode, "DowngradeAmount"))
                    {
                        var down = Int(optionNode, "DowngradeAmount");
                        if (down > MaxRefine) return;
                        option.DowngradeAmount = down;
                    }
                    else if (!optionExists) option.DowngradeAmount = 0;
                    if (!optionExists) grade.Options[optionIndex] = option;
                }
                if (!gradeExists) grades[gradeValue] = grade;
            }
        }
    }

    /// <summary>EnchantgradeDatabase::loadingFinished: a catalyst without an amount per step is no catalyst.</summary>
    private void LoadingFinished()
    {
        foreach (var levels in _types.Values)
            foreach (var grades in levels.Values)
                foreach (var g in grades.Values)
                    if (g.CatalystAmountPerStep == 0)
                    {
                        g.CatalystItem = 0;
                        g.CatalystChanceIncrease = 0;
                        g.CatalystMaximumSteps = 0;
                    }
    }
}
