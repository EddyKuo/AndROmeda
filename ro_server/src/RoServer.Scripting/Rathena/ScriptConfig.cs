// Ported from rathena src/map/script.cpp:249-307 (struct Script_Config defaults) and 4686-4766
// (script_config_read: "key: value" lines, // comments, import: follows another file) (commit 1c33058), GPL-3.0.
//
// Only the settings the executor and the commands use are kept. The defaults are what conf/script_athena.conf
// ships (check_cmdcount 655360, input_max_value 10000000), so a missing file behaves like rathena's stock
// configuration. Left out: the event name settings (rathena's defaults are used), warn_func_mismatch_paramnum
// (the parser always warns), the console settings.
using System.Globalization;

namespace RoServer.Scripting.Rathena;

public sealed class ScriptConfig
{
    public bool WarnFuncMismatchParamnum { get; set; } = true;
    public int CheckCmdCount { get; set; } = 655360;
    public int CheckGotoCount { get; set; } = 2048;
    public int InputMinValue { get; set; }
    public int InputMaxValue { get; set; } = 10000000;
    public bool WarnFuncMismatchArgTypes { get; set; } = true;

    /// <summary>script_config_read(conf/script_athena.conf) under the rathena root; imports are relative to it.</summary>
    public static ScriptConfig Read(string rathenaRoot, Action<string>? warn = null)
    {
        var config = new ScriptConfig();
        config.ReadFile(rathenaRoot, Path.Combine(rathenaRoot, "conf", "script_athena.conf"), warn ?? (_ => { }), 0);
        return config;
    }

    private void ReadFile(string root, string path, Action<string> warn, int depth)
    {
        if (!File.Exists(path))
        {
            if (depth == 0) warn($"Missing configuration file {path}");
            return; // an import that does not exist is skipped like rathena (ShowError, then go on)
        }
        if (depth > 16) return;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw;
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            // sscanf(line, "%1023[^:]: %1023[^\r\n]", w1, w2) == 2
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var w1 = line[..colon];
            var rest = line[(colon + 1)..].TrimStart(' ', '\t');
            var end = rest.IndexOfAny(['\r', '\n']);
            var w2 = end >= 0 ? rest[..end] : rest;
            if (w2.Length == 0) continue;
            switch (w1.ToLowerInvariant())
            {
                case "warn_func_mismatch_paramnum": WarnFuncMismatchParamnum = Switch(w2); break;
                case "check_cmdcount": CheckCmdCount = Num(w2); break;
                case "check_gotocount": CheckGotoCount = Num(w2); break;
                case "input_min_value": InputMinValue = Num(w2); break;
                case "input_max_value": InputMaxValue = Num(w2); break;
                case "warn_func_mismatch_argtypes": WarnFuncMismatchArgTypes = Switch(w2); break;
                case "import": ReadFile(root, Path.Combine(root, w2.Trim()), warn, depth + 1); break;
            }
        }
    }

    /// <summary>config_switch: on/yes/off/no or a number (atoi).</summary>
    private static bool Switch(string s) => s.Trim().ToLowerInvariant() switch
    {
        "on" or "yes" => true,
        "off" or "no" => false,
        var v => Num(v) != 0,
    };

    /// <summary>atoi.</summary>
    private static int Num(string s)
    {
        var t = s.TrimStart();
        var i = 0;
        if (i < t.Length && t[i] is '+' or '-') i++;
        while (i < t.Length && char.IsAsciiDigit(t[i])) i++;
        return long.TryParse(t.AsSpan(0, i), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v)
            ? (int)Math.Clamp(v, int.MinValue, int.MaxValue) : 0;
    }
}
