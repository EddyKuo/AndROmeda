// Reads rAthena's YAML databases directly (docs/2-dev/22-server/227-csharp-server-prd.md
// §3.2 #23, #30). A file has Header / Body / Footer.Imports; imports are
// followed in order, an import with Mode only when it matches (we run Renewal),
// and rAthena's db/import/ is replaced by our ro_server/data/import/db/.
// Later entries with the same key override earlier ones, as in rAthena's
// YamlDatabase::parse (upstream/rathena/src/common/database.cpp).
using YamlDotNet.RepresentationModel;

namespace RoServer.Core.Data;

public sealed class RathenaPaths(string rathenaRoot, string importRoot)
{
    /// <summary>rAthena checkout (ro_server/rathena junction, F10).</summary>
    public string Root { get; } = rathenaRoot;
    /// <summary>ro_server/data/import: our additions in rAthena format.</summary>
    public string Import { get; } = importRoot;
    public string Mode { get; } = "Renewal";

    /// <summary>Path in rAthena's notation (db/re/item_db.yml) to a file on disk.</summary>
    public string Resolve(string path)
    {
        path = path.Replace('\\', '/');
        if (path.StartsWith("db/import/", StringComparison.Ordinal))
            return Path.Combine(Import, "db", path["db/import/".Length..]);
        if (path.StartsWith("conf/import/", StringComparison.Ordinal))
            return Path.Combine(Import, "conf", path["conf/import/".Length..]);
        if (path.StartsWith("npc/import/", StringComparison.Ordinal))
            return Path.Combine(Import, "npc", path["npc/import/".Length..]);
        return Path.Combine(Root, path);
    }
}

public static class RathenaYaml
{
    /// <summary>Every Body entry of the file and its imports, in load order. Missing import files are skipped, as in rAthena.</summary>
    public static IEnumerable<YamlMappingNode> Bodies(RathenaPaths paths, string path, string expectedType)
    {
        var file = paths.Resolve(path);
        if (!File.Exists(file)) yield break;
        var stream = new YamlStream();
        // Strict UTF-8: a byte that is not UTF-8 would become U+FFFD and reach the client changed (§5.9).
        var text = File.ReadAllText(file, new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true));
        try { stream.Load(new StringReader(text)); }
        catch (YamlDotNet.Core.YamlException e) when (e.Message.StartsWith("Duplicate key", StringComparison.Ordinal))
        {
            // rapidyaml (rAthena) accepts a repeated key and node["key"] finds the first one;
            // YamlDotNet refuses it. Upstream db/re/mob_db.yml has one (Id 20641 RaceGroups).
            stream = new YamlStream();
            stream.Load(new StringReader(DropDuplicateKeys(text)));
        }
        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode root) yield break;
        if (root.Children.TryGetValue(new YamlScalarNode("Header"), out var header) && header is YamlMappingNode h
            && h.Children.TryGetValue(new YamlScalarNode("Type"), out var type) && type.ToString() != expectedType)
            throw new InvalidDataException($"{file}: Header.Type {type}, expected {expectedType}");
        if (root.Children.TryGetValue(new YamlScalarNode("Body"), out var body) && body is YamlSequenceNode seq)
            foreach (var entry in seq.Children.OfType<YamlMappingNode>())
                yield return entry;
        if (root.Children.TryGetValue(new YamlScalarNode("Footer"), out var footer) && footer is YamlMappingNode f
            && f.Children.TryGetValue(new YamlScalarNode("Imports"), out var imports) && imports is YamlSequenceNode list)
            foreach (var import in list.Children.OfType<YamlMappingNode>())
            {
                var mode = Str(import, "Mode");
                if (mode is not null && !string.Equals(mode, paths.Mode, StringComparison.OrdinalIgnoreCase)) continue;
                var importPath = Str(import, "Path") ?? throw new InvalidDataException($"{file}: import without Path");
                foreach (var entry in Bodies(paths, importPath, expectedType))
                    yield return entry;
            }
    }

    /// <summary>Removes a key (and its nested lines) that repeats one already seen in the same block mapping.</summary>
    internal static string DropDuplicateKeys(string text)
    {
        var sb = new System.Text.StringBuilder();
        var stack = new List<(int Indent, HashSet<string> Keys)>();
        var skipDeeperThan = -1;
        foreach (var line in text.Split('\n'))
        {
            var body = line.TrimStart(' ');
            var indent = line.Length - body.Length;
            if (body.Length == 0 || body.TrimEnd('\r').Length == 0 || body.StartsWith('#')) { sb.Append(line).Append('\n'); continue; }
            if (skipDeeperThan >= 0)
            {
                if (indent > skipDeeperThan) continue;
                skipDeeperThan = -1;
            }
            var item = body.StartsWith("- ", StringComparison.Ordinal);
            var keyIndent = item ? indent + 2 : indent;
            var keyText = item ? body[2..].TrimStart(' ') : body;
            if (item) keyIndent = indent + (body.Length - keyText.Length);
            stack.RemoveAll(s => s.Indent > keyIndent || (item && s.Indent >= keyIndent));
            var colon = keyText.IndexOf(':');
            if (colon > 0 && !keyText.StartsWith('"') && !keyText.StartsWith('\''))
            {
                var key = keyText[..colon];
                if (stack.Count > 0 && stack[^1].Indent == keyIndent)
                {
                    if (!stack[^1].Keys.Add(key)) { skipDeeperThan = keyIndent; continue; }
                }
                else stack.Add((keyIndent, [key]));
            }
            sb.Append(line).Append('\n');
        }
        return sb.ToString();
    }

    public static string? Str(YamlMappingNode node, string key) =>
        node.Children.TryGetValue(new YamlScalarNode(key), out var v) && v is YamlScalarNode s ? RawBytes(s.Value) : null;

    /// <summary>
    /// The scalar as the bytes in the file, one Latin-1 char per byte, like every other ro_server string that
    /// reaches the client (PRD §5.9). rAthena's rapidyaml does not decode UTF-8, so "Cleaning Robot Ω"
    /// (db/re/mob_db.yml) goes out as the two bytes CE A9; YamlDotNet decodes the file, so non-ASCII scalars
    /// are turned back into their UTF-8 bytes here. ASCII scalars are returned as they are.
    /// </summary>
    public static string? RawBytes(string? value)
    {
        if (value is null) return null;
        foreach (var c in value)
            if (c > 0x7F) return System.Text.Encoding.Latin1.GetString(System.Text.Encoding.UTF8.GetBytes(value));
        return value;
    }

    public static int Int(YamlMappingNode node, string key, int fallback = 0) =>
        Str(node, key) is { } s && int.TryParse(s, out var v) ? v : fallback;

    public static bool Bool(YamlMappingNode node, string key, bool fallback = false) =>
        Str(node, key) is { } s ? string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) : fallback;

    public static YamlMappingNode? Map(YamlMappingNode node, string key) =>
        node.Children.TryGetValue(new YamlScalarNode(key), out var v) ? v as YamlMappingNode : null;

    public static bool Has(YamlMappingNode node, string key) => node.Children.ContainsKey(new YamlScalarNode(key));

    /// <summary>A map of Name: true/false flags (Locations, Jobs, Classes, Flags).</summary>
    public static IEnumerable<(string Name, bool Value)> Flags(YamlMappingNode node, string key)
    {
        if (Map(node, key) is not { } m) yield break;
        foreach (var (k, v) in m.Children)
            yield return (k.ToString(), v is YamlScalarNode s && string.Equals(s.Value, "true", StringComparison.OrdinalIgnoreCase));
    }
}
