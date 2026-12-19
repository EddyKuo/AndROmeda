// item_enchant.yml (ITEM_ENCHANT_DB): what the enchant window (script command item_enchant) may put into the free
// card slots of an item. Ported from rathena src/map/itemdb.cpp (commit 1c33058), GPL-3.0:
// ItemEnchantDatabase::parseMaterials 2202-2248, parseBodyNode 2250-2690; structs itemdb.hpp:3701-3752.
// rathena keeps the per-grade enchants and the slot maps in unordered_maps and picks with util::umap_random; here
// they are kept in file order so a seeded random picks reproducibly. Kept as rathena has it: EnchantgradeBonus reads
// the slot's Chance, not the bonus entry's (itemdb.cpp:2498). Left out: the invalidWarning messages.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_item_enchant_normal: the enchants one enchant grade may get (item id -> chance, file order).</summary>
public sealed class ItemEnchantNormal
{
    public int Enchantgrade { get; init; }
    public List<(int ItemId, int Chance)> Enchants { get; } = [];
}

/// <summary>s_item_enchant_perfect.</summary>
public sealed class ItemEnchantPerfect
{
    public int ItemId { get; init; }
    public int Zeny { get; set; }
    public Dictionary<int, int> Materials { get; } = new();
}

/// <summary>s_item_enchant_upgrade.</summary>
public sealed class ItemEnchantUpgrade
{
    public int EnchantItemId { get; init; }
    public int UpgradeItemId { get; set; }
    public int Zeny { get; set; }
    public Dictionary<int, int> Materials { get; } = new();
}

/// <summary>s_item_enchant_slot.</summary>
public sealed class ItemEnchantSlot
{
    public int Slot { get; init; }
    public int NormalZeny { get; set; }
    public Dictionary<int, int> NormalMaterials { get; } = new();
    /// <summary>Rate of 100000.</summary>
    public int NormalChance { get; set; } = 100000;
    /// <summary>enchantgradeChanceIncrease[0..MAX_ENCHANTGRADE].</summary>
    public int[] EnchantgradeChanceIncrease { get; } = new int[ItemEnchantDb.MaxEnchantgrade + 1];
    /// <summary>normal.enchants: enchant grade -> what it may get.</summary>
    public Dictionary<int, ItemEnchantNormal> Normal { get; } = new();
    /// <summary>perfect.enchants: enchant item id -> price.</summary>
    public Dictionary<int, ItemEnchantPerfect> Perfect { get; } = new();
    /// <summary>upgrade.enchants: current enchant item id -> its upgrade.</summary>
    public Dictionary<int, ItemEnchantUpgrade> Upgrades { get; } = new();
}

/// <summary>s_item_enchant: one entry, addressed by the client's lua index (Id).</summary>
public sealed class ItemEnchantEntry
{
    public long Id { get; init; }
    public List<int> TargetItemIds { get; } = [];
    public int MinimumRefine { get; set; }
    public int MinimumEnchantgrade { get; set; }
    public bool AllowRandomOptions { get; set; } = true;
    /// <summary>reset.chance, rate of 100000.</summary>
    public int ResetChance { get; set; }
    public int ResetZeny { get; set; }
    public Dictionary<int, int> ResetMaterials { get; } = new();
    public List<int> Order { get; } = [];
    public Dictionary<int, ItemEnchantSlot> Slots { get; } = new();
}

public sealed class ItemEnchantDb
{
    /// <summary>MAX_ENCHANTGRADE (mmo.hpp:135, ENCHANTGRADE_A in Renewal), MAX_REFINE (status.hpp:34), MAX_SLOTS (mmo.hpp:80).</summary>
    public const int MaxEnchantgrade = 4, MaxRefine = 20, MaxSlots = 4, MaxAmount = 30000, MaxZeny = int.MaxValue;

    private readonly Dictionary<long, ItemEnchantEntry> _entries = new();

    public static ItemEnchantDb Empty { get; } = new();

    public int Count => _entries.Count;
    public ItemEnchantEntry? Find(long id) => _entries.GetValueOrDefault(id);
    public bool Exists(long id) => _entries.ContainsKey(id);

    public static ItemEnchantDb Load(RathenaPaths paths, ItemDb items)
    {
        var db = new ItemEnchantDb();
        foreach (var n in Bodies(paths, "db/item_enchant.yml", "ITEM_ENCHANT_DB")) db.Add(n, items);
        return db;
    }

    private static int Rate(YamlMappingNode n, string key, int max) => Math.Clamp(Int(n, key), 0, max); // asUInt32Rate caps at max
    private static int Zeny(YamlMappingNode n, string key) => long.TryParse(Str(n, key), out var z) ? (int)Math.Clamp(z, 0, MaxZeny) : 0;

    private static IEnumerable<YamlMappingNode> Seq(YamlMappingNode n, string key) =>
        n.Children.TryGetValue(new YamlScalarNode(key), out var v) && v is YamlSequenceNode s ? s.Children.OfType<YamlMappingNode>() : [];

    /// <summary>ItemEnchantDatabase::parseMaterials; false on an unknown item.</summary>
    private static bool Materials(YamlMappingNode n, Dictionary<int, int> materials, ItemDb items)
    {
        foreach (var m in Seq(n, "Materials"))
        {
            if (Str(m, "Material") is not { } name || items.Get(name) is not { } item) return false;
            int amount;
            if (Has(m, "Amount")) amount = Math.Min(Int(m, "Amount"), MaxAmount);
            else amount = materials.TryGetValue(item.Id, out var old) ? old : 1;
            if (amount > 0) materials[item.Id] = amount;
            else materials.Remove(item.Id);
        }
        return true;
    }

    /// <summary>ItemEnchantDatabase::parseBodyNode; an invalid entry stops where rathena returns 0 (what was set stays).</summary>
    private void Add(YamlMappingNode n, ItemDb items)
    {
        if (!long.TryParse(Str(n, "Id"), out var id) || id < 0) return;
        var enchant = _entries.GetValueOrDefault(id);
        var exists = enchant is not null;
        if (!exists)
        {
            if (!Has(n, "TargetItems") || !Has(n, "Order") || !Has(n, "Slots")) return;
            enchant = new ItemEnchantEntry { Id = id };
        }
        // rathena puts the entry only at the end (this->put); an entry that fails half-way is not added.
        if (Parse(n, enchant!, exists, items) && !exists) _entries[id] = enchant!;
    }

    private static bool Parse(YamlMappingNode n, ItemEnchantEntry enchant, bool exists, ItemDb items)
    {
        if (Map(n, "TargetItems") is { } targets)
            foreach (var (k, v) in targets.Children)
            {
                if (items.Get(k.ToString()) is not { } item) return false;
                var enable = v is YamlScalarNode s && string.Equals(s.Value, "true", StringComparison.OrdinalIgnoreCase);
                if (enable) { if (!enchant.TargetItemIds.Contains(item.Id)) enchant.TargetItemIds.Add(item.Id); }
                else enchant.TargetItemIds.Remove(item.Id);
            }
        if (Has(n, "MinimumRefine")) enchant.MinimumRefine = Math.Min(Int(n, "MinimumRefine"), MaxRefine);
        else if (!exists) enchant.MinimumRefine = 0;
        if (Has(n, "MinimumEnchantgrade")) enchant.MinimumEnchantgrade = Math.Min(Int(n, "MinimumEnchantgrade"), MaxEnchantgrade);
        else if (!exists) enchant.MinimumEnchantgrade = 0;
        if (Has(n, "AllowRandomOptions")) enchant.AllowRandomOptions = Bool(n, "AllowRandomOptions");
        else if (!exists) enchant.AllowRandomOptions = true;

        if (Map(n, "Reset") is { } reset)
        {
            if (Has(reset, "Chance")) enchant.ResetChance = Rate(reset, "Chance", 100000);
            else if (!exists) enchant.ResetChance = 0;
            if (Has(reset, "Price")) enchant.ResetZeny = Zeny(reset, "Price");
            else if (!exists) enchant.ResetZeny = 0;
            if (!Materials(reset, enchant.ResetMaterials, items)) return false;
        }

        if (Has(n, "Order"))
        {
            enchant.Order.Clear();
            foreach (var o in Seq(n, "Order"))
            {
                var slot = Int(o, "Slot", -1);
                if (slot is < 0 or >= MaxSlots) return false;
                enchant.Order.Add(slot);
            }
        }

        foreach (var slotNode in Seq(n, "Slots"))
        {
            var slot = Int(slotNode, "Slot", -1);
            if (slot is < 0 or >= MaxSlots) return false;
            var es = enchant.Slots.GetValueOrDefault(slot);
            var slotExists = es is not null;
            es ??= new ItemEnchantSlot { Slot = slot };
            if (Has(slotNode, "Price")) es.NormalZeny = Zeny(slotNode, "Price");
            else if (!slotExists) es.NormalZeny = 0;
            if (!Materials(slotNode, es.NormalMaterials, items)) return false;
            if (Has(slotNode, "Chance")) es.NormalChance = Rate(slotNode, "Chance", 100000);
            else if (!slotExists) es.NormalChance = 100000;

            foreach (var gradeNode in Seq(slotNode, "EnchantgradeBonus"))
            {
                var grade = Int(gradeNode, "Enchantgrade", -1);
                if (grade is < 0 or > MaxEnchantgrade) return false;
                es.EnchantgradeChanceIncrease[grade] = Rate(slotNode, "Chance", 100000); // rathena reads slotNode here
            }

            foreach (var enchantNode in Seq(slotNode, "Enchants"))
            {
                var grade = Int(enchantNode, "Enchantgrade", -1);
                if (grade is < 0 or > MaxEnchantgrade) return false;
                var normal = es.Normal.GetValueOrDefault(grade);
                var normalExists = normal is not null;
                normal ??= new ItemEnchantNormal { Enchantgrade = grade };
                foreach (var itemNode in Seq(enchantNode, "Items"))
                {
                    if (Str(itemNode, "Item") is not { } name || items.Get(name) is not { } item) return false;
                    var at = normal.Enchants.FindIndex(e => e.ItemId == item.Id);
                    if (at < 0 && !Has(itemNode, "Chance")) return false;
                    var chance = Has(itemNode, "Chance") ? Rate(itemNode, "Chance", 100000) : normal.Enchants[at].Chance;
                    if (at < 0) normal.Enchants.Add((item.Id, chance));
                    else normal.Enchants[at] = (item.Id, chance);
                }
                if (!normalExists) es.Normal[grade] = normal;
            }

            foreach (var perfectNode in Seq(slotNode, "PerfectEnchants"))
            {
                if (Str(perfectNode, "Item") is not { } name || items.Get(name) is not { } item) return false;
                var pe = es.Perfect.GetValueOrDefault(item.Id);
                var peExists = pe is not null;
                pe ??= new ItemEnchantPerfect { ItemId = item.Id };
                if (Has(perfectNode, "Price")) pe.Zeny = Zeny(perfectNode, "Price");
                else if (!slotExists) pe.Zeny = 0;
                if (!Materials(perfectNode, pe.Materials, items)) return false;
                if (!peExists) es.Perfect[item.Id] = pe;
            }

            foreach (var upgradeNode in Seq(slotNode, "Upgrades"))
            {
                if (Str(upgradeNode, "Enchant") is not { } name || items.Get(name) is not { } item) return false;
                var up = es.Upgrades.GetValueOrDefault(item.Id);
                var upExists = up is not null;
                if (!upExists && !Has(upgradeNode, "Upgrade")) return false;
                up ??= new ItemEnchantUpgrade { EnchantItemId = item.Id };
                if (Str(upgradeNode, "Upgrade") is { } upName)
                {
                    if (items.Get(upName) is not { } upItem) return false;
                    up.UpgradeItemId = upItem.Id;
                }
                if (Has(upgradeNode, "Price")) up.Zeny = Zeny(upgradeNode, "Price");
                else if (!upExists) up.Zeny = 0;
                if (!Materials(upgradeNode, up.Materials, items)) return false;
                if (!upExists) es.Upgrades[item.Id] = up;
            }

            if (!slotExists) enchant.Slots[slot] = es;
        }
        return true;
    }
}
