// db/create_arrow_db.yml (with its import file): what Arrow Crafting (AC_MAKINGARROW) makes from each source item.
// Ported from rathena src/map/skill.cpp SkillArrowDatabase::parseBodyNode (15974-16035) and skill.hpp s_skill_arrow_db
// (commit 1c33058), GPL-3.0.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

public sealed class CreateArrowDb
{
    private const int MaxAmount = 30000; // MAX_AMOUNT (mmo.hpp)

    public sealed class Entry
    {
        public int NameId { get; init; }
        /// <summary>created: the item made and how many, in the order read.</summary>
        public List<(int NameId, int Amount)> Created { get; } = [];
    }

    private readonly Dictionary<int, Entry> _db = new();
    private readonly List<int> _order = [];

    public static CreateArrowDb Empty { get; } = new();

    public int Count => _order.Count;
    public Entry? Get(int nameId) => _db.GetValueOrDefault(nameId);
    public IEnumerable<Entry> All => _order.Select(id => _db[id]);

    public static CreateArrowDb Load(RathenaPaths paths, ItemDb items, Action<string>? warn = null)
    {
        var db = new CreateArrowDb();
        foreach (var n in Bodies(paths, "db/create_arrow_db.yml", "CREATE_ARROW_DB"))
            db.Parse(n, items, warn);
        return db;
    }

    private void Parse(YamlMappingNode node, ItemDb items, Action<string>? warn)
    {
        if (Str(node, "Source") is not { } sourceName) return;
        if (items.Get(sourceName) is not { } source)
        {
            warn?.Invoke($"create_arrow_db: Item {sourceName} does not exist.");
            return;
        }
        var exists = _db.TryGetValue(source.Id, out var arrow);
        arrow ??= new Entry { NameId = source.Id };
        if (node.Children.TryGetValue(new YamlScalarNode("Make"), out var make) && make is YamlSequenceNode seq)
            foreach (var it in seq.Children.OfType<YamlMappingNode>())
            {
                if (Str(it, "Item") is not { } itemName) return;
                if (items.Get(itemName) is not { } made)
                {
                    warn?.Invoke($"create_arrow_db: Item {itemName} does not exist.");
                    return;
                }
                var amount = Int(it, "Amount");
                var idx = arrow.Created.FindIndex(c => c.NameId == made.Id);
                if (amount == 0)
                {
                    if (idx >= 0) arrow.Created.RemoveAt(idx);
                    continue;
                }
                if (amount > MaxAmount) continue;
                if (idx >= 0) arrow.Created[idx] = (made.Id, amount);
                else arrow.Created.Add((made.Id, amount));
            }
        if (!exists)
        {
            _db[source.Id] = arrow;
            _order.Add(source.Id);
        }
    }
}
