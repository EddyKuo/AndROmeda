// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/map.cpp:4218-4258 map_reloadnpc_sub (npc:, delnpc:, import: of npc/re/scripts_main.conf)
//   src/map/npc.cpp:3604-3640 npc_addsrcfile, npc_delsrcfile
// The conf line format is shared with map_config_read: "//" starts a comment,
// sscanf("%[^:]: %[^\t\r\n]"), trailing spaces of the value are cut.
//
// Differences on purpose: paths are resolved against the rathena root (the map-server's
// working directory) or, for ro_server's own files, the import root; the list keeps the
// path as written so npc:/delnpc: compare the same strings as rAthena.
using System.Text;

namespace RoServer.Scripting.Rathena;

public sealed record NpcSourceFile(string Path, string FullPath, string From);

public sealed class NpcFileList(string rathenaRoot)
{
    private readonly List<NpcSourceFile> _files = [];

    public IReadOnlyList<NpcSourceFile> Files => _files;
    public List<string> Messages { get; } = [];

    /// <summary>The conf lines (w1, w2) of a file in map_config_read / map_reloadnpc_sub format.</summary>
    public static IEnumerable<(string W1, string W2)> ConfLines(string path)
    {
        foreach (var raw in File.ReadLines(path, Encoding.Latin1))
        {
            if (raw.StartsWith("//", StringComparison.Ordinal)) continue;
            var line = raw;
            var c = line.IndexOf("//", StringComparison.Ordinal);
            if (c >= 0) line = line[..c]; // Strip comments
            var colon = line.IndexOf(':');
            if (colon <= 0) continue; // %[^:] needs one character
            var w1 = line[..colon];
            var rest = line.AsSpan(colon + 1).TrimStart(" \t\r\n\v\f"); // ": " skips any white space
            var end = rest.IndexOfAny('\t', '\r', '\n');
            var w2 = (end >= 0 ? rest[..end] : rest).TrimEnd(' ').ToString(); // Strip trailing spaces
            if (w2.Length == 0) continue;
            yield return (w1, w2);
        }
    }

    /// <summary>npc_addsrcfile(name, false).</summary>
    public bool Add(string name, string from, string? baseDir = null)
    {
        if (name.Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            _files.Clear();
            return true;
        }
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir ?? rathenaRoot, name));
        if (!File.Exists(full))
        {
            Messages.Add($"npc_addsrcfile: Can't find source file \"{name}\" ({from})");
            return false;
        }
        if (_files.Exists(f => f.Path == name)) return false; // found the file, no need to insert it again
        _files.Add(new NpcSourceFile(name, full, from));
        return true;
    }

    /// <summary>npc_addsrcfile's push_back for a file already found at <paramref name="full"/> (@loadnpc, @reloadnpcfile).</summary>
    public void AddFound(string name, string full, string from)
    {
        if (!_files.Exists(f => f.Path == name)) _files.Add(new NpcSourceFile(name, full, from));
    }

    /// <summary>npc_delsrcfile.</summary>
    public void Remove(string name)
    {
        if (name.Equals("all", StringComparison.OrdinalIgnoreCase)) _files.Clear();
        else _files.RemoveAll(f => f.Path == name);
    }

    /// <summary>map_reloadnpc_sub.</summary>
    public void ReadConf(string cfgName, string? baseDir = null, int depth = 0)
    {
        var path = System.IO.Path.Combine(baseDir ?? rathenaRoot, cfgName);
        if (depth > 32 || !File.Exists(path))
        {
            Messages.Add($"Map configuration file not found at: {cfgName}");
            return;
        }
        foreach (var (w1, w2) in ConfLines(path))
        {
            if (w1.Equals("npc", StringComparison.OrdinalIgnoreCase)) Add(w2, cfgName, baseDir);
            else if (w1.Equals("delnpc", StringComparison.OrdinalIgnoreCase)) Remove(w2);
            else if (w1.Equals("import", StringComparison.OrdinalIgnoreCase)) ReadConf(w2, baseDir, depth + 1);
            else Messages.Add($"Unknown setting '{w1}' in file {cfgName}");
        }
    }

    /// <summary>
    /// ro_server's own NPC files (§3.2 #30, not in rAthena): every *.conf in importRoot/npc is read
    /// like scripts_main.conf (paths relative to importRoot), then every *.txt in importRoot/npc not
    /// listed yet is added, in ordinal path order. ScriptCheck.Load reads them where rAthena reads the
    /// npc: lines of conf/import/map_conf.txt, before npc/re/scripts_main.conf (local batch 37), so a
    /// delnpc: here cannot drop a file that scripts_main.conf adds, as in rAthena. Global functions
    /// are looked up when callfunc runs, not when a file is parsed.
    /// </summary>
    public void AddImport(string importRoot)
    {
        var dir = System.IO.Path.Combine(importRoot, "npc");
        if (!Directory.Exists(dir)) return;
        foreach (var conf in Directory.GetFiles(dir, "*.conf", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            ReadConf(System.IO.Path.GetRelativePath(importRoot, conf).Replace('\\', '/'), importRoot);
        foreach (var txt in Directory.GetFiles(dir, "*.txt", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var rel = System.IO.Path.GetRelativePath(importRoot, txt).Replace('\\', '/');
            if (!_files.Exists(f => string.Equals(f.FullPath, System.IO.Path.GetFullPath(txt), StringComparison.OrdinalIgnoreCase)))
                Add(rel, "import", importRoot);
        }
    }
}
