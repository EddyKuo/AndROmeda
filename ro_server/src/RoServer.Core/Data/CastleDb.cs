// db/castle_db.yml (with its Renewal and import files): the guild castles.
// Ported from rathena src/map/guild.cpp:271-476 CastleDatabase::parseBodyNode, 478-512 loadingFinished,
// 553-574 mapindex2gc / mapname2gc / find_by_clientid (commit 1c33058), GPL-3.0.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>mmo.hpp e_woe_type.</summary>
public enum WoeType { FirstEdition = 1, SecondEdition, ThirdEdition }

/// <summary>The static part of guild_castle (castle_db.yml).</summary>
public sealed record CastleInfo(int Id, string Map, string Name, string Event, WoeType Type, int ClientId,
    bool WarpEnabled, int WarpX, int WarpY, int WarpCost, int WarpCostSiege);

public sealed class CastleDb
{
    public const int MaxGuardians = 8;        // mmo.hpp MAX_GUARDIANS
    public const int NameLength = 24;         // NAME_LENGTH (castle_name)
    public const int NpcNameLength = 24 + 1;  // NPC_NAME_LENGTH + 1 (castle_event)

    private readonly SortedDictionary<int, CastleInfo> _castles = new();

    public static CastleDb Empty { get; } = new();

    public IEnumerable<CastleInfo> All => _castles.Values;

    public CastleInfo? Get(int id) => _castles.GetValueOrDefault(id);

    /// <summary>mapname2gc: the castle on this map (mapindex_getmapname drops a ".gat").</summary>
    public CastleInfo? ByMap(string map)
    {
        if (map.EndsWith(".gat", StringComparison.OrdinalIgnoreCase)) map = map[..^4];
        foreach (var c in _castles.Values)
            if (string.Equals(c.Map, map, StringComparison.Ordinal)) return c;
        return null;
    }

    /// <summary>find_by_clientid.</summary>
    public CastleInfo? ByClientId(int clientId) => _castles.Values.FirstOrDefault(c => c.ClientId == clientId);

    /// <param name="mapExists">mapindex_name2idx != 0; null accepts every map.</param>
    /// <param name="mapSize">map_getmapdata's xs / ys; null when the map is not loaded here (no bound check).</param>
    public static CastleDb Load(RathenaPaths paths, Func<string, bool>? mapExists = null, Action<string>? warn = null,
        Func<string, (int Xs, int Ys)?>? mapSize = null)
    {
        var db = new CastleDb();
        foreach (var n in Bodies(paths, "db/castle_db.yml", "CASTLE_DB"))
            db.Parse(n, mapExists, warn, mapSize);
        db.LoadingFinished(warn);
        return db;
    }

    /// <summary>Tests: castles without the files.</summary>
    public static CastleDb With(params CastleInfo[] castles)
    {
        var db = new CastleDb();
        foreach (var c in castles) db._castles[c.Id] = c;
        return db;
    }

    private void Parse(YamlMappingNode node, Func<string, bool>? mapExists, Action<string>? warn, Func<string, (int Xs, int Ys)?>? mapSize = null)
    {
        if (Str(node, "Id") is not { } idText || !int.TryParse(idText, out var id)) return;
        var exists = _castles.TryGetValue(id, out var gc);
        if (!exists && !(Has(node, "Map") && Has(node, "Name") && Has(node, "Npc"))) return;
        gc ??= new CastleInfo(id, "", "", "", WoeType.FirstEdition, 0, false, 0, 0, 100, 100000);
        if (Str(node, "Map") is { } map)
        {
            if (mapExists is not null && !mapExists(map))
            {
                warn?.Invoke($"castle_db: Map {map} doesn't exist, skipping.");
                return;
            }
            gc = gc with { Map = map };
        }
        if (Str(node, "Name") is { } name) gc = gc with { Name = name.Length < NameLength ? name : name[..(NameLength - 1)] }; // safestrncpy
        if (Str(node, "Npc") is { } npc)
        {
            if (npc.Length > NpcNameLength - 1)
            {
                warn?.Invoke($"castle_db: Npc name {npc} too long, skipping.");
                return;
            }
            gc = gc with { Event = npc };
        }
        if (Str(node, "Type") is { } type)
        {
            WoeType? t = type.ToUpperInvariant() switch // script_get_constant("WOE_" + type)
            {
                "FIRST_EDITION" => WoeType.FirstEdition,
                "SECOND_EDITION" => WoeType.SecondEdition,
                "THIRD_EDITION" => WoeType.ThirdEdition,
                _ => null,
            };
            if (t is null)
            {
                warn?.Invoke($"castle_db: Invalid WoE type {type}.");
                return;
            }
            gc = gc with { Type = t.Value };
        }
        if (Has(node, "ClientId")) gc = gc with { ClientId = Int(node, "ClientId") };
        if (Has(node, "WarpEnabled")) gc = gc with { WarpEnabled = Bool(node, "WarpEnabled") };
        if (Has(node, "WarpX"))
        {
            var x = Int(node, "WarpX");
            if (x == 0) { warn?.Invoke("castle_db: WarpX has to be greater than zero."); return; }
            // If the map is on another map-server, we cannot verify the bounds
            if (mapSize?.Invoke(gc.Map) is { } size && x >= size.Xs) { warn?.Invoke($"castle_db: WarpX has to be smaller than {size.Xs}."); return; }
            gc = gc with { WarpX = x };
        }
        if (Has(node, "WarpY"))
        {
            var y = Int(node, "WarpY");
            if (y == 0) { warn?.Invoke("castle_db: WarpY has to be greater than zero."); return; }
            if (mapSize?.Invoke(gc.Map) is { } size && y >= size.Ys) { warn?.Invoke($"castle_db: WarpY has to be smaller than {size.Ys}."); return; }
            gc = gc with { WarpY = y };
        }
        if (Has(node, "WarpCost")) gc = gc with { WarpCost = Int(node, "WarpCost") };
        if (Has(node, "WarpCostSiege")) gc = gc with { WarpCostSiege = Int(node, "WarpCostSiege") };
        _castles[id] = gc;
    }

    /// <summary>CastleDatabase::loadingFinished: warps need a ClientId, WarpX and WarpY.</summary>
    private void LoadingFinished(Action<string>? warn)
    {
        foreach (var c in _castles.Values.ToList())
        {
            if (c.ClientId != 0 && _castles.Values.Any(o => o.Id != c.Id && o.ClientId == c.ClientId))
                warn?.Invoke($"Castle ClientId {c.ClientId} is ambigous.");
            if (!c.WarpEnabled) continue;
            var reason = c.ClientId == 0 ? "no ClientId" : c.WarpX == 0 ? "no WarpX" : c.WarpY == 0 ? "no WarpY" : null;
            if (reason is null) continue;
            warn?.Invoke($"Warping to castle {c.Id} is enabled, but {reason} is set. Disabling...");
            _castles[c.Id] = c with { WarpEnabled = false };
        }
    }
}
