// conf/log_athena.conf: the part of log_config ro_server uses. Ported from rathena src/map/log.cpp:593-700
// log_config_read (commit 1c33058), GPL-3.0: "key: value" lines (sscanf "%[^:]: %[^\r\n]"), // comments, import, and
// config_switch for the values. log_config starts zeroed (log_set_defaults), so a missing file logs nothing.
// Only log_commands is read: the GM command log (World/AtCommandLog.cs). sql_logs and log_gm_db are not: ro_server
// always writes the rows to its own table atcommandlog (db/migrations/0021_atcommandlog.sql).
namespace RoServer.Core.Data;

public sealed class LogConfig
{
    /// <summary>log_config.commands (log_commands): log the commands of groups with LogCommands.</summary>
    public bool Commands { get; init; }

    /// <summary>Nothing is logged (tests with an empty GameData).</summary>
    public static LogConfig Off { get; } = new();

    public static LogConfig Load(RathenaPaths paths)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Read(paths, "conf/log_athena.conf", values, 0);
        return new LogConfig { Commands = values.TryGetValue("log_commands", out var v) && BattleConfig.Switch(v) != 0 };
    }

    private static void Read(RathenaPaths paths, string path, Dictionary<string, string> values, int depth)
    {
        var file = paths.Resolve(path);
        if (depth > 10 || !File.Exists(file)) return;
        foreach (var line in File.ReadLines(file))
        {
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            var m = System.Text.RegularExpressions.Regex.Match(line, @"^([^:]+): *([^\r\n]+)");
            if (!m.Success) continue;
            var (key, value) = (m.Groups[1].Value, m.Groups[2].Value);
            if (key.Equals("import", StringComparison.OrdinalIgnoreCase)) Read(paths, value.Trim(), values, depth + 1);
            else values[key] = value;
        }
    }
}
