// Status and trait points per base level: db/statpoint.yml and its imports
// (db/re/statpoint.yml in Renewal). Ported from rathena src/map/pc.cpp
// (commit 1c33058), GPL-3.0: PlayerStatPointDatabase::parseBodyNode
// 14451-14512, loadingFinished 14514-14580, get_table_point 8739,
// pc_gets_status_point 8755, get_trait_table_point 8771, pc_gets_trait_point 8787.
// start_status_points comes from conf/inter_athena.conf (map.cpp:4372, default 48 at 5350).
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

public sealed class StatPointDb
{
    private const int TraitStartLevel = 200;
    private readonly uint[] _stat = new uint[JobInfo.MaxLevel + 1];
    private readonly uint[] _trait = new uint[JobInfo.MaxLevel + 1];

    /// <summary>Total status points at this base level (get_table_point); 0 outside 1..MAX_LEVEL.</summary>
    public uint TablePoint(int level) => level >= 1 && level <= JobInfo.MaxLevel ? _stat[level] : 0;
    public uint TraitTablePoint(int level) => level >= 1 && level <= JobInfo.MaxLevel ? _trait[level] : 0;

    /// <summary>pc_gets_status_point: points gained going from level to level + 1.</summary>
    public uint StatusPointGain(int level)
    {
        var next = TablePoint(level + 1);
        var cur = TablePoint(level);
        return next > cur ? next - cur : 0;
    }

    /// <summary>pc_gets_trait_point.</summary>
    public uint TraitPointGain(int level)
    {
        var next = TraitTablePoint(level + 1);
        var cur = TraitTablePoint(level);
        return next > cur ? next - cur : 0;
    }

    public static StatPointDb Load(RathenaPaths paths, BattleConfig bc)
    {
        var defined = new Dictionary<int, (uint? Stat, uint? Trait)>();
        foreach (var n in Bodies(paths, "db/statpoint.yml", "STATPOINT_DB"))
        {
            var level = Int(n, "Level");
            if (level < 1 || level > JobInfo.MaxLevel) continue;
            var exists = defined.TryGetValue(level, out var e);
            if (!exists && !Has(n, "Points")) continue;
            if (Has(n, "Points")) e.Stat = uint.Parse(Str(n, "Points")!);
            if (Has(n, "TraitPoints")) e.Trait = uint.Parse(Str(n, "TraitPoints")!);
            else if (!exists) e.Trait = 0;
            defined[level] = e;
        }
        return Build(defined, bc, StartStatusPoints(paths));
    }

    /// <summary>The table rathena builds when statpoint.yml is missing (formula only).</summary>
    public static StatPointDb Formula(int startStatusPoints = 48) =>
        Build([], BattleConfig.FromValues(new Dictionary<string, int> { ["use_statpoint_table"] = 0, ["use_traitpoint_table"] = 0 }), startStatusPoints);

    private static StatPointDb Build(Dictionary<int, (uint? Stat, uint? Trait)> defined, BattleConfig bc, int start)
    {
        var useStat = bc.Get("use_statpoint_table", 1) != 0;
        var useTrait = bc.Get("use_traitpoint_table", 1) != 0;
        var db = new StatPointDb();
        // Level 1 always holds start_status_points (rathena logs an error when the table differs).
        db._stat[1] = (uint)start;
        db._trait[1] = useStat && defined.TryGetValue(1, out var one) ? one.Trait ?? 0 : 0;
        for (var level = 2; level <= JobInfo.MaxLevel; level++)
        {
            var exists = defined.TryGetValue(level, out var e);
            db._stat[level] = exists ? e.Stat ?? 0 : 0;
            db._trait[level] = exists ? e.Trait ?? 0 : 0;
            if (!useStat || !exists)
                db._stat[level] = level <= TraitStartLevel ? db._stat[level - 1] + (uint)((level - 1 + 15) / 5) : db._stat[level - 1];
            if (!useTrait || !exists)
                db._trait[level] = level > TraitStartLevel ? (uint)((level - TraitStartLevel) * 3 + (level - TraitStartLevel) / 5 * 4) : 0;
        }
        return db;
    }

    /// <summary>start_status_points from conf/inter_athena.conf and its import.</summary>
    private static int StartStatusPoints(RathenaPaths paths)
    {
        var value = 48;
        foreach (var path in new[] { "conf/inter_athena.conf", "conf/import/inter_conf.txt" })
        {
            var file = paths.Resolve(path);
            if (!File.Exists(file)) continue;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Trim();
                if (!line.StartsWith("start_status_points", StringComparison.OrdinalIgnoreCase)) continue;
                var colon = line.IndexOf(':');
                if (colon > 0 && int.TryParse(line[(colon + 1)..].Trim(), out var v)) value = v;
            }
        }
        return value;
    }
}
