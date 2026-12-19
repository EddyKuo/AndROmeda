// The map server's message table (msg_txt). Ported from rathena src/common/msg_conf.cpp:18-75
// (_msg_txt, _msg_config_read) and src/map/map.cpp:130 (MAP_MAX_MSG), 5214-5235 (map_msg_config_read,
// map_msg_txt) (commit 1c33058), GPL-3.0.
//
// Read in place from the rAthena checkout (conf/msg_conf/map_msg.conf, F10: never copied). Its
// "import: conf/msg_conf/import/..." line is looked up under ro_server/data/import/conf/msg_conf/ first,
// then in the checkout, the way RathenaPaths maps conf/import/.
// Left out: the other languages (map_msg_<lang>.conf, langtype per player) and @reloadmsgconf.
using System.Text;
using YamlDotNet.RepresentationModel;

namespace RoServer.Core.Data;

public sealed class MsgTable
{
    /// <summary>MAP_MAX_MSG (map.cpp:130).</summary>
    public const int MaxMsg = 1550;

    public const string MapMsgConf = "conf/msg_conf/map_msg.conf";

    private readonly string?[] _msg = new string?[MaxMsg];

    public static MsgTable Empty { get; } = new();

    /// <summary>How many messages were read (later ones replace earlier ones with the same id).</summary>
    public int Count => _msg.Count(m => m is not null);

    /// <summary>_msg_txt: the message, or "??" for a missing or empty one.</summary>
    public string Msg(int id) => id >= 0 && id < MaxMsg && _msg[id] is { Length: > 0 } m ? m : "??";

    /// <summary>msg_txt with the C format applied (%s, %d, %u, %i, %c, %x and %%; widths and precisions are honoured
    /// for strings, e.g. "%.0s" hides a field as conf comments describe).</summary>
    public string Format(int id, params object?[] args) => CFormat(Msg(id), args);

    public static MsgTable Load(RathenaPaths paths, Action<string>? warn = null)
    {
        var t = new MsgTable();
        t.Read(paths, MapMsgConf, warn, 0);
        t.ReadAtcommandHelp(paths);
        return t;
    }

    // ---- conf/atcommands.yml Help (atcommand.cpp:226-250 atcommand_help_string, AtcommandAliasDatabase) ----

    private readonly Dictionary<string, string> _help = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _alias = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>atcommand_help_string: the Help text of the command or its alias (without the @/#), null when none.</summary>
    public string? AtcommandHelp(string command)
    {
        command = command.TrimStart('@', '#');
        if (_alias.TryGetValue(command, out var real)) command = real;
        return _help.GetValueOrDefault(command);
    }

    private void ReadAtcommandHelp(RathenaPaths paths)
    {
        foreach (var n in RathenaYaml.Bodies(paths, "conf/atcommands.yml", "ATCOMMAND_DB"))
        {
            if (RathenaYaml.Str(n, "Command") is not { } command) continue;
            if (RathenaYaml.Str(n, "Help") is { } help) _help[command] = help;
            if (n.Children.TryGetValue(new YamlScalarNode("Aliases"), out var a) && a is YamlSequenceNode list)
                foreach (var alias in list.Children.OfType<YamlScalarNode>())
                    if (alias.Value is { } v) _alias[v] = command;
        }
    }

    /// <summary>Messages from text in map_msg.conf format (tests).</summary>
    public static MsgTable FromText(string text)
    {
        var t = new MsgTable();
        t.ReadLines(text.Split('\n'), null, null, "(text)", 0);
        return t;
    }

    private void Read(RathenaPaths paths, string cfgName, Action<string>? warn, int depth)
    {
        var path = ResolveMsg(paths, cfgName);
        if (path is null)
        {
            warn?.Invoke($"Messages file not found: {cfgName}");
            return;
        }
        // Latin1 keeps every byte as written (the client text is in the file's own code page, §5.9).
        var lines = File.ReadAllText(path, Encoding.Latin1).Split('\n');
        ReadLines(lines, paths, warn, cfgName, depth);
    }

    private void ReadLines(string[] lines, RathenaPaths? paths, Action<string>? warn, string cfgName, int depth)
    {
        var lineNum = 0;
        foreach (var raw in lines)
        {
            lineNum++;
            var line = raw.Length > 1023 ? raw[..1023] : raw; // char line[1024]
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            // sscanf(line, "%7[^:]: %511[^\r\n]", w1, w2) == 2
            var colon = line.IndexOf(':');
            if (colon <= 0 || colon > 7) continue;
            var w1 = line[..colon];
            var rest = line[(colon + 1)..];
            rest = rest.TrimStart(' ', '\t', '\n', '\v', '\f', '\r');
            var end = rest.IndexOfAny(['\r', '\n']);
            var w2 = end < 0 ? rest : rest[..end];
            if (w2.Length == 0) continue;
            if (w2.Length > 511) w2 = w2[..511];
            if (w1.Equals("import", StringComparison.OrdinalIgnoreCase))
            {
                if (paths is not null && depth < 8) Read(paths, w2, warn, depth + 1);
                continue;
            }
            var id = Atoi(w1);
            if (id >= 0 && id < MaxMsg) _msg[id] = w2;
            else warn?.Invoke($"Invalid message ID '{w1}' at line {lineNum} from '{cfgName}' file.");
        }
    }

    /// <summary>conf/msg_conf/import/ is ours (ro_server/data/import/conf/msg_conf/); the rest is the checkout's.</summary>
    private static string? ResolveMsg(RathenaPaths paths, string cfgName)
    {
        cfgName = cfgName.Trim().Replace('\\', '/');
        const string import = "conf/msg_conf/import/";
        if (cfgName.StartsWith(import, StringComparison.Ordinal))
        {
            var ours = Path.Combine(paths.Import, "conf", "msg_conf", cfgName[import.Length..]);
            if (File.Exists(ours)) return ours;
        }
        var path = paths.Resolve(cfgName);
        return File.Exists(path) ? path : null;
    }

    /// <summary>atoi: leading blanks, optional sign, digits; 0 when none.</summary>
    private static int Atoi(string s)
    {
        var i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        var neg = false;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) neg = s[i++] == '-';
        long v = 0;
        while (i < s.Length && s[i] is >= '0' and <= '9' && v < int.MaxValue) v = v * 10 + (s[i++] - '0');
        return (int)(neg ? -v : v);
    }

    /// <summary>A small printf for the message strings (sprintf / snprintf with msg_txt as the format).</summary>
    public static string CFormat(string format, params object?[] args)
    {
        var sb = new StringBuilder();
        var a = 0;
        for (var i = 0; i < format.Length; i++)
        {
            var c = format[i];
            if (c != '%' || i + 1 >= format.Length)
            {
                sb.Append(c);
                continue;
            }
            var j = i + 1;
            if (format[j] == '%')
            {
                sb.Append('%');
                i = j;
                continue;
            }
            var flags = "";
            while (j < format.Length && "-+ #0".Contains(format[j])) flags += format[j++];
            var width = 0;
            while (j < format.Length && char.IsDigit(format[j])) width = width * 10 + (format[j++] - '0');
            int? precision = null;
            if (j < format.Length && format[j] == '.')
            {
                j++;
                var p = 0;
                while (j < format.Length && char.IsDigit(format[j])) p = p * 10 + (format[j++] - '0');
                precision = p;
            }
            while (j < format.Length && "hlLqjzt".Contains(format[j])) j++; // length modifiers
            if (j >= format.Length)
            {
                sb.Append(format, i, format.Length - i);
                break;
            }
            var conv = format[j];
            var arg = a < args.Length ? args[a++] : null;
            string text = conv switch
            {
                's' => Convert.ToString(arg, System.Globalization.CultureInfo.InvariantCulture) ?? "(null)",
                'd' or 'i' or 'u' => Convert.ToInt64(arg ?? 0, System.Globalization.CultureInfo.InvariantCulture)
                    .ToString(System.Globalization.CultureInfo.InvariantCulture),
                'c' => arg is char ch ? ch.ToString() : ((char)Convert.ToInt32(arg ?? 0, System.Globalization.CultureInfo.InvariantCulture)).ToString(),
                'x' => Convert.ToInt64(arg ?? 0, System.Globalization.CultureInfo.InvariantCulture).ToString("x", System.Globalization.CultureInfo.InvariantCulture),
                'X' => Convert.ToInt64(arg ?? 0, System.Globalization.CultureInfo.InvariantCulture).ToString("X", System.Globalization.CultureInfo.InvariantCulture),
                'f' => Convert.ToDouble(arg ?? 0, System.Globalization.CultureInfo.InvariantCulture)
                    .ToString("F" + (precision ?? 6), System.Globalization.CultureInfo.InvariantCulture),
                _ => format.Substring(i, j - i + 1),
            };
            if (conv == 's' && precision is { } prec && text.Length > prec) text = text[..prec];
            if (conv is 'd' or 'i' or 'u' && flags.Contains('0') && !flags.Contains('-') && text.Length < width)
                text = text.StartsWith('-') ? "-" + text[1..].PadLeft(width - 1, '0') : text.PadLeft(width, '0');
            else if (text.Length < width) text = flags.Contains('-') ? text.PadRight(width) : text.PadLeft(width);
            sb.Append(text);
            i = j;
        }
        return sb.ToString();
    }
}
