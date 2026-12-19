// Values of rAthena's C enums (JOB_*, W_*), read from its headers through the
// ro_server/rathena junction, the way rAthena's YAML loaders resolve names
// with script_get_constant ("JOB_" + name, "W_" + name; pc.cpp:13968).
using System.Text.RegularExpressions;

namespace RoServer.Core.Data;

public static partial class RathenaConstants
{
    /// <summary>
    /// Members of one enum: plain names count up; "NAME = expr" sets the counter, where expr is
    /// numbers, earlier members or <paramref name="defines"/> joined with '|'.
    /// </summary>
    public static Dictionary<string, long> ReadEnum(string headerFile, string enumHead, IReadOnlyDictionary<string, long>? defines = null)
    {
        var text = File.ReadAllText(headerFile);
        var start = text.IndexOf(enumHead, StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException($"{enumHead} not found in {headerFile}");
        var open = text.IndexOf('{', start);
        var close = text.IndexOf("};", open, StringComparison.Ordinal);
        var body = BlockComment().Replace(text[(open + 1)..close], "");
        body = LineComment().Replace(body, "");
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long next = 0;
        foreach (var raw in body.Split(','))
        {
            var item = raw.Trim();
            if (item.Length == 0 || item.StartsWith('#')) continue;
            var eq = item.IndexOf('=');
            string name;
            if (eq < 0) name = item;
            else
            {
                name = item[..eq].Trim();
                next = 0;
                foreach (var term in item[(eq + 1)..].Split('|', StringSplitOptions.TrimEntries))
                {
                    // "SC_AXE_STOMP + 2" (status.hpp): a sum of terms
                    long sum = 0;
                    foreach (var part in term.Split('+', StringSplitOptions.TrimEntries))
                        sum += Term(part, result, defines) ?? throw new InvalidDataException($"{headerFile}: cannot evaluate {item}");
                    next |= sum;
                }
            }
            result[name] = next++;
        }
        return result;
    }

    private static long? Term(string term, Dictionary<string, long> known, IReadOnlyDictionary<string, long>? defines)
    {
        term = term.Trim('(', ')', ' ');
        if (term.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToInt64(term, 16);
        if (long.TryParse(term, out var n)) return n;
        if (term == "UINT64_MAX") return -1L; // all bits set
        if (known.TryGetValue(term, out var k)) return k;
        if (defines is not null && defines.TryGetValue(term, out var d)) return d;
        return null;
    }

    /// <summary>"#define NAME 0x..." lines with a plain number.</summary>
    public static Dictionary<string, long> ReadDefines(string headerFile)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (Match m in Define().Matches(File.ReadAllText(headerFile)))
            if (Term(m.Groups[2].Value, result, null) is { } v) result[m.Groups[1].Value] = v;
        return result;
    }

    /// <summary>map.hpp enum e_mapid (MAPID_* names to values).</summary>
    public static Dictionary<string, long> MapIds(RathenaPaths paths)
    {
        var mapHpp = Path.Combine(paths.Root, "src", "map", "map.hpp");
        return ReadEnum(mapHpp, "enum e_mapid : uint64{", ReadDefines(mapHpp));
    }

    /// <summary>pc_jobid2mapid (pc.cpp:7519): job id to the bit-coded job tree id.</summary>
    public static Dictionary<int, long> JobMapIds(RathenaPaths paths, IReadOnlyDictionary<string, int> jobs)
    {
        var mapHpp = Path.Combine(paths.Root, "src", "map", "map.hpp");
        var mapIds = ReadEnum(mapHpp, "enum e_mapid : uint64{", ReadDefines(mapHpp));
        var pc = File.ReadAllText(Path.Combine(paths.Root, "src", "map", "pc.cpp"));
        var start = pc.IndexOf("uint64 pc_jobid2mapid(uint16 b_class)", StringComparison.Ordinal);
        var end = pc.IndexOf("\n}", start, StringComparison.Ordinal);
        var result = new Dictionary<int, long>();
        // Fall-through labels share the return (pc.cpp:7552-7553 "case JOB_KAGEROU: case JOB_OBORO: return MAPID_KAGEROUOBORO;").
        foreach (Match m in JobCase().Matches(pc[start..end]))
            if (mapIds.TryGetValue(m.Groups[2].Value, out var mapId))
                foreach (Capture c in m.Groups[1].Captures)
                    if (jobs.TryGetValue(c.Value, out var job)) result[job] = mapId;
        return result;
    }

    /// <summary>
    /// The JOB_* constants of enum e_job, plus the job aliases script_constants.hpp exports with export_constant2
    /// (e.g. "Job_SuperNovice", which db/re/skill_tree.yml's "Supernovice" resolves to). Script constants are
    /// case-insensitive (search_str), so the dictionary is too.
    /// </summary>
    // Ported from rathena src/map/script_constants.hpp:8, 70 and script.cpp:2315-2335 (commit 1c33058), GPL-3.0
    public static Dictionary<string, int> Jobs(RathenaPaths paths)
    {
        var jobs = ToInt(ReadEnum(Path.Combine(paths.Root, "src", "common", "mmo.hpp"), "enum e_job {"));
        var consts = Path.Combine(paths.Root, "src", "map", "script_constants.hpp");
        if (File.Exists(consts))
            foreach (Match m in JobAlias().Matches(File.ReadAllText(consts)))
                if (jobs.TryGetValue(m.Groups[2].Value, out var id)) jobs.TryAdd(m.Groups[1].Value, id);
        return jobs;
    }

    public static Dictionary<string, int> WeaponTypes(RathenaPaths paths) => ToInt(
        ReadEnum(Path.Combine(paths.Root, "src", "map", "pc.hpp"), "enum weapon_type : uint8 {"));

    private static Dictionary<string, int> ToInt(Dictionary<string, long> d) =>
        d.ToDictionary(kv => kv.Key, kv => (int)kv.Value, StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)] private static partial Regex BlockComment();
    [GeneratedRegex(@"//[^\n]*")] private static partial Regex LineComment();
    [GeneratedRegex(@"^#define\s+(\w+)\s+(0x[0-9A-Fa-f]+|\d+)\s*$", RegexOptions.Multiline)] private static partial Regex Define();
    [GeneratedRegex(@"export_constant2\(\s*""(\w+)""\s*,\s*(JOB_\w+)\s*\)")] private static partial Regex JobAlias();
    [GeneratedRegex(@"(?:case\s+(JOB_\w+)\s*:\s*)+return\s+(MAPID_\w+)\s*;")] private static partial Regex JobCase();
}
