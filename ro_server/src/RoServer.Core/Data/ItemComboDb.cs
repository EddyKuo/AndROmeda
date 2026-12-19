// item_combos.yml: sets of items whose script runs while all of them are worn (cards count inside their equipment).
// Ported from rathena src/map/itemdb.cpp:3796-3804 (ComboDatabase::find_combo_id), 3811-3931 (parseBodyNode) and
// 3933-3945 (loadingFinished) (commit 1c33058),
// GPL-3.0; format in upstream/rathena/db/re/item_combos.yml.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>struct s_item_combo: the sorted item ids, the script and the id (combo_num order).</summary>
public sealed class ItemCombo
{
    public required int Id { get; init; }
    public required int[] NameIds { get; init; }
    public string? Script { get; internal set; }
    /// <summary>The script as an item, for the item script runner (run_script(combo->bonus, 0, sd->id, 0)).</summary>
    public ItemData? ScriptItem { get; internal set; }
}

public sealed class ItemComboDb
{
    public static readonly ItemComboDb Empty = new();

    private readonly SortedDictionary<int, ItemCombo> _byId = new();
    private readonly Dictionary<int, List<ItemCombo>> _byItem = new();
    private int _comboNum;

    public int Count => _byId.Count;
    public ItemCombo? Get(int id) => _byId.GetValueOrDefault(id);
    public IEnumerable<ItemCombo> All => _byId.Values;

    /// <summary>item_data::combos: the combos the item is part of, in combo id order (loadingFinished).</summary>
    public IReadOnlyList<ItemCombo> Of(int itemId) => _byItem.TryGetValue(itemId, out var l) ? l : [];

    public static ItemComboDb Load(RathenaPaths paths, ItemDb items)
    {
        var db = new ItemComboDb();
        foreach (var node in Bodies(paths, "db/item_combos.yml", "COMBO_DB"))
            db.Parse(node, items);
        // ComboDatabase::loadingFinished: every item refers to the combos it is in
        foreach (var combo in db._byId.Values)
            foreach (var id in combo.NameIds)
                if (items.Get(id) is not null)
                {
                    if (!db._byItem.TryGetValue(id, out var l)) db._byItem[id] = l = [];
                    l.Add(combo);
                }
        return db;
    }

    // Ported from rathena src/map/itemdb.cpp:3811-3931 (ComboDatabase::parseBodyNode) (commit 1c33058), GPL-3.0
    private void Parse(YamlMappingNode node, ItemDb items)
    {
        if (!node.Children.TryGetValue(new YamlScalarNode("Combos"), out var combosNode) || combosNode is not YamlSequenceNode combos) return;
        var itemsList = new List<int[]>();
        foreach (var comboIt in combos.Children.OfType<YamlMappingNode>())
        {
            if (!comboIt.Children.TryGetValue(new YamlScalarNode("Combo"), out var comboNode) || comboNode is not YamlSequenceNode seq)
                return; // "Combo should be a sequence."
            var ids = new List<int>();
            foreach (var it in seq.Children)
            {
                if (items.Get(it.ToString()) is not { } item) return; // "Invalid item %s, skipping."
                ids.Add(item.Id);
            }
            if (ids.Count < 2) return; // empty, or "Not enough item to make a combo (need at least 2)."
            ids.Sort();
            itemsList.Add([.. ids]);
        }
        if (itemsList.Count == 0) return;
        if (Bool(node, "Clear"))
        {
            foreach (var ids in itemsList)
            {
                var id = FindId(ids);
                if (id == 0) return; // "Unable to clear the combo."
                Erase(id);
            }
            return;
        }
        var script = Str(node, "Script");
        var hasScript = Has(node, "Script");
        foreach (var ids in itemsList)
        {
            var id = FindId(ids);
            if (_byId.GetValueOrDefault(id) is not { } combo)
            {
                combo = new ItemCombo { Id = ++_comboNum, NameIds = ids };
                _byId[combo.Id] = combo;
            }
            if (hasScript)
            {
                combo.Script = script;
                combo.ScriptItem = new ItemData { Id = 0, AegisName = "", Name = $"combo {combo.Id}", Script = script };
            }
        }
    }

    /// <summary>ComboDatabase::find_combo_id: the combo with exactly these (sorted) items, 0 when none.</summary>
    private int FindId(int[] ids)
    {
        foreach (var c in _byId.Values)
            if (c.NameIds.AsSpan().SequenceEqual(ids)) return c.Id;
        return 0;
    }

    private void Erase(int id) => _byId.Remove(id);
}
