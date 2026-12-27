// Renewal level-difference penalty for exp and drops: db/level_penalty.yml and
// its imports (db/re/level_penalty.yml). Ported from rathena src/map/pc.cpp
// (commit 1c33058), GPL-3.0: PenaltyDatabase::parseBodyNode 526-591,
// loadingFinished 593-619. pc_level_penalty_mod (pc.cpp:13325-13360) is
// Items/LevelPenalty.cs.
// The norenewalexppenalty / norenewaldroppenalty map flags are read there too.
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>pc.hpp e_penalty_type.</summary>
public enum PenaltyType : ushort { None = 0, Exp = 1, Drop = 2, MvpExp = 3, MvpDrop = 4 }

public sealed class LevelPenaltyDb
{
    private const int Size = JobInfo.MaxLevel * 2 - 1; // s_penalty::rate
    private readonly Dictionary<PenaltyType, int[]> _rates = new();

    public static LevelPenaltyDb Empty { get; } = new();

    public static LevelPenaltyDb Load(RathenaPaths paths)
    {
        var db = new LevelPenaltyDb();
        foreach (var n in Bodies(paths, "db/level_penalty.yml", "PENALTY_DB"))
        {
            var name = Str(n, "Type")?.Replace("_", "", StringComparison.Ordinal).ToUpperInvariant();
            PenaltyType? type = name switch { "EXP" => PenaltyType.Exp, "DROP" => PenaltyType.Drop, "MVPEXP" => PenaltyType.MvpExp, "MVPDROP" => PenaltyType.MvpDrop, _ => null };
            if (type is not { } t) continue;
            if (!db._rates.TryGetValue(t, out var rate))
                db._rates[t] = rate = Enumerable.Repeat(-1, Size).ToArray();
            if (!n.Children.TryGetValue(new YamlDotNet.RepresentationModel.YamlScalarNode("LevelDifferences"), out var seq)
                || seq is not YamlDotNet.RepresentationModel.YamlSequenceNode list) continue;
            foreach (var e in list.Children.OfType<YamlDotNet.RepresentationModel.YamlMappingNode>())
            {
                if (!Has(e, "Difference") || !Has(e, "Rate")) break;
                var diff = Int(e, "Difference");
                var r = Int(e, "Rate");
                if (Math.Abs(diff) > JobInfo.MaxLevel || r < 1 || r > 10000) break; // asUInt16Rate: 1..10000
                rate[diff + JobInfo.MaxLevel - 1] = r;
            }
        }
        foreach (var rate in db._rates.Values)
        {
            // Fill gaps outward from a difference of 0, starting at 100.
            for (int i = JobInfo.MaxLevel - 1, last = 100; i < Size; i++)
                if (rate[i] < 0) rate[i] = last; else last = rate[i];
            for (int i = JobInfo.MaxLevel - 1, last = 100; i >= 0; i--)
                if (rate[i] < 0) rate[i] = last; else last = rate[i];
        }
        return db;
    }

    /// <summary>Rate (100 = unchanged) for monster level minus player level.</summary>
    public int Rate(PenaltyType type, int levelDifference)
    {
        if (!_rates.TryGetValue(type, out var rate)) return 100;
        var i = Math.Clamp(levelDifference + JobInfo.MaxLevel - 1, 0, Size - 1);
        return rate[i];
    }
}
