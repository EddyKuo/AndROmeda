// db/re/produce_db.txt (and db/import/produce_db.txt): what Pharmacy, forging, ore refining, cooking and the like can
// make. Ported from rathena src/map/skill.cpp skill_parse_row_producedb 15930-15968 and the sv_readdb call 16272
// (commit 1c33058), GPL-3.0; struct s_skill_produce_db skill.hpp:465-473 (MAX_SKILL_PRODUCE_DB 300,
// MAX_PRODUCE_RESOURCE 12).
namespace RoServer.Core.Data;

/// <summary>s_skill_produce_db: one recipe.</summary>
public sealed class ProduceEntry
{
    public int Id { get; init; }
    public int NameId { get; init; }
    /// <summary>itemlv: 1-3 weapon level, 11-20 cooking, 21+ the produce group (Pharmacy 22, ores 21 ...).</summary>
    public int ItemLv { get; init; }
    public int ReqSkill { get; init; }
    public int ReqSkillLv { get; init; }
    public IReadOnlyList<(int Id, int Amount)> Materials { get; init; } = [];
}

public sealed class ProduceDb
{
    public const int MaxEntries = 300, MaxResource = 12;
    private readonly ProduceEntry?[] _rows = new ProduceEntry?[MaxEntries];

    public static ProduceDb Empty { get; } = new();

    /// <summary>skill_produce_db[] in id order (empty slots skipped).</summary>
    public IEnumerable<ProduceEntry> All => _rows.Where(r => r is not null)!;

    public static ProduceDb Load(RathenaPaths paths, ItemDb items, Action<string>? log = null)
    {
        var db = new ProduceDb();
        foreach (var rel in new[] { "db/re/produce_db.txt", "db/import/produce_db.txt" })
        {
            var file = paths.Resolve(rel);
            if (!File.Exists(file)) continue;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw;
                var c = line.IndexOf("//", StringComparison.Ordinal);
                if (c >= 0) line = line[..c];
                if (string.IsNullOrWhiteSpace(line)) continue;
                var split = line.Split(',');
                if (split.Length < 5) continue;
                if (!int.TryParse(split[0].Trim(), out var id) || id < 0 || id >= MaxEntries)
                {
                    log?.Invoke($"produce_db: Maximum db entries reached ({split[0]}).");
                    continue;
                }
                db._rows[id] = null; // clear previous data, for importing support
                if (!int.TryParse(split[1].Trim(), out var nameId) || nameId == 0) continue; // import removes the entry
                if (items.Get(nameId) is null) { log?.Invoke($"produce_db: Invalid item {nameId}."); continue; }
                var mats = new List<(int, int)>();
                for (int x = 5, y = 0; x + 1 < split.Length && y < MaxResource; x += 2, y++)
                    mats.Add((Num(split[x]), Num(split[x + 1])));
                db._rows[id] = new ProduceEntry
                {
                    Id = id, NameId = nameId, ItemLv = Num(split[2]), ReqSkill = Num(split[3]), ReqSkillLv = Num(split[4]), Materials = mats,
                };
            }
        }
        db.LoadChangeMaterial(paths, log);
        return db;
    }

    /// <summary>s_skill_changematerial_db (skill.hpp:476-481): what GN_CHANGEMATERIAL gives, by produced item id.</summary>
    public sealed record ChangeMaterialEntry(int NameId, int Rate, IReadOnlyList<(int Qty, int QtyRate)> Sets);

    private readonly Dictionary<int, ChangeMaterialEntry> _change = new();
    public IReadOnlyDictionary<int, ChangeMaterialEntry> ChangeMaterial => _change;

    /// <summary>db/skill_changematerial_db.txt (skill_parse_row_changematerialdb, skill.cpp:16120-16172): id, nameid, rate,
    /// then up to 5 pairs of amount and rate (per mille). The item must be a GN_CHANGEMATERIAL recipe.</summary>
    private void LoadChangeMaterial(RathenaPaths paths, Action<string>? log)
    {
        const int GnChangeMaterial = 2494, MaxSet = 5;
        var byId = new Dictionary<int, ChangeMaterialEntry>();
        foreach (var rel in new[] { "db/skill_changematerial_db.txt", "db/import/skill_changematerial_db.txt" })
        {
            var file = paths.Resolve(rel);
            if (!File.Exists(file)) continue;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw;
                var c = line.IndexOf("//", StringComparison.Ordinal);
                if (c >= 0) line = line[..c];
                if (string.IsNullOrWhiteSpace(line)) continue;
                var split = line.Split(',');
                if (split.Length < 5) continue;
                var id = Num(split[0]);
                var nameId = Num(split[1]);
                if (nameId == 0) { byId.Remove(id); continue; }
                if (!All.Any(r => r.NameId == nameId && r.ReqSkill == GnChangeMaterial))
                {
                    log?.Invoke($"skill_changematerial_db: Not supported item ID ({nameId}) for Change Material.");
                    continue;
                }
                var sets = new List<(int, int)>();
                for (int x = 3; x + 1 < split.Length && sets.Count < MaxSet; x += 2)
                    sets.Add((Num(split[x]), Num(split[x + 1])));
                byId[id] = new ChangeMaterialEntry(nameId, Num(split[2]), sets);
            }
        }
        foreach (var e in byId.OrderBy(kv => kv.Key).Select(kv => kv.Value))
            _change.TryAdd(e.NameId, e);
    }

    private static int Num(string s) => int.TryParse(s.Trim(), out var v) ? v : 0;
}
