// The list of NPC script files and the monster spawn lines in them.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - map_reloadnpc / map_reloadnpc_sub (src/map/map.cpp:4220-4270): npc/re/scripts_main.conf
//    with "npc:", "delnpc:" and "import:" lines; npc_addsrcfile / npc_delsrcfile (npc.cpp:3600-3650).
//  - npc_parse_mob (src/map/npc.cpp): "<map>,<x>,<y>,<xs>,<ys>\t(boss_)monster\t<name>{,<lv>}\t<id>,<amount>,<delay1>,<delay2>,<event>,<size>,<ai>".
// npc_parsesrcfile splits each top-level line into four tab-separated words and skips /* */
// comments and script bodies; only monster lines are read here, the script host reads the rest.
using System.Text;

namespace RoServer.Core.Data;

public sealed record SpawnData(
    string Map, int X, int Y, int Xs, int Ys, string Name, int MobId, int Amount, int Delay1, int Delay2,
    string Event, int Size, int Ai, int Level, bool Boss, string File, int Line);

public static class NpcFiles
{
    /// <summary>Files in load order, repo-relative ("npc/re/mobs/towns.txt").</summary>
    public static List<string> List(RathenaPaths paths, string mainConf = "npc/re/scripts_main.conf")
    {
        var files = new List<string>();
        Read(paths, mainConf, files, 0);
        return files;
    }

    private static void Read(RathenaPaths paths, string conf, List<string> files, int depth)
    {
        var full = paths.Resolve(conf);
        if (depth > 16 || !File.Exists(full)) return; // rathena: "Can't find NPC file" and continue
        foreach (var raw in File.ReadLines(full))
        {
            var line = raw;
            var c = line.IndexOf("//", StringComparison.Ordinal);
            if (c >= 0) line = line[..c];
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var w1 = line[..colon].Trim();
            var w2 = line[(colon + 1)..].Trim();
            if (w2.Length == 0) continue;
            if (w1.Equals("npc", StringComparison.OrdinalIgnoreCase))
            {
                if (w2.Equals("clear", StringComparison.OrdinalIgnoreCase) || w2.Equals("all", StringComparison.OrdinalIgnoreCase)) { files.Clear(); continue; }
                if (!files.Contains(w2)) files.Add(w2);
            }
            else if (w1.Equals("delnpc", StringComparison.OrdinalIgnoreCase))
            {
                if (w2.Equals("all", StringComparison.OrdinalIgnoreCase)) files.Clear(); else files.Remove(w2);
            }
            else if (w1.Equals("import", StringComparison.OrdinalIgnoreCase)) Read(paths, w2, files, depth + 1);
        }
    }

    /// <summary>Top-level lines split into the four words of npc_parsesrcfile, with script bodies skipped.</summary>
    public static IEnumerable<(string W1, string W2, string W3, string W4, int Line)> TopLevel(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        var inComment = false;
        var depth = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = StripComments(lines[i], ref inComment);
            if (depth > 0)
            {
                depth += Braces(line);
                continue;
            }
            var words = line.Split('\t');
            if (words.Length >= 3 && words[0].Length > 0 && !char.IsWhiteSpace(words[0][0]))
            {
                yield return (words[0], words[1], words[2], words.Length > 3 ? words[3] : "", i + 1);
                if (words[1].Contains("script", StringComparison.OrdinalIgnoreCase) || words[1].Equals("function", StringComparison.OrdinalIgnoreCase))
                    depth = Math.Max(0, Braces(line));
            }
        }
    }

    private static int Braces(string s)
    {
        var d = 0;
        var inStr = false;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '"' && (i == 0 || s[i - 1] != '\\')) inStr = !inStr;
            else if (!inStr && s[i] == '{') d++;
            else if (!inStr && s[i] == '}') d--;
        }
        return d;
    }

    private static string StripComments(string s, ref bool inComment)
    {
        var sb = new StringBuilder();
        var inStr = false;
        for (var i = 0; i < s.Length; i++)
        {
            if (inComment)
            {
                if (s[i] == '*' && i + 1 < s.Length && s[i + 1] == '/') { inComment = false; i++; }
                continue;
            }
            if (s[i] == '"' && (i == 0 || s[i - 1] != '\\')) inStr = !inStr;
            if (!inStr && s[i] == '/' && i + 1 < s.Length)
            {
                if (s[i + 1] == '/') break;
                if (s[i + 1] == '*') { inComment = true; i++; continue; }
            }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    /// <summary>Every monster spawn in the given files (npc_parse_mob's syntax and range checks).</summary>
    public static List<SpawnData> Spawns(RathenaPaths paths, IEnumerable<string> files, MobDb mobs,
        IReadOnlyDictionary<string, MapCells> maps, BattleConfig bc, Action<string>? warn = null)
    {
        var result = new List<SpawnData>();
        foreach (var file in files)
        {
            var full = paths.Resolve(file);
            if (!File.Exists(full)) { warn?.Invoke($"NPC file not found: {file}"); continue; }
            result.AddRange(SpawnsInFile(full, file, mobs, maps, bc, warn));
        }
        return result;
    }

    /// <summary>
    /// The monster spawn lines of one file on disk; <paramref name="file"/> is the name they keep (spawn_data.filepath,
    /// what npc_remove_mob_spawns compares at @reloadnpcfile).
    /// </summary>
    public static List<SpawnData> SpawnsInFile(string fullPath, string file, MobDb mobs, IReadOnlyDictionary<string, MapCells> maps,
        BattleConfig bc, Action<string>? warn = null)
    {
        var result = new List<SpawnData>();
        foreach (var (w1, w2, w3, w4, line) in TopLevel(File.ReadAllText(fullPath, Encoding.Latin1)))
        {
            var boss = w2.Equals("boss_monster", StringComparison.OrdinalIgnoreCase);
            if (!boss && !w2.Equals("monster", StringComparison.OrdinalIgnoreCase)) continue;
            if (Parse(w1, w2, w3, w4, boss, mobs, maps, bc, file, line, warn) is { } s) result.Add(s);
        }
        return result;
    }

    private static int IntOr(string[] a, int i, int fallback) => i < a.Length && int.TryParse(a[i].Trim(), out var v) ? v : fallback;

    /// <summary>mob_parse_dataset (mob.cpp:446-452): one quote off each end of the event label.</summary>
    private static string EventName(string s)
    {
        s = s.TrimEnd('\r', ' ');
        if (s.EndsWith('"')) s = s[..^1];
        return s.StartsWith('"') ? s[1..] : s;
    }

    internal static SpawnData? Parse(string w1, string w2, string w3, string w4, bool boss, MobDb mobs,
        IReadOnlyDictionary<string, MapCells> maps, BattleConfig bc, string file, int line, Action<string>? warn)
    {
        var a1 = w1.Split(',');
        var a3 = w3.Split(',');
        var a4 = w4.Split(',');
        if (a4.Length < 2) { warn?.Invoke($"{file}:{line} invalid mob definition"); return null; }
        var map = a1[0];
        if (!maps.TryGetValue(map, out var cells)) return null; // not on this map server
        int x = IntOr(a1, 1, 0), y = IntOr(a1, 2, 0), xs = IntOr(a1, 3, 0), ys = IntOr(a1, 4, 0);
        if (x < 0 || x >= cells.Width || y < 0 || y >= cells.Height) { warn?.Invoke($"{file}:{line} spawn out of range"); return null; }
        var sprite = a4[0].Trim();
        var mob = int.TryParse(sprite, out var id) ? mobs.Get(id) : mobs.Get(sprite);
        if (mob is null) { warn?.Invoke($"{file}:{line} unknown mob {sprite}"); return null; }
        var num = IntOr(a4, 1, 0);
        if (num < 1 || num > 1000) { warn?.Invoke($"{file}:{line} invalid amount {num}"); return null; }
        var delay1 = IntOr(a4, 2, 5000);
        var delay2 = IntOr(a4, 3, 0);
        if (a4.Length > 2 && delay1 != 5000 && delay1 < bc.Get("mob_respawn_time", 1000)) delay1 = 5000;
        var countRate = bc.Get("mob_count_rate", 100);
        if (num > 1 && countRate != 100) num = Math.Max(1, num * countRate / 100);
        var variance = bc.Get("mob_spawn_variance", 1);
        if (((variance & 1) == 0 && boss) || ((variance & 2) == 0 && !boss)) delay2 = 0;
        var level = IntOr(a3, 1, -1);
        if (level == 0 || level > JobInfo.MaxLevel) level = -1;
        var size = IntOr(a4, 5, -1);
        var ai = IntOr(a4, 6, 0);
        if (xs < 0) xs = 0; else if (xs == 0 && x > 0) xs = 1;
        if (ys < 0) ys = 0; else if (ys == 0 && y > 0) ys = 1;
        // npc_parse_mob: no coordinates, or a fixed cell that cannot be reached, means anywhere on the map
        if (bc.Get("force_random_spawn", 0) != 0 || (x == 0 && y == 0) || (xs == 1 && ys == 1 && !cells.Walkable(x, y))) { x = y = -1; xs = ys = 0; }
        return new SpawnData(map, x, y, xs, ys, a3[0], mob.Id, num, delay1, delay2, a4.Length > 4 ? EventName(a4[4]) : "",
            size is >= 0 and <= 2 ? size : -1, ai, level, boss, file, line);
    }
}
