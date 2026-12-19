// db/reputation.yml (and the Renewal file it imports), the reputation types clif_reputation_list sends
// (ZC_REPUTE_INFO, src/map/clif.cpp:24270-24293). Ported from rathena src/map/pc.cpp:276-330
// (ReputationDatabase::getDefaultLocation / parseBodyNode: Id, Variable, Minimum, Maximum) (commit 1c33058), GPL-3.0.
// Also conf/motd.txt (pc_read_motd, src/map/pc.cpp:14633-14675), read with it because both feed the login.
namespace RoServer.Core.Data;

public sealed class ReputationDb
{
    public static ReputationDb Empty { get; } = new();

    /// <summary>(id, char variable with the points) in the order clif_reputation_list sends them.</summary>
    public IReadOnlyList<(int Id, string Variable)> Entries { get; private init; } = [];

    /// <summary>s_reputation by id: the char variable and the Minimum / Maximum the points are capped to (pc.cpp:279-378).</summary>
    public IReadOnlyDictionary<long, (string Variable, long Minimum, long Maximum)> ById { get; private init; } =
        new Dictionary<long, (string, long, long)>();

    /// <summary>The message-of-the-day lines (motd_text): comment lines skipped, an empty line becomes " ".</summary>
    public IReadOnlyList<string> Motd { get; private init; } = [];

    public static ReputationDb Load(RathenaPaths paths)
    {
        var byId = new Dictionary<int, string>();
        var ranges = new Dictionary<long, (string Variable, long Minimum, long Maximum)>();
        var order = new List<int>();
        foreach (var node in RathenaYaml.Bodies(paths, "db/reputation.yml", "REPUTATION_DB"))
        {
            var id = RathenaYaml.Int(node, "Id");
            if (!byId.ContainsKey(id)) order.Add(id);
            if (RathenaYaml.Str(node, "Variable") is { } v) byId[id] = v;
            else if (!byId.ContainsKey(id)) byId[id] = "";
            // Minimum / Maximum: INT64_MIN when a new entry has none (rathena's default for both)
            var old = ranges.TryGetValue(id, out var r) ? r : (Variable: "", Minimum: long.MinValue, Maximum: long.MinValue);
            ranges[id] = (byId[id],
                long.TryParse(RathenaYaml.Str(node, "Minimum"), out var min) ? min : old.Minimum,
                long.TryParse(RathenaYaml.Str(node, "Maximum"), out var max) ? max : old.Maximum);
        }
        // reputation_db is a TypesafeYamlDatabase (std::unordered_map<int64, ...>); with libstdc++ and the four
        // ids of db/re/reputation.yml it iterates newest bucket first, so the docker rathena sends 4, 3, 2, 1
        // (recorded by the G5 diff run, ZC_REPUTE_INFO). Reverse insertion order reproduces that.
        order.Reverse();
        return new ReputationDb { Entries = order.Select(id => (id, byId[id])).ToList(), ById = ranges, Motd = ReadMotd(paths) };
    }

    /// <summary>pc_read_motd: at most MOTD_LINE_SIZE (128) lines of conf/motd.txt.</summary>
    public static IReadOnlyList<string> ReadMotd(RathenaPaths paths)
    {
        var file = paths.Resolve("conf/motd.txt");
        if (!File.Exists(file)) return [];
        var lines = new List<string>();
        foreach (var raw in File.ReadAllLines(file, System.Text.Encoding.Latin1))
        {
            if (lines.Count >= 128) break;
            if (raw.StartsWith("//", StringComparison.Ordinal)) continue;
            var line = raw.TrimEnd('\r', '\n');
            if (line.Length > 255) line = line[..255]; // CHAT_SIZE_MAX 256 with the terminator
            lines.Add(line.Length == 0 ? " " : line);
        }
        return lines;
    }
}
