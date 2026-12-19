// Ported from rathena src/map/script.cpp:4848-4875 (do_init_script: add_buildin_func,
// constant_db.load, script_hardcoded_constants), 2231-2265 (add_buildin_func),
// 2326-2380 (script_get_constant, script_set_constant_, ConstantDatabase::parseBodyNode)
// (commit 1c33058), GPL-3.0.
//
// The globals of script.cpp that outlive one parse (str_data, userfunc_db, the
// buildin refs) live here so tests can build their own (§6.3 rule 4).
// Difference: db/const.yml is read with a line reader instead of rapidyaml; it
// only has Name/Value/Parameter keys.
namespace RoServer.Scripting.Rathena;

public sealed class ScriptEnvironmentOptions
{
    /// <summary>PACKETVER of the reference server (docs/1-guide/106-version-matrix.md).</summary>
    public int PacketVer { get; init; } = 20260219;

    /// <summary>Keep the #ifdef PCRE_SUPPORT commands; the reference image has libpcre.</summary>
    public bool PcreSupport { get; init; } = true;
}

public sealed class ScriptEnvironment
{
    public StringTable Str { get; } = new();
    public IReadOnlyList<BuildinDef> Buildins { get; }

    /// <summary>buildin_set_ref, buildin_callsub_ref, buildin_callfunc_ref, buildin_getelementofarray_ref.</summary>
    public int SetRef { get; private set; }
    public int CallsubRef { get; private set; }
    public int CallfuncRef { get; private set; }
    public int GetElementOfArrayRef { get; private set; }

    /// <summary>userfunc_db: case-sensitive name (Latin-1 of the raw bytes) -> code.</summary>
    public Dictionary<string, ScriptCode> UserFunctions { get; } = new(StringComparer.Ordinal);

    public List<string> Warnings { get; } = [];

    /// <summary>script_config (conf/script_athena.conf); the stock values for environments made by Create.</summary>
    public ScriptConfig Config { get; set; } = new();

    private ScriptEnvironment(IReadOnlyList<BuildinDef> buildins) => Buildins = buildins;

    /// <summary>do_init_script order: commands, then db/const.yml (+ import), then the hardcoded constants.</summary>
    public static ScriptEnvironment Load(string rathenaRoot, string? importRoot = null, ScriptEnvironmentOptions? options = null)
    {
        options ??= new ScriptEnvironmentOptions();
        var env = new ScriptEnvironment(BuildinTable.Read(rathenaRoot, options.PcreSupport));
        env.AddBuildinFuncs();
        env.Config = ScriptConfig.Read(rathenaRoot, env.Warnings.Add);
        env.LoadConstantYaml(Path.Combine(rathenaRoot, "db", "const.yml"));
        if (importRoot is not null) env.LoadConstantYaml(Path.Combine(importRoot, "db", "const.yml"));
        var constants = CppConstantReader.Read(rathenaRoot, options.PacketVer, options.PcreSupport, out var unresolved);
        foreach (var c in constants)
            env.SetConstant(c.Name, c.Value, c.ReplacementName, c.IsParameter, c.Deprecated);
        foreach (var u in unresolved) env.Warnings.Add($"script_constants.hpp: could not evaluate '{u}'");
        return env;
    }

    /// <summary>An environment with only the given commands (tests); names must include setr/callsub/callfunc/getelementofarray.</summary>
    public static ScriptEnvironment Create(IEnumerable<BuildinDef> buildins)
    {
        var env = new ScriptEnvironment(buildins.ToList());
        env.AddBuildinFuncs();
        return env;
    }

    private void AddBuildinFuncs()
    {
        foreach (var f in Buildins)
        {
            if (!BuildinTable.ValidArgs(f.Args))
            {
                Warnings.Add($"add_buildin_func: ignoring function \"{f.Name}\" with invalid arg \"{f.Args}\".");
                continue;
            }
            if (f.Name.Length == 0 || !f.Name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_'))
            {
                Warnings.Add($"add_buildin_func: ignoring function with invalid name \"{f.Name}\" (must be a word).");
                continue;
            }
            var n = Str.Add(f.Name);
            var d = Str[n];
            d.Type = COp.C_FUNC;
            d.Val = f.Index;
            d.Deprecated = f.Deprecated is not null;
            switch (f.Name)
            {
                case "setr": SetRef = n; break;
                case "callsub": CallsubRef = n; break;
                case "callfunc": CallfuncRef = n; break;
                case "getelementofarray": GetElementOfArrayRef = n; break;
            }
        }
    }

    /// <summary>script_set_constant_: new names only; an existing constant is not overwritten.</summary>
    public void SetConstant(string name, long value, string? replacement, bool isParameter, bool deprecated)
    {
        var n = Str.Add(name);
        var d = Str[n];
        if (d.Type == COp.C_NOP)
        {
            d.Type = isParameter ? COp.C_PARAM : COp.C_INT;
            d.Val = value;
            d.Deprecated = deprecated;
            d.ConstantName = replacement;
        }
        else if (d.Type is COp.C_PARAM or COp.C_INT)
            Warnings.Add($"script_set_constant: Attempted to overwrite existing {(d.Type == COp.C_PARAM ? "parameter" : "constant")} '{name}' (old value={d.Val}, new value={value}).");
        else
            Warnings.Add($"script_set_constant: Invalid name for {(isParameter ? "parameter" : "constant")} '{name}' (already defined as {d.Type}).");
    }

    /// <summary>script_get_constant.</summary>
    public bool TryGetConstant(ReadOnlySpan<byte> name, out long value)
    {
        var n = Str.Search(name);
        if (n == -1 || Str[n].Type != COp.C_INT) { value = 0; return false; }
        value = Str[n].Val;
        return true;
    }

    public BuildinDef? BuildinOf(int strId) => Str[strId].Type == COp.C_FUNC ? Buildins[(int)Str[strId].Val] : null;

    // ConstantDatabase::parseBodyNode: Name (sscanf "%1023[A-Za-z0-9/_]"), Value, Parameter.
    private void LoadConstantYaml(string path)
    {
        if (!File.Exists(path)) return;
        string? name = null;
        long? value = null;
        var param = false;
        void Flush()
        {
            if (name is not null && value is not null) SetConstant(name, value.Value, null, param, false);
            name = null; value = null; param = false;
        }
        var inBody = false;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Split('#')[0].TrimEnd();
            if (line.Length == 0) continue;
            if (!char.IsWhiteSpace(line[0])) { Flush(); inBody = line.StartsWith("Body:", StringComparison.Ordinal); continue; }
            if (!inBody) continue;
            var t = line.Trim();
            if (t.StartsWith("- ", StringComparison.Ordinal)) { Flush(); t = t[2..].Trim(); }
            var colon = t.IndexOf(':');
            if (colon < 0) continue;
            var key = t[..colon].Trim();
            var val = t[(colon + 1)..].Trim().Trim('"');
            switch (key)
            {
                case "Name":
                    var len = 0;
                    while (len < val.Length && (char.IsAsciiLetterOrDigit(val[len]) || val[len] is '/' or '_')) len++;
                    name = len > 0 ? val[..len] : null;
                    break;
                case "Value":
                    value = long.TryParse(val, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
                    break;
                case "Parameter":
                    param = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    break;
            }
        }
        Flush();
    }
}
