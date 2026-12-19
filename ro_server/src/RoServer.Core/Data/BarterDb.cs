// npc/barters.yml (BARTER_DB) and its imports: the barter shops, what each sells and what each item takes.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:393-743 BarterDatabase::getDefaultLocation / parseBodyNode, 745-803 loadingFinished (the feature
//    checks and which barters need the extended window; the NPCs themselves are made by Economy/NpcBarter.cs)
//  - src/map/npc.hpp:83-111 s_npc_barter_requirement, s_npc_barter_item, s_npc_barter
//  - src/common/mmo.hpp:81-82, 117-118 MAX_AMOUNT, MAX_ZENY, MAX_BARTER_REQUIREMENTS; src/map/status.hpp:34 MAX_REFINE (Renewal)
//
// rathena reads npc/barters.yml, which imports npc/re/merchants/barters.yml (Mode: Renewal; it imports one file per
// shop group under npc/re/merchants/barters/) and npc/custom/barters.yml. There is no db/re/barters.yml.
//
// Differences on purpose:
// - Map is looked up in the map cache (rathena: map_index, then "not on this map-server" is skipped silently); an
//   unknown map is a warning and the entry is skipped, as rathena does for a map missing from map_index.
// - Sprite is an NPC sprite constant from npc.hpp enum e_job_types, with or without "JT_" (rathena: script_get_constant
//   then npcdb_checkid); Direction is DIR_<name> of enum directions.
// - The definitions here never change after loading; the live stock is kept on each barter NPC (Units/Npc.cs), so one
//   GameData can serve several worlds (tests).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Data;

/// <summary>s_npc_barter_requirement: one item a barter item takes. Refine -1 takes any refine level.</summary>
public sealed class BarterRequirement
{
    public int Index { get; init; }
    public int ItemId { get; set; }
    public int Amount { get; set; } = 1;
    public int Refine { get; set; } = -1;
}

/// <summary>s_npc_barter_item: one item a barter shop sells. Stock is the stock from the file (0 when not limited).</summary>
public sealed class BarterItem
{
    public int Index { get; init; }
    public int ItemId { get; set; }
    public bool StockLimited { get; set; }
    public uint Stock { get; set; }
    public uint Price { get; set; }
    public int Refine { get; set; }
    /// <summary>The required items by their Index (std::map order).</summary>
    public SortedDictionary<int, BarterRequirement> Requirements { get; } = [];
}

/// <summary>s_npc_barter: one barter shop. Map null: a floating NPC (opened with callshop).</summary>
public sealed class Barter
{
    public required string Name { get; init; }
    public string? Map { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Dir { get; set; }
    public int Sprite { get; set; } = BarterDb.FakeNpc;
    /// <summary>The items by their Index (std::map order, the order the window lists them).</summary>
    public SortedDictionary<int, BarterItem> Items { get; } = [];
    /// <summary>loadingFinished: zeny, refine, no or several requirements need the extended window.</summary>
    public bool Extended { get; set; }
}

public sealed class BarterDb
{
    public static BarterDb Empty { get; } = new();

    /// <summary>JT_FAKENPC (npc.hpp:1584).</summary>
    public const int FakeNpc = -1;
    /// <summary>MAX_BARTER_REQUIREMENTS (mmo.hpp:117-118).</summary>
    public const int MaxRequirements = 6;
    /// <summary>MAX_REFINE (status.hpp:34, Renewal).</summary>
    private const int MaxAmount = 30000; // MAX_AMOUNT
    private const uint MaxZeny = int.MaxValue; // MAX_ZENY

    /// <summary>enum directions (map.hpp): DIR_NORTH 0 ... DIR_NORTHEAST 7, DIR_MAX 8.</summary>
    private static readonly Dictionary<string, int> Directions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["North"] = 0, ["NorthWest"] = 1, ["West"] = 2, ["SouthWest"] = 3, ["South"] = 4, ["SouthEast"] = 5, ["East"] = 6,
        ["NorthEast"] = 7, ["Center"] = -1, ["Max"] = 8,
    };

    private readonly Dictionary<string, Barter> _barters = new(StringComparer.Ordinal);
    private readonly List<Barter> _order = [];

    /// <summary>barter_db.find(name).</summary>
    public Barter? Find(string name) => _barters.GetValueOrDefault(name);

    /// <summary>Every barter that passed loadingFinished, in the order they were first read.</summary>
    public IReadOnlyList<Barter> All => _order;

    public int Count => _order.Count;

    /// <summary>
    /// BarterDatabase::load: every entry of npc/barters.yml and its imports, then loadingFinished's checks. featureBarter /
    /// featureExtended are battle_config feature.barter / feature.barter_extended; mapSize gives the size of a known map.
    /// </summary>
    public static BarterDb Load(RathenaPaths paths, ItemDb items, Func<string, (int Width, int Height)?> mapSize,
        bool featureBarter, bool featureExtended, Action<string>? log = null)
    {
        var sprites = MobAvailDb.NpcSprites(paths);
        return Load(Bodies(paths, "npc/barters.yml", "BARTER_DB"), items, mapSize, sprites, featureBarter, featureExtended, log);
    }

    /// <summary>The same for entries already read (tests).</summary>
    public static BarterDb Load(IEnumerable<YamlMappingNode> entries, ItemDb items, Func<string, (int Width, int Height)?> mapSize,
        IReadOnlyDictionary<string, long> sprites, bool featureBarter, bool featureExtended, Action<string>? log = null)
    {
        var db = new BarterDb();
        var warn = log ?? (_ => { });
        foreach (var node in entries) db.ParseBodyNode(node, items, mapSize, sprites, warn);
        db.LoadingFinished(featureBarter, featureExtended, warn);
        return db;
    }

    /// <summary>BarterDatabase::parseBodyNode: false (0) stops the entry; what was set before stays.</summary>
    private bool ParseBodyNode(YamlMappingNode node, ItemDb items, Func<string, (int Width, int Height)?> mapSize,
        IReadOnlyDictionary<string, long> sprites, Action<string> warn)
    {
        if (Str(node, "Name") is not { } npcname) return false;
        var barter = Find(npcname);
        var exists = barter is not null;
        barter ??= new Barter { Name = npcname };

        (int Width, int Height)? size = null;
        if (Has(node, "Map"))
        {
            var map = Str(node, "Map") ?? "";
            size = mapSize(map);
            if (size is null)
            {
                warn($"barter_parseBodyNode: Unknown mapname {map}, skipping.");
                return false;
            }
            barter.Map = map;
        }
        else if (barter.Map is not null) size = mapSize(barter.Map);

        if (Has(node, "X"))
        {
            if (!ushort.TryParse(Str(node, "X"), out var x)) return false;
            if (size is null)
            {
                warn("barter_parseBodyNode: Barter NPC is not on a map. Ignoring X coordinate...");
                x = 0;
            }
            else if (x >= size.Value.Width)
            {
                warn($"barter_parseBodyNode: X coordinate {x} is out of bound {size.Value.Width}...");
                return false;
            }
            barter.X = x;
        }
        if (Has(node, "Y"))
        {
            if (!ushort.TryParse(Str(node, "Y"), out var y)) return false;
            if (size is null)
            {
                warn("barter_parseBodyNode: Barter NPC is not on a map. Ignoring Y coordinate...");
                y = 0;
            }
            else if (y >= size.Value.Height)
            {
                warn($"barter_parseBodyNode: Y coordinate {y} is out of bound {size.Value.Height}...");
                return false;
            }
            barter.Y = y;
        }
        if (Has(node, "Direction"))
        {
            var name = Str(node, "Direction") ?? "";
            if (!Directions.TryGetValue(name, out var dir))
            {
                warn($"barter_parseBodyNode: Unknown direction {name}, skipping.");
                return false;
            }
            if (dir is < 0 or >= 8)
            {
                warn($"barter_parseBodyNode: Invalid direction {name}, defaulting to North.");
                dir = 0;
            }
            barter.Dir = dir;
        }
        if (Has(node, "Sprite"))
        {
            var name = Str(node, "Sprite") ?? "";
            if (!sprites.TryGetValue(name, out var sprite) && !sprites.TryGetValue("JT_" + name, out sprite))
            {
                warn($"barter_parseBodyNode: Unknown sprite name {name}, skipping.");
                return false;
            }
            barter.Sprite = (int)sprite;
        }

        if (node.Children.TryGetValue(new YamlScalarNode("Items"), out var itemsNode) && itemsNode is YamlSequenceNode list)
            foreach (var itemNode in list.Children.OfType<YamlMappingNode>())
                if (!ParseItem(barter, itemNode, items, warn)) return false;

        if (!exists)
        {
            _barters[npcname] = barter;
            _order.Add(barter);
        }
        return true;
    }

    private static bool ParseItem(Barter barter, YamlMappingNode itemNode, ItemDb items, Action<string> warn)
    {
        if (!ushort.TryParse(Str(itemNode, "Index"), out var index)) return false;
        var itemExists = barter.Items.TryGetValue(index, out var item);
        if (!itemExists)
        {
            if (!Has(itemNode, "Item")) return false;
            item = new BarterItem { Index = index };
        }
        if (Has(itemNode, "Item"))
        {
            var aegis = Str(itemNode, "Item") ?? "";
            if (items.Get(aegis) is not { } id)
            {
                warn($"barter_parseBodyNode: Unknown item {aegis}.");
                return false;
            }
            item!.ItemId = id.Id;
        }
        if (Has(itemNode, "Stock"))
        {
            if (!uint.TryParse(Str(itemNode, "Stock"), out var stock)) return false;
            item!.Stock = stock;
            item.StockLimited = stock > 0;
        }
        if (Has(itemNode, "Zeny"))
        {
            if (!uint.TryParse(Str(itemNode, "Zeny"), out var zeny)) return false;
            if (zeny > MaxZeny)
            {
                warn($"barter_parseBodyNode: Zeny price {zeny} is above MAX_ZENY ({MaxZeny}), capping...");
                zeny = MaxZeny;
            }
            item!.Price = zeny;
        }
        if (Has(itemNode, "Refine"))
        {
            if (items.Get(item!.ItemId) is { Refineable: false } data)
            {
                warn($"barter_parseBodyNode: Item {data.Name} is not refineable.");
                return false;
            }
            if (!short.TryParse(Str(itemNode, "Refine"), out var refine)) return false;
            if (refine > MaxRefine)
            {
                warn($"barter_parseBodyNode: Refine {refine} is too high, capping to {MaxRefine}.");
                refine = MaxRefine;
            }
            item.Refine = (sbyte)refine;
        }
        if (itemNode.Children.TryGetValue(new YamlScalarNode("RequiredItems"), out var reqs) && reqs is YamlSequenceNode reqList)
            foreach (var reqNode in reqList.Children.OfType<YamlMappingNode>())
                if (!ParseRequirement(item!, reqNode, items, warn)) return false;
        if (!itemExists) barter.Items[index] = item!;
        return true;
    }

    private static bool ParseRequirement(BarterItem item, YamlMappingNode node, ItemDb items, Action<string> warn)
    {
        if (!ushort.TryParse(Str(node, "Index"), out var index)) return false;
        if (item.Requirements.Count >= MaxRequirements)
        {
            warn($"barter_parseBodyNode: Failed at Index {index}. Too many requirements, Barters support up to {MaxRequirements}.");
            return false;
        }
        var exists = item.Requirements.TryGetValue(index, out var req);
        if (!exists)
        {
            if (!Has(node, "Item")) return false;
            req = new BarterRequirement { Index = index };
        }
        if (Has(node, "Item"))
        {
            var aegis = Str(node, "Item") ?? "";
            if (items.Get(aegis) is not { } id)
            {
                warn($"barter_parseBodyNode: Unknown required item {aegis}.");
                return false;
            }
            req!.ItemId = id.Id;
        }
        if (Has(node, "Amount"))
        {
            if (!ushort.TryParse(Str(node, "Amount"), out var amount)) return false;
            if (amount > MaxAmount)
            {
                warn($"barter_parseBodyNode: Amount {amount} is too high, capping to {MaxAmount}...");
                amount = MaxAmount;
            }
            req!.Amount = amount;
        }
        if (Has(node, "Refine"))
        {
            if (items.Get(req!.ItemId) is { Refineable: false } data)
            {
                warn($"barter_parseBodyNode: Item {data.Name} is not refineable.");
                return false;
            }
            if (!short.TryParse(Str(node, "Refine"), out var refine)) return false;
            if (refine > MaxRefine)
            {
                warn($"barter_parseBodyNode: Refine {refine} is too high, capping to {MaxRefine}.");
                refine = MaxRefine;
            }
            req.Refine = (sbyte)refine;
        }
        if (!exists) item.Requirements[index] = req!;
        return true;
    }

    /// <summary>
    /// BarterDatabase::loadingFinished without making the NPCs: nothing when both features are off; a barter that
    /// needs the extended window is dropped when only the normal one is on.
    /// </summary>
    private void LoadingFinished(bool featureBarter, bool featureExtended, Action<string> warn)
    {
        if (_order.Count == 0) return;
        if (!featureBarter && !featureExtended)
        {
            warn("Barter system is not enabled.");
            _barters.Clear();
            _order.Clear();
            return;
        }
        foreach (var barter in _order.ToList())
        {
            barter.Extended = NeedsExtended(barter);
            if (barter.Extended && !featureExtended)
            {
                warn($"Barter {barter.Name} uses extended mechanics but this is not enabled.");
                _barters.Remove(barter.Name);
                _order.Remove(barter);
            }
        }
    }

    /// <summary>
    /// Normal barters cannot take zeny or sell refined items, take exactly one item each, and cannot ask for a refine
    /// level (npc.cpp:757-796).
    /// </summary>
    internal static bool NeedsExtended(Barter barter) => barter.Items.Values.Any(i =>
        i.Price > 0 || i.Refine > 0 || i.Requirements.Count != 1 || i.Requirements.Values.Any(r => r.Refine >= 0));
}
